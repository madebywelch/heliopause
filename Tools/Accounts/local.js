import { createServer } from "node:http"
import { randomBytes } from "node:crypto"
import { betterAuth } from "better-auth"
import { getMigrations } from "better-auth/db/migration"
import { bundleWorker } from "./bundle.js"
import { convertV4MiniflareOptions, Miniflare } from "miniflare"
import { options } from "./auth.js"
import { handoffSchema } from "./handoff.js"
import { startDiscord } from "./local-discord.js"

export async function start(capture) {
  const contents = await bundleWorker()
  const SECRET = randomBytes(32).toString("base64url")
  const discord = await startDiscord()
  const runtime = new Miniflare(convertV4MiniflareOptions({
    host: "127.0.0.1", port: 0, cf: false, logRequests: false,
    modules: [{ type: "ESModule", path: "worker.js", contents }],
    compatibilityDate: "2026-07-30", compatibilityFlags: ["nodejs_compat"],
    d1Databases: ["DB"], bindings: { SECRET, LOCAL: true, ...discord.bindings },
    ratelimits: { ATTEMPTS: { namespace_id: "3101", simple: { limit: 10, period: 60 } } },
    outboundService: discord.api,
    serviceBindings: {
      async MAIL(request) {
        capture(await request.json())
        return new Response(null, { status: 204 })
      },
    },
  }))
  try {
    const { origin } = await runtime.ready
    const DB = await runtime.getD1Database("DB")
    const config = options({ DB, SECRET, ...discord.bindings }, origin)
    await (await getMigrations(config)).runMigrations()
    const { adapter } = await betterAuth(config).$context
    // RFC 8252 section 7.3 permits the native client to choose the loopback port.
    for (const clientId of ["heliopause", "heliopause-launcher"]) await adapter.create({ model: "oauthClient", data: {
      clientId, name: "Heliopause", applicationType: "native",
      redirectUris: ["http://127.0.0.1/callback"], tokenEndpointAuthMethod: "none",
      grantTypes: ["authorization_code", "refresh_token"], responseTypes: ["code"],
      scopes: ["offline_access"], requirePKCE: true, skipConsent: true,
    } })
    // Enforce one owner per identity and one method of each kind even across concurrent callbacks.
    await DB.batch([
      DB.prepare(handoffSchema),
      DB.prepare("CREATE UNIQUE INDEX identity_owner ON account(providerId, accountId)"),
      DB.prepare("CREATE UNIQUE INDEX user_method ON account(userId, providerId)"),
      DB.prepare(`CREATE TRIGGER keep_verified_email BEFORE UPDATE OF email ON user
        WHEN OLD.emailVerified = 1 AND NEW.email <> OLD.email
        BEGIN SELECT RAISE(ABORT, 'Email already connected'); END`),
    ])
    return { runtime, origin, DB }
  } catch (error) {
    await runtime.dispose()
    throw error
  }
}

if (import.meta.main) {
  let last = ""
  const { origin } = await start(message => { last = message.text })
  const inbox = createServer((req, res) => {
    if (req.headers.host !== `127.0.0.1:${inbox.address().port}`) return res.writeHead(403).end()
    res.writeHead(200, { "Content-Type": "text/plain", "Cache-Control": "no-store" }).end(last)
  })
  inbox.listen(0, "127.0.0.1", () => {
    console.log(`Open ${origin}. Local inbox http://127.0.0.1:${inbox.address().port}. Discord is a stand-in. Accounts reset on exit.`)
  })
}
