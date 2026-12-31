import assert from "node:assert/strict"
import { randomBytes } from "node:crypto"
import { betterAuth } from "better-auth"
import { chromium } from "playwright-core"
import { issuer, options } from "./auth.js"
import { start } from "./local.js"

const callback = "/api/auth/callback/discord"
const mail = []
const { runtime, origin, DB } = await start(message => mail.push(message))
let browser
try {
  const live = await betterAuth(options({ DB, SECRET: randomBytes(32).toString("base64url"), DISCORD_ID: "id", DISCORD_SECRET: "secret" }))
    .api.signInSocial({ body: { provider: "discord" } })
  const authorize = new URL(live.url)
  assert.equal(authorize.origin, "https://discord.com")
  assert.equal(authorize.pathname, "/api/oauth2/authorize")
  assert.equal(authorize.searchParams.get("redirect_uri"), issuer + callback)
  assert.equal(authorize.searchParams.get("scope"), "identify")

  browser = await chromium.launch({ channel: "chrome" })
  const page = await browser.newPage()
  page.setDefaultTimeout(5000)
  const email = "pilot@example.com"
  const button = name => page.getByRole("button", { name, exact: true }).click()
  const session = async () => (await page.request.get(origin + "/api/auth/get-session")).json()
  const count = async table => (await DB.prepare(`SELECT COUNT(*) AS n FROM "${table}"`).first()).n

  async function signOut() {
    await button("Sign out")
    await page.getByLabel("Email address").waitFor()
    assert.equal(await session(), null)
  }

  async function emailCode(address = email) {
    await page.getByLabel("Email address").fill(address)
    await button("Send code")
    const code = page.getByLabel("Six-digit code")
    await code.waitFor()
    await code.fill(mail.shift().text.match(/\b\d{6}\b/)[0])
    await button("Sign in")
    await page.getByText(address, { exact: true }).waitFor()
    return (await session()).user.id
  }

  async function openDiscord() {
    await button("Sign in with Discord")
    await page.getByLabel("Discord ID").waitFor()
    assert.equal(new URL(page.url()).searchParams.get("redirect_uri"), origin + callback)
  }

  async function discord(id, address, verified, username = "orbit_pilot") {
    await openDiscord()
    await page.getByLabel("Discord ID").fill(id)
    await page.getByLabel("Username").fill(username)
    await page.getByLabel("Email", { exact: true }).fill(address)
    await page.getByLabel("Email verified").setChecked(verified)
    await button("Authorize")
    await page.getByText("@" + username, { exact: true }).waitFor()
    assert.equal(page.url(), origin + "/")
    const { user } = await session()
    assert.equal(user.name, "")
    assert.equal(await page.locator("code").innerText(), user.id)
    return user.id
  }

  await page.goto(origin)
  await openDiscord()
  await button("Cancel")
  await page.getByText("Discord sign-in cancelled.").waitFor()
  assert.equal(page.url(), origin + "/")
  assert.equal(await session(), null)
  for (const table of ["user", "account", "session"]) assert.equal(await count(table), 0)

  await page.goto(origin + callback + "?code=stolen&state=forged")
  await page.getByText("Discord sign-in failed. Please try again.").waitFor()
  assert.equal(await session(), null)

  // Discord first: the owner of the address must not land in the Discord account.
  const first = await discord("101", email, false)
  await DB.prepare('UPDATE "user" SET image = NULL WHERE id = ?').bind(first).run()
  await page.reload()
  await page.getByText("Discord", { exact: true }).waitFor()
  await page.locator(".method svg").last().waitFor()
  await signOut()
  const mailed = await emailCode()
  assert.notEqual(mailed, first)
  await signOut()

  // Email code first: neither a verified nor an unverified matching address opens it.
  const unverified = await discord("102", email, false)
  await signOut()
  const verified = await discord("103", email, true)
  await signOut()
  assert.equal(new Set([first, mailed, unverified, verified]).size, 4)

  // The Discord ID alone decides who returns, whatever address comes with it.
  assert.equal(await discord("101", "moved@example.com", true, "renamed_pilot"), first)
  await signOut()
  assert.equal(await emailCode(), mailed)
  assert.equal(await count("user"), 4)
  assert.equal(await count("account"), 3)
  const stored = await DB.prepare("SELECT accessToken FROM account WHERE accountId = '101'").first()
  assert.throws(() => JSON.parse(atob(stored.accessToken)))
  async function connectDiscord(id) {
    await button("Connect Discord")
    await page.getByLabel("Discord ID").fill(id)
    await button("Authorize")
  }

  async function both(id, address) {
    await page.getByText("@orbit_pilot", { exact: true }).waitFor()
    await page.getByText(address, { exact: true }).waitFor()
    assert.equal(await page.locator("code").innerText(), id)
    assert.equal((await session()).user.id, id)
    assert.equal(await page.getByRole("button", { name: /^Connect/ }).count(), 0)
  }

  await button("Connect Discord")
  await button("Cancel")
  await page.getByText("Discord connection cancelled.").waitFor()
  assert.equal((await session()).user.id, mailed)
  await connectDiscord("101")
  await page.getByText("That Discord account already belongs to another Heliopause account.").waitFor()
  assert.equal((await session()).user.id, mailed)
  assert.equal(await count("account"), 3)
  await page.setViewportSize({ width: 375, height: 812 })
  await connectDiscord("104")
  await both(mailed, email)
  assert.equal(await page.locator(".method:visible svg").count(), 2)
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth))
  if (process.env.SHOTS) await page.screenshot({ path: process.env.SHOTS + "/connected.png" })
  await signOut()
  await discord("104", "", false)
  await both(mailed, email)
  await signOut()
  await emailCode()
  await both(mailed, email)
  await signOut()

  assert.equal(await discord("101", email, false), first)
  await button("Connect email")
  const code = page.getByLabel("Six-digit code")
  await page.getByLabel("Email address").fill(email)
  await button("Send code")
  await code.waitFor()
  assert.equal(mail.length, 0)
  await button("Request another code")
  const other = "second@example.com"
  await page.getByLabel("Email address").fill(other)
  await button("Send code")
  await code.waitFor()
  const otp = mail.shift().text.match(/\b\d{6}\b/)[0]
  await code.fill(otp === "000000" ? "111111" : "000000")
  await button("Verify email")
  await page.getByText(/Code invalid/).waitFor()
  assert.equal((await session()).user.email, "101@discord.invalid")
  await code.fill(otp)
  await button("Verify email")
  await both(first, other)
  await signOut()
  await emailCode(other)
  await both(first, other)
  await signOut()
  await discord("101", email, true)
  await both(first, other)
  assert.equal(await count("user"), 4)
  assert.equal(await count("account"), 4)
  console.log("Passed: Discord sign-in, separate identities, conflicts, wrong code, linking and returning both ways")
} finally {
  await browser?.close()
  await runtime.dispose()
}
