# Heliopause updater

[Install on Windows](../../docs/flight-guide.md#install-and-update) or build the launcher from this directory. The Rust client targets Windows x64 and Apple silicon. The earlier [local Mac launcher](../Launcher/README.md) uses a different feed format.

## Local browser sign-in

The release launcher uses only https://account.playheliopause.com. The first release with sign-in will be 7. Build the local harness with `FEATURES=local-accounts ./build.sh ../../Build/Accounts`. This enables `sample`, so the release publisher refuses it.

Run `pnpm dev` in [Tools/Accounts](../Accounts/README.md) and start the launcher with `HELIOPAUSE_ACCOUNT_ISSUER` set to the printed service origin (`http://127.0.0.1:PORT`, without a trailing slash). Use a synthetic pilot and the local inbox. The game inherits that origin. Without it a sample launcher makes no account requests and hides the controls.

The launcher uses an external browser with loopback and S256 (RFC 8252). Its rotating refresh token has a separate vault entry per origin. Play starts the game first, then sends a single-use code through the child's stdin. A missing service, a closed pipe or a game that ignores the code leaves Play available. Sign out clears the launcher item and attempts RFC 7009 revocation even if the vault fails.

## Build from an Apple silicon Mac

Install the Xcode command line tools. The helper below installs Rust and llvm-mingw into a directory you choose. Run these commands from `Tools/Updater`.

```sh
./tools.sh "$HOME/heliopause-tools"
source "$HOME/heliopause-tools/env"
./build.sh ../../Build/Updater
```

The output contains `HeliopauseSetup.exe` and `Heliopause Launcher.app`. The Mac app gets a local signature unless `SIGN_AS` names a Developer ID identity. Building a client does not publish anything.

For Windows alone, export `HELIOPAUSE_MAC=0` before running `build.sh` and `publish.sh`. The build needs Rust with the `x86_64-pc-windows-gnullvm` target and llvm-mingw on PATH. It skips Apple tools. The publisher takes only the EXE from `--launchers` even if an old app remains there, and refuses `--mac`. Use the Windows feed only. The shell publisher still reads the signing key from Keychain. Leave the setting unset or use `1` for both targets.

Windows and Mac read separate feeds, so a release for one cannot disturb the other. The Mac feed lies below the Windows one. Build the Mac app with its address and leave the installer from that run aside:

```sh
FEED_URL=https://dl.playheliopause.com/mac ./build.sh ../../Build/Updater-Mac
```

For browser downloads, follow Apple's [Notarizing macOS software before distribution](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution). On the signing Mac, run `xcrun notarytool store-credentials heliopause` once and enter the credentials at its prompts. Allow codesign to use the Developer ID Application identity when prompted. Use a fresh output folder.

```sh
SIGN_AS='Developer ID Application' NOTARY_PROFILE=heliopause \
  FEED_URL=https://dl.playheliopause.com/mac ./build.sh ../../Build/Updater-Mac-release
```

If several identities match, use the full certificate name in `SIGN_AS`. The app appears in the output folder only after Apple accepts it, stapler validates the attached ticket and Gatekeeper approves it. Give that app to the Mac feed publisher. It creates `Heliopause-Mac.zip` from the stapled app. The ZIP sent to Apple lacks the ticket.

The default client reads the Windows feed at `https://dl.playheliopause.com`. The published feed names no `place`, so each launcher loads from the address it asked. The two public verification keys in [release.pub](release.pub) are compiled into the client. The launcher checks the release signature and verifies downloaded pieces before assembling a new build beside the installed one. The launcher can return to the previous build if it is still on disk. The bootstrap program also keeps two slots for updates to the launcher itself. See [starter.rs](src/starter.rs) for the fallback behavior.

## Sign the Windows launcher on the owner’s Mac

Sign once per launcher version, before release trials, manifests or feed admission.
Use a trusted checkout of the matching release and a private destination folder.
Install [Jsign](https://ebourg.github.io/jsign/) 7.7 or later, osslsigncode 2.8 or later and Azure CLI.
The owner uses their existing Azure session. The short-lived access token travels
to Jsign through standard input. Keep Azure access off build and feed machines.

In `~/.config/heliopause/windows.json` set the account endpoint prefix,
account, certificate profile and exact validated publisher common name.
There is no default publisher.

```json
{"region":"weu","account":"ACCOUNT","profile":"PROFILE","publisher":"VALIDATED NAME"}
```

The command downloads the Microsoft Identity Verification Root Certificate
Authority 2020 from [Microsoft PKI](https://www.microsoft.com/pkiops/docs/repository.htm)
and checks its SHA-256 before use. It verifies both chains against that root.
No manual certificate installation is needed.

From Tools/Updater run

```sh
python3 -I sign-windows.py /path/to/returned/studio/output /path/to/private/signed
```

Read the unsigned SHA-256 directly from the authenticated build log for the
reviewed release commit. Enter it at the prompt. The command fetches
`HeliopauseSetup.exe` from the returned folder and checks that snapshot against
the hash of Cargo’s original binary before contacting Azure. Ignore checksums
supplied beside the download. The separate log protects against substitution
in transit or staging. A compromised builder or forged build log can defeat
this check. Stop if the source or log cannot be trusted.

Only an installer with a verified signature from the configured publisher
and a verified RFC 3161 timestamp leaves the temporary folder.
Keep the printed signed SHA-256. Return that exact installer to release staging as `winfeed/version-N/HeliopauseSetup.exe`.
Regenerate `sha256.txt` and `SHA256SUMS` there before freezing the release.
Use that file for both the download and `--launcher-windows`. The feed signer
records the BLAKE3 hash of the compressed launcher list. Compare its pending
entry with the list from the checked signed release before admitting the number.
Never sign again after generating the list.

On Windows verify the publisher and timestamp with `Get-AuthenticodeSignature`.
Check a fresh install and desktop start, then upgrade from the previous launcher,
compare the installed slot’s SHA-256 with the signed installer, fetch the next
game and exercise trial rollback from the original icon. Keep test certificates
and test feeds isolated from public releases.

## Build the Windows feed publisher on Linux

From `Tools/Updater`, with Rust, a C compiler, pkg-config and OpenSSL development headers installed, run

```sh
cargo build --release --locked --no-default-features --features publish --bin publish
```

This builds `target/release/publish` without a window system. Mac app verification and packaging still require Apple's tools. The default build includes the launcher and the publisher's `pictures` command when `publish` is enabled.

## Refresh the launcher artwork

From `Tools/Updater` on a Mac, render the shared [mark and lettering](../Mark/) in sRGB. The game UI uses linear colours.

```sh
cargo run --locked --features publish --bin publish -- icons target/art
cp target/art/{Mark,Name,Icon64}.png assets/
cp target/art/heliopause.ico windows/
iconutil -c icns target/art/Heliopause.iconset -o mac/Heliopause.icns
```

The same run exports `Square.png` and `Round.png` in `target/art`.

## Test changes

Run `./test.sh` on a Mac to exercise updates with test data. Some checks open windows. The icon check first verifies that LaunchServices passes both `open --env` and `--args` to a test app. If the development VM drops them, run from Terminal on a logged-in Mac desktop or use Studio apm1. `./test.sh windows` also cross-compiles the Windows test programs. Run those binaries on Windows to exercise the Windows code. The `sample` feature is for tests only.

## Independent builds

For a separate distribution, set `FEED_URL` to your HTTPS origin without a trailing slash. Override `PUBLIC_KEY` at build time with your own space-separated public keys. Keep signing keys and deployment settings outside the repository. The launcher version is the major component in [Cargo.toml](Cargo.toml), independent of the game build number.

[build.sh](build.sh) produces the client. [publish.sh](publish.sh) wraps the optional publishing tool. With `--to` it writes a local feed using a signing identity in your Keychain. Publishing to an object store also requires `STORE_URL` and credentials for that store. Game build notes come from [Changes.txt](../../Assets/Heliopause/Shore/Resources/Changes.txt).

The client reads `feed.json`, a signed description of the available builds. Each build references a compressed file list and content-addressed packs. [download.rs](src/download.rs) handles progress, cancellation and resuming partial downloads. [report.rs](src/report.rs) creates local diagnostic archives.

## Take a bad build back

Publish the last good build under the number of the bad one. If 0166 is bad and 0165 was good:

```sh
./publish.sh --windows FOLDER_OF_0165 --build 165 --again 166 --changes CHANGES_OF_0165
```

For the Mac feed give `--mac Heliopause.app` instead. Every launcher loads the files of 0165 by itself, mostly from what is still on the computer, and takes 0167 as usual. The launcher shows 0166 with the line "This is build 0165 again", the game itself says 0165. Use the number of the newest build: a higher one would keep the next real build away. Try it with `--to FOLDER` first. A save in a format that only the bad build knows does not open until a newer build comes.

Inter Regular and SemiBold are distributed under the [SIL Open Font License 1.1](assets/Inter-OFL.txt). See the [project notices](../../NOTICE.md) for licensing.
