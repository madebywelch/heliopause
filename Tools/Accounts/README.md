# Opening Heliopause accounts

## Robert’s checklist

1. In the [Discord developer portal](https://discord.com/developers/applications), create or select Heliopause. Under OAuth2 add exactly `https://account.playheliopause.com/api/auth/callback/discord` and save. Keep the client ID and client secret for the private Mac setup prompt. Only the identify scope is used. Never paste the secret into chat or a bead.
2. In [Cloudflare](https://dash.cloudflare.com/), keep [Email Sending](https://developers.cloudflare.com/email-service/configuration/domains/) configured for playheliopause.com. The dashboard’s bounce MX, SPF, DKIM and DMARC records are already in place. Send only as accounts@playheliopause.com. Keep **Drop suppressed recipients** off so the site can report rejected mail. Confirm [Email Routing](https://developers.cloudflare.com/email-service/configuration/destination-addresses/) finishes syncing the existing privacy@playheliopause.com rule to your own inbox. Only you read it.
3. Confirm [Workers Paid and the cost](https://developers.cloudflare.com/email-service/platform/pricing/) before opening. Workers starts at $5/month. Email includes 3,000 per account per month, then $0.35 per 1,000. Free only reaches verified destinations. One successful send to a verified inbox cannot prove Paid.
4. After owner setup, the [city token](https://dash.cloudflare.com/profile/api-tokens) needs **Account → Workers Scripts → Edit** on this account for Worker updates. This permission also covers heliopause-reports. No additional token rights for D1, mail, DNS, routes or logs. Keep owner provisioning separate.

## Contract for the Mac command (hp-6zst3)

From Tools/Accounts install with `pnpm install --frozen-lockfile`. Use the ES module text from `await bundleWorker()` in bundle.js with compatibility date 2026-07-30 and nodejs_compat. Keep workers.dev, preview URLs, request logs, traces and observability off. Never collect callback URLs, request bodies, mail or credentials. Never expose player records to agents or models.

- Bind D1 as DB. Reproduce local.js’s Better Auth migrations, unique indexes, trigger and native OAuth client once. Use migration metadata for reruns. Preserve the generated 32-byte SECRET across deploys. Supply DISCORD_ID and DISCORD_SECRET privately. Omit LOCAL and DISCORD_AUTHORIZE.
- Configure [send_email](https://developers.cloudflare.com/email-service/configuration/send-bindings/) with `{"name":"MAIL","allowed_sender_addresses":["accounts@playheliopause.com"]}`. Use [structured send](https://developers.cloudflare.com/email-service/api/send-emails/workers-api/). Check plan independently and send one owner test before exposing the domain.
- Configure [ratelimits](https://developers.cloudflare.com/workers/runtime-apis/bindings/rate-limit/) with `{"name":"ATTEMPTS","namespace_id":"3101","simple":{"limit":10,"period":60}}` using an unused namespace. Counts are approximate per Cloudflare location and source IP. Mail requests share a counter. Each sign-in or linking route has its own. Better Auth also limits guesses per code.
- Attach account.playheliopause.com last. Only after it serves the site, build the main page with HELIOPAUSE_ACCOUNTS=1 and persist that setting for later builds. Keep it unset until then.

## Local checks

Discord’s [identify scope](https://discord.com/developers/docs/topics/oauth2#shared-resources-oauth2-scopes) provides the [username](https://discord.com/developers/docs/resources/user#user-object) alongside the stable ID. Only the ID identifies the account. To show the signed-in player which account is connected, we store the latest `@username` as text in the unused `user.image` column on connection and each Discord sign-in. Reserve this column for the handle until a migration moves it. It never supplies a pilot name or an image URL. Older connections show Discord until sign-in. Deleting the user row removes the handle.

Run `pnpm test` with Chrome. Only synthetic identities, temporary D1, captured mail and simulated Discord are used. For manual use, `pnpm dev` prints two loopback URLs. Refresh the inbox in a separate tab for the latest message. Nothing is delivered.

On 2026-12-30 both Better Auth packages were at the stable release 1.7.32. Check [upstream advisories](https://github.com/better-auth/better-auth/security/advisories) again before opening, especially email OTP attempt limits and OAuth email verification, and run `pnpm audit`.

## Privacy checks before opening

Before the first code goes out, turn off [Email preview](https://developers.cloudflare.com/email-service/observability/logs/#message-preview) for playheliopause.com. New domains default to keeping the full message for about seven days. Check the setting without opening any mail. Confirm Workers Logs, invocation logs and traces are off on the deployed Worker. Compare /privacy with the deployed configuration, including the Paid plan, sender and forwarding rule. Cloudflare still records [mail events](https://developers.cloudflare.com/email-service/observability/metrics-analytics/) and [suppressions](https://developers.cloudflare.com/email-service/concepts/suppressions/). The dashboard date selector is not a retention guarantee.

## Restoring accounts without undoing deletions

[D1 Time Travel](https://developers.cloudflare.com/d1/reference/time-travel/) is automatic for 30 days on Workers Paid and 7 on Free. Never serve a historical snapshot directly.

1. Take the account service offline and drain writes. Preserve the current bookmark. Before rolling back, have the owner preserve the complete set of current user IDs in private temporary storage. Keep all records out of tools used by agents, logs and tickets. If the current set is incomplete or unavailable, stop and recover an authoritative list first.
2. While offline, remove every restored user whose ID is absent from the current set, with foreign key cascades enabled. Match only by account ID, even when someone registered again with the same address. Clear pending verifications, sessions and launcher tokens so old credentials cannot resume. Reconcile later changes to linked sign-in methods before allowing sign-in.
3. Verify the count of restored users absent from the current set is zero and foreign key checks pass. If either check fails, stay offline. Discard the temporary ID set securely after reconciliation.

## Manual report proofs

The game posts the lower-case SHA-256 receipt digest as form field `digest` to
`/api/auth/oauth2/report-proof` with its game bearer token. Only the returned
`proof` goes in X-Report-Proof. It expires in 60 seconds. Never log either value.
The existing gameCode table must be installed.

Bind only the reports Worker to the account Worker's named
[RPC entrypoint](https://developers.cloudflare.com/workers/runtime-apis/bindings/service-bindings/rpc/)
`ReportVerifier`. After storing the report, call `consume(proof, digest)` with
the digest computed from the received bytes. Only strict true permits forwarding.
Any other result or exception leaves the report private. Keep the receipt identical.
Robert alone supplies the account Worker secret `TRUSTED_REPORT_USER_IDS` as a JSON
array of exact account IDs. Preserve it on updates. Absent or invalid means no forwarding.
