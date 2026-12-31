import assert from "node:assert/strict"
import { createHash, randomBytes } from "node:crypto"
import { once } from "node:events"
import { createServer } from "node:http"
import { chromium } from "playwright-core"
import { start } from "./local.js"

const random = () => randomBytes(32).toString("base64url")
const mail = []
const { runtime, origin } = await start(message => mail.push(message))
const endpoint = origin + "/api/auth/oauth2/"

async function signIn(browser, method) {
  const client_id = method === "email" ? "heliopause-launcher" : "heliopause"
  async function post(path, fields, expected = 200) {
    const response = await fetch(endpoint + path, {
      method: "POST", body: new URLSearchParams({ client_id, ...fields }), redirect: "error",
    })
    assert.equal(response.status, expected, path)
    if (path !== "revoke") return response.json()
  }

  const state = random()
  const code_verifier = random()
  let code
  const server = createServer((req, res) => {
    const url = new URL(req.url, "http://127.0.0.1")
    if (req.method !== "GET" || url.pathname !== "/callback" || code ||
        url.searchParams.get("state") !== state || !url.searchParams.get("code")) {
      res.writeHead(400).end()
      return
    }
    code = url.searchParams.get("code")
    res.end("Signed in")
  })
  const page = await browser.newPage()
  page.setDefaultTimeout(5000)
  const button = name => page.getByRole("button", { name, exact: true }).click()
  try {
    server.listen(0, "127.0.0.1")
    await once(server, "listening")
    const redirect_uri = `http://127.0.0.1:${server.address().port}/callback`
    const query = new URLSearchParams({
      client_id, redirect_uri, scope: "offline_access", state, response_type: "code",
      code_challenge_method: "S256",
      code_challenge: createHash("sha256").update(code_verifier).digest("base64url"),
    })
    await page.goto(endpoint + "authorize?" + query)
    if (method === "email") {
      await page.getByLabel("Email address").fill("pilot@example.com")
      await button("Send code")
      const otp = page.getByLabel("Six-digit code")
      await otp.waitFor()
      await otp.fill(mail.shift().text.match(/\b\d{6}\b/)[0])
      await button("Sign in")
    } else {
      await button("Sign in with Discord")
      await button("Authorize")
    }
    await page.getByLabel("Choose a pilot name").fill("Pilot")
    assert.ok(!code)
    await button("Save name")
    await page.getByText("Signed in", { exact: true }).waitFor()
    const callback = new URL(page.url())
    assert.ok(!callback.hash && !callback.searchParams.has("access_token") && !callback.searchParams.has("refresh_token"))
    assert.ok(code)
    const exchange = { grant_type: "authorization_code", code, code_verifier, redirect_uri }
    const first = await post("token", exchange)
    const renew = refresh_token => ({ grant_type: "refresh_token", refresh_token })
    if (method === "email") {
      assert.equal(first.pilot_name, "Pilot")
      const mint = await fetch(endpoint + "game-code", {
        method: "POST", headers: { Authorization: "Bearer " + first.access_token },
      })
      assert.equal(mint.status, 200)
      const { code } = await mint.json()
      const fields = { client_id: "heliopause", code }
      const game = await post("game-login", fields)
      assert.equal(game.pilot_name, "Pilot")
      assert.ok(game.refresh_token && game.refresh_token !== first.refresh_token)
      await post("game-login", fields, 400)
      await post("token", { ...renew(game.refresh_token), client_id: "heliopause" })
    }
    const second = await post("token", renew(first.refresh_token))
    assert.ok(first.refresh_token && second.refresh_token && first.refresh_token !== second.refresh_token)
    assert.ok(first.access_token && second.access_token && first.access_token !== second.access_token)
    if (method === "email") {
      assert.equal((await post("token", renew(first.refresh_token), 400)).error, "invalid_grant")
    } else {
      await post("revoke", { token: second.refresh_token, token_type_hint: "refresh_token" })
      assert.equal((await post("token", renew(second.refresh_token), 400)).error, "invalid_grant")
    }
    // Better Auth revokes the grant when a used code is presented again.
    assert.equal((await post("token", exchange, 400)).error, "invalid_grant")
    console.log(method, "native callback, one-use code and rotation passed")
  } finally {
    server.close()
    await page.close()
  }
}

let browser
try {
  browser = await chromium.launch({ channel: "chrome" })
  await signIn(browser, "email")
  await signIn(browser, "discord")
} finally {
  await browser?.close()
  await runtime.dispose()
}
