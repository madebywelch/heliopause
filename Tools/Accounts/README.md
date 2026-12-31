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

Run `pnpm test` with Chrome. Only synthetic identities, temporary D1, captured mail and simulated Discord are used. For manual use, `pnpm dev` prints two loopback URLs. Refresh the inbox in a separate tab for the latest message. Nothing is delivered.

On 2026-12-30 both Better Auth packages were at the stable release 1.7.32. Check [upstream advisories](https://github.com/better-auth/better-auth/security/advisories) again before opening, especially email OTP attempt limits and OAuth email verification, and run `pnpm audit`.
