import { WorkerEntrypoint } from "cloudflare:workers"
import { consumeReportProof } from "./report.js"
import { betterAuth } from "better-auth"
import { issuer, options } from "./auth.js"
import style from "./account.css"
import mark from "../Mark/Mark.svg"
import name from "../Mark/Name.svg"
import orbit from "../../almanac/public/front/orbit.webp"
import page from "./index.html"
import privacy from "./privacy.html"

const paths = new Set([
  "/api/auth/oauth2/authorize",
  "/api/auth/oauth2/continue",
  "/api/auth/oauth2/token",
  "/api/auth/oauth2/game-code",
  "/api/auth/oauth2/report-proof",
  "/api/auth/oauth2/game-login",
  "/api/auth/oauth2/revoke",
  "/api/auth/email-otp/send-verification-otp",
  "/api/auth/sign-in/email-otp",
  "/api/auth/sign-in/social",
  "/api/auth/link-social",
  "/api/auth/list-accounts",
  "/api/auth/email-otp/request-email-change",
  "/api/auth/email-otp/change-email",
  "/api/auth/callback/discord",
  "/api/auth/get-session",
  "/api/auth/sign-out",
  "/api/auth/update-user",
  "/api/auth/delete-user",
])
const brand = `<style>${style}
body { background: linear-gradient(#0a131a88, #0a131af2 65vh, #0a131a 90vh) no-repeat, url("${orbit}") center top / auto max(90vh,57vw) no-repeat #0a131a }
</style>
<header><a href="https://playheliopause.com/"><img src="data:image/svg+xml;base64,${mark}" width="32" alt=""><img src="data:image/svg+xml;base64,${name}" width="190" alt="Heliopause"></a></header>`
const pages = { "/": page, "/game": page, "/privacy": privacy }

export default {
  async fetch(request, env) {
    try {
      const response = await serve(request, env)
      const headers = new Headers(response.headers)
      headers.set("Cache-Control", "no-store")
      headers.set("Referrer-Policy", "no-referrer")
      headers.set("X-Frame-Options", "DENY")
      return new Response(response.body, { status: response.status, headers })
    } catch {
      return new Response(null, { status: 503 })
    }
  },
}

async function serve(request, env) {
  const url = new URL(request.url)
  const baseURL = env.LOCAL && url.hostname === "127.0.0.1" ? url.origin : issuer
  if (url.origin !== baseURL) return new Response(null, { status: 403 })
  if (Object.hasOwn(pages, url.pathname)) {
    return new Response(pages[url.pathname].replace("<!-- brand -->", () => brand), { headers: { "Content-Type": "text/html;charset=utf-8" } })
  }
  if (!paths.has(url.pathname)) return new Response(null, { status: 404 })
  const path = url.pathname.slice("/api/auth/".length)
  if (path === "oauth2/report-proof" || path.startsWith("email-otp/") || path.startsWith("sign-in/") || path === "link-social") {
    const ip = request.headers.get("CF-Connecting-IP") || "unknown"
    const sending = path === "email-otp/send-verification-otp" || path === "email-otp/request-email-change"
    const bucket = sending ? "send" : path
    const { success } = await env.ATTEMPTS.limit({ key: bucket + ":" + ip })
    if (!success) return new Response(null, { status: 429, headers: { "Retry-After": "60" } })
  }
  return betterAuth(options(env, baseURL)).handler(request)
}

// Only the reports Worker gets a binding to this named entrypoint.
// The public fetch handler never exposes the verdict or the account ID.
export class ReportVerifier extends WorkerEntrypoint {
  async consume(proof, digest) {
    try {
      return await consumeReportProof(this.env, proof, digest)
    } catch {
      return false
    }
  }
}
