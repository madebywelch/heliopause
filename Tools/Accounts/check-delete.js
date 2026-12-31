import assert from "node:assert/strict"
import { chromium } from "playwright-core"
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
  const otp = () => mail.shift().text.match(/\b\d{6}\b/)[0]
  const post = (path, data, request = page.request) =>
    request.post(origin + "/api/auth/" + path, { data, headers: { Origin: origin } })
  const session = async (request = page.request) => (await request.get(origin + "/api/auth/get-session")).json()
  const requestCode = async address => {
    assert.equal((await post("email-otp/send-verification-otp", { email: address, type: "sign-in" })).status(), 200)
    return otp()
  }
  const enter = async (address, request) =>
    assert.equal((await post("sign-in/email-otp", { email: address, otp: await requestCode(address) }, request)).status(), 200)
  const records = async () => {
    const all = {}
    for (const table of ["user", "account", "session", "verification"])
      all[table] = (await DB.prepare(`SELECT * FROM "${table}" ORDER BY id`).all()).results
    return all
  }
  async function connectDiscord() {
    await button("Connect Discord")
    await page.getByLabel("Discord ID").fill("10987654321")
    await button("Authorize")
    await page.getByText("@orbit_pilot", { exact: true }).waitFor()
  }

  // Signed-out readers reach the privacy page from sign-in.
  await page.goto(origin)
  await page.getByLabel("Email address").waitFor()
  await page.getByRole("link", { name: /^Privacy/ }).click()
  await page.getByRole("heading", { name: "What we store and why" }).waitFor()
  await page.getByText(/Discord handle/).first().waitFor()
  assert.equal(await session(), null)

  // Somebody else, with a sign-in and an open code of their own, must come through untouched.
  const other = await browser.newContext()
  await enter("other@example.com", other.request)
  await requestCode("other@example.com")
  const bystander = await records()

  // A linked and named account, signed in twice.
  await enter(email)
  await page.goto(origin)
  await connectDiscord()
  assert.equal((await post("update-user", { name: "Ada-7" })).status(), 200)
  const second = await browser.newContext()
  await enter(email, second.request)
  const { user } = await session()

  // Every kind of open verification: sign-in code, half-finished Discord link, change-email codes naming the ID or address.
  await requestCode(email)
  await post("link-social", { provider: "discord", callbackURL: "/" })
  await DB.batch([`${user.id}:next@example.com`, `someone:${email}`].map((key, i) =>
    DB.prepare("INSERT INTO verification VALUES (?1, ?2, 'hash:0', '2099-01-01', '2026-01-01', '2026-01-01')")
      .bind("open" + i, "change-email-otp-" + key)))

  const before = await records()
  assert.deepEqual(Object.values(before).map(rows => rows.length), [2, 1, 3, 5])
  assert.equal(before.user.find(row => row.id === user.id).image, "@orbit_pilot")
  assert.ok(before.session.every(row => row.ipAddress === null && row.userAgent === null))

  await page.reload()
  await button("Delete account")
  await button("Keep account")
  await page.getByText("Pilot Ada-7", { exact: true }).waitFor()
  assert.deepEqual(await records(), before)

  // An old sign-in has to be renewed first, and nothing is half deleted.
  const old = "2026-01-01T00:00:00.000Z"
  await DB.prepare("UPDATE session SET createdAt = ? WHERE userId = ?").bind(old, user.id).run()
  const aged = await records()
  await button("Delete account")
  await button("Delete permanently")
  await page.getByText(/^Nothing was deleted/).waitFor()
  assert.deepEqual(await records(), aged)
  await DB.prepare("UPDATE session SET createdAt = ? WHERE userId = ?").bind(new Date().toISOString(), user.id).run()

  const cookies = await page.context().cookies()
  await button("Delete permanently")
  await page.getByText("Account deleted.", { exact: true }).waitFor()
  assert.deepEqual(await records(), bystander)

  assert.equal(await session(second.request), null)
  await page.context().addCookies(cookies)
  assert.equal(await session(), null)
  await page.context().clearCookies()

  // Both methods now open new, empty accounts.
  await enter(email)
  const fresh = (await session()).user
  assert.notEqual(fresh.id, user.id)
  assert.equal(fresh.name, "")
  assert.deepEqual(await (await page.request.get(origin + "/api/auth/list-accounts")).json(), [])
  await page.context().clearCookies()
  await page.goto(origin)
  await button("Sign in with Discord")
  await page.getByLabel("Discord ID").fill("10987654321")
  await button("Authorize")
  await page.getByText("@orbit_pilot", { exact: true }).waitFor()
  const viaDiscord = (await session()).user
  assert.ok(![user.id, fresh.id].includes(viaDiscord.id))
  assert.equal(viaDiscord.name, "")
  if (process.env.SHOTS) {
    await button("Delete account")
    await page.screenshot({ path: process.env.SHOTS + "/confirm.png", fullPage: true })
    await page.goto(origin + "/privacy")
    await page.screenshot({ path: process.env.SHOTS + "/privacy.png", fullPage: true })
  }
  console.log("Passed: privacy page, cancel, old sign-in refused, full deletion, dead sessions, fresh accounts, bystander untouched")
} finally {
  await browser?.close()
  await runtime.dispose()
}
