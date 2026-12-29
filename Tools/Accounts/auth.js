import { APIError } from "better-auth/api"
import { emailOTP } from "better-auth/plugins/email-otp"

const host = "heliopause.madebywelch.com"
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

export function options(env, baseURL = issuer) {
  return {
    database: env.DB,
    secret: env.SECRET,
    baseURL,
    databaseHooks: { user: {
      // A new account has an empty name until the player chooses one.
      create: { async before(user) { if (user.name !== "") requirePilotName(user.name) } },
      update: { async before(user) { if (user.name !== undefined) requirePilotName(user.name) } },
    } },
    plugins: [emailOTP({
      storeOTP: "hashed",
      expiresIn: lifetimeMinutes * 60,
      async sendVerificationOTP({ email, otp, type }) {
        if (type !== "sign-in") throw new Error("Only sign-in mail is supported")
        const response = await env.MAIL.fetch("https://capture.local/", {
          method: "POST",
          body: JSON.stringify({
            from: `accounts@${host}`, to: email,
            subject: "Your Heliopause sign-in code",
            text: `Your code is ${otp}. It expires in ${lifetimeMinutes} minutes.`,
          }),
        })
        if (!response.ok) throw new Error("Local mail capture failed")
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
      mapProfileToUser: ({ id }) => ({ name: "", email: `${id}@discord.invalid`, emailVerified: false }),
    } },
    account: { encryptOAuthTokens: true, accountLinking: { disableImplicitLinking: true } },
    onAPIError: { errorURL: baseURL },
  }
}
