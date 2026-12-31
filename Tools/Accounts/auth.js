import { handoff } from "./handoff.js"
import { oauthProvider } from "@better-auth/oauth-provider"
import { APIError, createAuthMiddleware, getSessionFromCtx } from "better-auth/api"
import { emailOTP } from "better-auth/plugins/email-otp"

import account from "../../Assets/Heliopause/Resources/CrewIssuer.json" with { type: "json" }

const { host } = account
const lifetimeMinutes = 5
export const issuer = `https://${host}`

// Same rule as ValidName in Assets/Heliopause/Runtime/CrewSession.cs. It judges single UTF-16 units like C# char.
function requirePilotName(name) {
  if (typeof name === "string" && name.length >= 1 && name.length <= 20 && name.trim() === name
    && name.split("").every(unit => /[\p{L}\p{Nd} -]/u.test(unit))) return
  throw new APIError("BAD_REQUEST", {
    message: "Use 1 to 20 letters, digits, spaces or hyphens, with no space at the start or end.",
  })
}

// Better Auth has no transaction on D1 and never clears codes and link attempts on deletion.
// This batch is one transaction. Sessions and sign-in methods go with the user through their foreign keys.
function erase(DB, { id, email }) {
  return DB.batch([
    DB.prepare(`DELETE FROM verification WHERE instr(identifier || value, ?1)
      OR identifier = 'sign-in-otp-' || ?2
      OR (identifier LIKE 'change-email-otp-%' AND substr(identifier, -length(?2) - 1) = ':' || ?2)`).bind(id, email),
    DB.prepare('DELETE FROM "user" WHERE id = ?').bind(id),
  ])
}

export function options(env, baseURL = issuer) {
  // worker.js builds options per request. Only persist the profile after Better Auth
  // writes the matching connection. We use the unused image column for plain @handles.
  let discordProfile
  async function rememberHandle(method) {
    if (method.providerId !== "discord" || method.accountId !== discordProfile?.id || !discordProfile.username) return
    await env.DB.prepare('UPDATE "user" SET image = ? WHERE id = ?')
      .bind("@" + discordProfile.username, method.userId).run()
  }
  const provider = oauthProvider({
    customTokenResponseFields: ({ user }) => ({ pilot_name: user?.name }),
    loginPage: "/game",
    consentPage: "/",
    disableJwtPlugin: true,
    scopes: ["offline_access"],
    postLogin: { page: "/game", shouldRedirect: async ({ user }) => !user.name },
  })
  return {
    database: env.DB,
    logger: { disabled: true },
    telemetry: { enabled: false },
    advanced: { ipAddress: { ipAddressHeaders: ["cf-connecting-ip"] } },
    secret: env.SECRET,
    baseURL,
    user: { deleteUser: { enabled: true, beforeDelete: user => erase(env.DB, user) } },
    databaseHooks: { user: {
      // A new account has an empty name until the player chooses one.
      create: { async before(user) { if (user.name !== "") requirePilotName(user.name) } },
      update: { async before(user) { if (user.name !== undefined) requirePilotName(user.name) } },
    }, account: {
      create: { after: rememberHandle },
      update: { after: rememberHandle },
    }, session: {
      // Nothing reads these, so they are not kept. privacy.html says so.
      create: { async before() { return { data: { ipAddress: null, userAgent: null } } } },
    } },
    hooks: { before: createAuthMiddleware(async ctx => {
      if (ctx.body?.image !== undefined && (ctx.path === "/update-user" || ctx.path === "/sign-in/email-otp"))
        throw new APIError("BAD_REQUEST", { message: "Profile pictures are not supported." })
      const adding = ctx.path === "/email-otp/request-email-change" || ctx.path === "/email-otp/change-email"
      if (adding && (await getSessionFromCtx(ctx))?.user.emailVerified)
        throw new APIError("BAD_REQUEST", { message: "Email already connected." })
      // Local mail capture would otherwise deliver codes even to Discord placeholders.
      const address = adding ? ctx.body?.newEmail : ctx.body?.email
      if (typeof address === "string" && address.trim().toLowerCase().endsWith("@discord.invalid"))
        throw new APIError("BAD_REQUEST", { message: "Use a real email address." })
    }) },
    plugins: [provider, handoff(env.DB, provider), emailOTP({
      changeEmail: { enabled: true },
      storeOTP: "hashed",
      expiresIn: lifetimeMinutes * 60,
      async sendVerificationOTP({ email, otp, type }) {
        if (type !== "sign-in" && type !== "change-email") throw new Error("Unsupported mail type")
        const message = {
          from: "accounts@playheliopause.com", to: email,
          subject: type === "sign-in" ? "Your Heliopause sign-in code" : "Connect email to Heliopause",
          text: `Your code is ${otp}. It expires in ${lifetimeMinutes} minutes.`,
        }
        try {
          if (!env.LOCAL) await env.MAIL.send(message)
          else {
            const response = await env.MAIL.fetch("https://capture.local/", {
              method: "POST", body: JSON.stringify(message),
            })
            if (!response.ok) throw new Error()
          }
        } catch {
          // Provider errors can include the recipient. Never pass them through.
          throw new APIError("SERVICE_UNAVAILABLE", { message: "Mail unavailable." })
        }
      },
    })],
    socialProviders: { discord: {
      clientId: env.DISCORD_ID,
      clientSecret: env.DISCORD_SECRET,
      authorizationEndpoint: env.DISCORD_AUTHORIZE, // Only set locally, Better Auth knows the real one.
      disableDefaultScope: true,
      scope: ["identify"],
      // Better Auth finds accounts by email too. An address nobody can receive mail at keeps
      // Discord and email-code accounts apart in both directions.
      mapProfileToUser({ id, username }) {
        discordProfile = { id, username }
        return { name: "", email: `${id}@discord.invalid`, emailVerified: false, image: null }
      },
    } },
    account: { encryptOAuthTokens: true, accountLinking: {
      // Trust Discord only for its ID. Only a code can verify a mailbox.
      disableImplicitLinking: true, trustedProviders: ["discord"], allowDifferentEmails: true,
    } },
    onAPIError: { errorURL: baseURL },
  }
}
