import { betterAuth } from "better-auth"
import { issuer, options } from "./auth.js"
import page from "./index.html"
import privacy from "./privacy.html"

const paths = new Set([
  "/api/auth/oauth2/authorize",
  "/api/auth/oauth2/continue",
  "/api/auth/oauth2/token",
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
const pages = { "/": page, "/game": page, "/privacy": privacy }

export default {
  fetch(request, env) {
    const url = new URL(request.url)
    const baseURL = env.LOCAL && url.hostname === "127.0.0.1" ? url.origin : issuer
    if (url.origin !== baseURL) return new Response(null, { status: 403 })
    if (Object.hasOwn(pages, url.pathname)) {
      return new Response(pages[url.pathname], { headers: { "Content-Type": "text/html;charset=utf-8" } })
    }
    if (!paths.has(url.pathname)) return new Response(null, { status: 404 })
    return betterAuth(options(env, baseURL)).handler(request)
  },
}
