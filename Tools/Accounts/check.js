import assert from "node:assert/strict"
import { chromium } from "playwright-core"
import { start } from "./local.js"

const mail = []
const { runtime, origin, DB } = await start(message => mail.push(message))
let browser
try {
  browser = await chromium.launch({ channel: "chrome" })
  const page = await browser.newPage({ viewport: { width: 375, height: 812 } })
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
    assert.equal(message.from, "accounts@playheliopause.com")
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
  await page.evaluate(() => Promise.all(Array.from(document.images, img => img.decode())))
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth))
  if (process.env.SHOTS) {
    await page.getByLabel("Email address").waitFor()
    for (const width of [1200, 375]) {
      await page.setViewportSize({ width, height: 812 })
      await page.screenshot({ path: process.env.SHOTS + "/account" + width + ".png" })
    }
  }
  await page.locator("#discord svg").waitFor()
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
  await page.locator("#addDiscord svg").waitFor()
  assert.equal(await page.locator(".method:visible svg").count(), 1)
  assert.equal(await page.locator("#identity").innerText(), email)
  const post = (path, data) => page.request.post(origin + "/api/auth/" + path, { data, headers: { Origin: origin } })
  const pilot = page.getByLabel("Choose a pilot name")
  for (const name of ["", "   ", " Ada", "Ada ", "A".repeat(21), "Ada_1", "Ada\t1", "Ada\u00a01", "\u{1d49c}", "\u00bd", 7, null]) {
    const refused = await post("update-user", { name })
    assert.equal(refused.status(), 400, JSON.stringify(name))
    assert.match((await refused.json()).message, /^Use 1 to 20 letters/)
  }
  assert.equal((await session()).user.name, "")
  const signup = "other@example.com"
  await post("email-otp/send-verification-otp", { email: signup, type: "sign-in" })
  const otp = mail.shift().text.match(/\b\d{6}\b/)[0]
  assert.equal((await post("sign-in/email-otp", { email: signup, otp, name: "Ada_1" })).status(), 400)
  assert.equal(await DB.prepare('SELECT * FROM "user" WHERE email = ?').bind(signup).first(), null)
  for (const name of ["", "Ada "]) {
    await pilot.fill(name)
    await button("Save name")
    await page.getByRole("status").getByText(/no space at the start or end/).waitFor()
    assert.equal(await pilot.inputValue(), name)
  }
  const chosen = "Zo\u00eb-7 \u0416\u0663".padEnd(20, "x")
  await pilot.fill(chosen)
  await button("Save name")
  await page.getByText("Pilot " + chosen, { exact: true }).waitFor()
  assert.equal(await pilot.isVisible(), false)
  await button("Sign out")
  await page.getByLabel("Email address").waitFor()
  assert.equal(await session(), null)
  const replay = await page.request.post(origin + "/api/auth/sign-in/email-otp", {
    data: { email, otp: first }, headers: { Origin: origin },
  })
  assert.equal(replay.status(), 400)
  assert.equal(await session(), null)
  assert.equal(await login(await request()), id)
  assert.equal((await session()).user.name, chosen)
  await page.getByText("Pilot " + chosen, { exact: true }).waitFor()
  assert.equal(await pilot.isVisible(), false)
  console.log("Passed: request only, expired, wrong, sign in, sign out, replay, same ID, pilot name")
} finally {
  await browser?.close()
  await runtime.dispose()
}
