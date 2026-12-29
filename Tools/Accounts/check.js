import assert from "node:assert/strict"
import { chromium } from "playwright-core"
import { issuer } from "./auth.js"
import { start } from "./local.js"

const mail = []
const { runtime, origin, DB } = await start(message => mail.push(message))
let browser
try {
  browser = await chromium.launch({ channel: "chrome" })
  const page = await browser.newPage()
  page.setDefaultTimeout(5000)
  const email = "pilot@example.com"
  const button = name => page.getByRole("button", { name, exact: true }).click()
  const code = page.getByLabel("Six-digit code")
  const session = async () => (await page.request.get(origin + "/api/auth/get-session")).json()

  async function request() {
    await page.getByLabel("Email address").fill(email)
    await button("Send code")
    await code.waitFor()
    assert.equal(mail.length, 1)
    const message = mail.shift()
    assert.equal(message.to, email)
    assert.equal(message.from, "accounts@" + new URL(issuer).host)
    return message.text.match(/\b\d{6}\b/)[0]
  }

  async function reject(otp) {
    await code.fill(otp)
    await button("Sign in")
    await page.getByText(/Code invalid or expired/).waitFor()
    assert.equal(await session(), null)
  }

  async function login(otp) {
    await code.fill(otp)
    await button("Sign in")
    await page.locator("code").waitFor()
    await page.reload()
    await page.locator("code").waitFor()
    const { user } = await session()
    assert.equal(user.email, email)
    assert.equal(user.emailVerified, true)
    assert.equal(await page.locator("code").innerText(), user.id)
    return user.id
  }

  await page.goto(origin)
  const expired = await request()
  for (const table of ["user", "account", "session"]) {
    assert.equal(await DB.prepare(`SELECT * FROM "${table}"`).first(), null)
  }
  await DB.prepare('UPDATE verification SET expiresAt = 0').run()
  await reject(expired)
  await button("Request another code")
  const first = await request()
  await reject(first === "000000" ? "111111" : "000000")
  const id = await login(first)
  await button("Sign out")
  await page.getByLabel("Email address").waitFor()
  assert.equal(await session(), null)
  const replay = await page.request.post(origin + "/api/auth/sign-in/email-otp", {
    data: { email, otp: first }, headers: { Origin: origin },
  })
  assert.equal(replay.status(), 400)
  assert.equal(await session(), null)
  assert.equal(await login(await request()), id)
  console.log("Passed: request only, expired, wrong, sign in, sign out, replay, same ID")
} finally {
  await browser?.close()
  await runtime.dispose()
}
