import { createHash, randomBytes } from "node:crypto"

export function validDigest(value) {
  return typeof value === "string" && /^[0-9a-f]{64}$/.test(value)
}

// Keep the existing expiry sweep and account deletion cascade. The colon
// cannot occur in a launcher code hash, even for the same random bytes.
function key(proof, digest) {
  return "report:" + createHash("sha256").update(proof + digest).digest("hex")
}

export async function issueReportProof(DB, userId, digest) {
  const proof = randomBytes(32).toString("base64url")
  await DB.batch([
    DB.prepare("DELETE FROM gameCode WHERE expires <= unixepoch()"),
    DB.prepare("INSERT INTO gameCode VALUES (?, ?, unixepoch()+60)").bind(key(proof, digest), userId),
  ])
  return { proof, expires_in: 60 }
}

export async function consumeReportProof(env, proof, digest) {
  if (!validDigest(digest) || typeof proof !== "string" || !/^[\w-]{43}$/.test(proof)) return false
  const row = await env.DB.prepare("DELETE FROM gameCode WHERE digest = ? AND expires > unixepoch() RETURNING userId")
    .bind(key(proof, digest)).first()
  if (!row) return false
  const ids = JSON.parse(env.TRUSTED_REPORT_USER_IDS || "[]")
  return Array.isArray(ids) && ids.every(id => typeof id === "string" && id.length > 0) && ids.includes(row.userId)
}
