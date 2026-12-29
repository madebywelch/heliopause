import { randomBytes } from "node:crypto"
import { getMigrations } from "better-auth/db/migration"
import { build } from "esbuild"
import { Miniflare } from "miniflare"
import { options } from "./auth.js"
import { startDiscord } from "./local-discord.js"

export async function start(capture) {
  const bundle = await build({
    entryPoints: ["worker.js"], bundle: true, write: false,
    platform: "node", format: "esm", conditions: ["workerd"],
    loader: { ".html": "text" },
  })
  const SECRET = randomBytes(32).toString("base64url")
  const discord = await startDiscord()
  const runtime = new Miniflare({
    host: "127.0.0.1", port: 0,
    modules: [{ type: "ESModule", path: "worker.js", contents: bundle.outputFiles[0].text }],
    compatibilityDate: "2026-07-30", compatibilityFlags: ["nodejs_compat"],
    d1Databases: ["DB"], bindings: { SECRET, LOCAL: true, ...discord.bindings },
    outboundService: discord.api,
    serviceBindings: {
      async MAIL(request) {
        capture(await request.json())
        return new Response(null, { status: 204 })
      },
    },
  })
  try {
    const { origin } = await runtime.ready
    const DB = await runtime.getD1Database("DB")
    await (await getMigrations(options({ DB, SECRET, ...discord.bindings }, origin))).runMigrations()
    return { runtime, origin, DB }
  } catch (error) {
    await runtime.dispose()
    throw error
  }
}

if (import.meta.main) {
  const { origin } = await start(console.log)
  console.log(`Open ${origin}. Local mail appears here, Discord is a stand-in. Accounts reset on exit.`)
}
