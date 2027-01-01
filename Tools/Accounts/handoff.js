import { Buffer } from "node:buffer"
import { getOAuthProviderApi } from "@better-auth/oauth-provider"
import { APIError, createAuthEndpoint } from "better-auth/api"
import { issueReportProof, validDigest } from "./report.js"

const launcher = "heliopause-launcher"
const game = "heliopause"

export const handoffSchema = `CREATE TABLE gameCode (
  digest TEXT PRIMARY KEY,
  userId TEXT NOT NULL REFERENCES user(id) ON DELETE CASCADE,
  expires INTEGER NOT NULL
)`

function reject() {
  throw new APIError("BAD_REQUEST", { error: "invalid_grant" })
}

export function handoff(DB, provider) {
  const endpoint = (name, run) => createAuthEndpoint("/oauth2/" + name, {
    method: "POST",
    metadata: { allowedMediaTypes: ["application/x-www-form-urlencoded"] },
  }, async ctx => {
    ctx.setHeader("Cache-Control", "no-store")
    const api = getOAuthProviderApi(ctx, provider.options, "urn:heliopause:game-code")
    return run(ctx, api)
  })
  return {
    id: "game-handoff",
    endpoints: {
      reportProof: endpoint("report-proof", async (ctx, api) => {
        const digest = ctx.body?.digest
        const bearer = ctx.headers?.get("authorization")?.match(/^Bearer (\S+)$/i)
        if (!bearer || !validDigest(digest)) reject()
        const token = await api.requireActiveAccessToken(bearer[1], game)
        if (token.client_id !== game || !token.sub || !token.scope?.split(" ").includes("offline_access")) reject()
        return ctx.json(await issueReportProof(DB, token.sub, digest))
      }),
      gameCode: endpoint("game-code", async (ctx, api) => {
        const bearer = ctx.headers?.get("authorization")?.match(/^Bearer (\S+)$/i)
        if (!bearer) reject()
        const token = await api.requireActiveAccessToken(bearer[1], launcher)
        if (token.client_id !== launcher || !token.sub || !token.scope?.split(" ").includes("offline_access")) reject()
        const code = Buffer.from(crypto.getRandomValues(new Uint8Array(32))).toString("base64url")
        const digest = await api.hashToken(code, "authorization_code")
        await DB.batch([
          DB.prepare("DELETE FROM gameCode WHERE expires <= unixepoch()"),
          DB.prepare("INSERT INTO gameCode VALUES (?, ?, unixepoch()+60)").bind(digest, token.sub),
        ])
        return ctx.json({ code, expires_in: 60 })
      }),
      gameLogin: endpoint("game-login", async (ctx, api) => {
        const code = ctx.body?.code
        if (ctx.body?.client_id !== game || typeof code !== "string" || !/^[\w-]{43}$/.test(code)) reject()
        const digest = await api.hashToken(code, "authorization_code")
        // One statement decides the winner even when two requests arrive together.
        const row = await DB.prepare("DELETE FROM gameCode WHERE digest = ? AND expires > unixepoch() RETURNING userId")
          .bind(digest).first()
        if (!row) reject()
        const user = await ctx.context.internalAdapter.findUserById(row.userId)
        const client = await api.getClient(game)
        if (!user || !client || client.disabled) reject()
        return api.issueTokens({ client, user, scopes: ["offline_access"] })
      }),
    },
  }
}
