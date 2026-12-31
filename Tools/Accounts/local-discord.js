import { createServer } from "node:http"

const id = "local-client"
const secret = "local-secret"

// Stands in for Discord. The code and the token are the profile itself, so nothing is stored.
const page = `<!doctype html>
<html lang="en">
<meta charset="utf-8">
<title>Local Discord</title>
<h1>Local Discord stand-in</h1>
<form>
  <p><label>Discord ID <input name="id" value="80351110224678912" required></label></p>
  <p><label>Username <input name="username" value="orbit_pilot"></label></p>
  <p><label>Email <input name="email" value="pilot@example.com"></label></p>
  <p><label><input name="verified" type="checkbox"> Email verified</label></p>
  <button value="yes">Authorize</button>
  <button value="no" formnovalidate>Cancel</button>
</form>
<script type="module">
  const query = new URLSearchParams(location.search)
  const form = document.querySelector("form")
  form.onsubmit = event => {
    event.preventDefault()
    const back = new URL(query.get("redirect_uri"))
    back.searchParams.set("state", query.get("state"))
    if (event.submitter.value === "no") back.searchParams.set("error", "access_denied")
    else back.searchParams.set("code", btoa(JSON.stringify({
      id: form.elements.id.value, username: form.elements.username.value, global_name: "Cool Guy!!", discriminator: "0", avatar: null,
      email: form.elements.email.value, verified: form.elements.verified.checked,
    })))
    location.assign(back)
  }
</script>
</html>`

// Every request the worker sends out ends here, so a local run never reaches the real Discord.
async function api(request) {
  const url = new URL(request.url)
  if (url.origin !== "https://discord.com") return new Response(null, { status: 502 })
  if (url.pathname === "/api/oauth2/token" && request.method === "POST") {
    const form = new URLSearchParams(await request.text())
    if (form.get("client_id") !== id || form.get("client_secret") !== secret) {
      return Response.json({ error: "invalid_client" }, { status: 401 })
    }
    return Response.json({ access_token: form.get("code"), token_type: "Bearer", expires_in: 604800, scope: "identify" })
  }
  if (decodeURIComponent(url.pathname) === "/api/users/@me") {
    return Response.json(JSON.parse(atob(request.headers.get("authorization").replace("Bearer ", ""))))
  }
  return new Response(null, { status: 502 })
}

export async function startDiscord() {
  const server = createServer((_, response) => {
    response.writeHead(200, { "Content-Type": "text/html;charset=utf-8" }).end(page)
  })
  await new Promise((resolve, reject) => server.once("error", reject).listen(0, "127.0.0.1", resolve))
  server.unref()
  return {
    api,
    bindings: {
      DISCORD_ID: id, DISCORD_SECRET: secret,
      DISCORD_AUTHORIZE: `http://127.0.0.1:${server.address().port}/authorize`,
    },
  }
}
