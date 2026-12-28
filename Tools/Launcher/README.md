# Local Mac launcher

For the Windows installer and the Rust publisher, see the [cross-platform updater](../Updater/README.md). This directory contains the earlier Swift launcher and its local Mac test feed.

Open **Heliopause Launcher.app**. A fresh Mac needs **Install** once. The launcher checks the feed each time it opens. **Auto-update on open** installs a newer build when the game is closed. Click **Check for updates** for a manual check. A failed update leaves the current game available to play.

**Play** requests a 1280×800 window, even after a fullscreen session. Close any running copy of Heliopause before starting another. If a local Unity check holds the verification lock, wait for it to finish before pressing **Play** again.

When macOS restores an existing game, **Game running** replaces the ready status. Choose **Quit game** to request a normal exit without switching back to the game. Closing the launcher alone leaves the game running.

Select a build under **What to test** to see its signed notes. This does not switch the game. **Restore** verifies and switches to the saved build. Reopening the launcher respects that choice until a newer release arrives. To return sooner, click **Restore** beside the newer build. The number by **Play** identifies the installed version.

## Local test release

Use a Mac with the Swift 6 compiler, macOS 14 or later and the Unity project’s matching target architecture. The release tool uses the macOS frameworks and the system copies of ditto and codesign. It packages the entire application. The launcher itself is separate and stays installed across game updates.

From the root of a fresh checkout with a signed Unity player at `Build/Heliopause.app`, run the following for a new local feed. Keep the signing key outside the checkout, feed and game. To maintain an existing feed, use its original key.

```sh
Tools/Launcher/test.sh
mkdir -p Build
swiftc -swift-version 6 -O Tools/Launcher/Core.swift Tools/Launcher/Release.swift -o Build/release
key="$HOME/.heliopause/development.key"
export PUBLIC_KEY="$(Build/release keygen "$key")"
Tools/Launcher/build.sh
number=$(plutil -extract CFBundleVersion raw Build/Heliopause.app/Contents/Info.plist)
notes=$(printf 'Tools/Launcher/Notes/%04d.txt' "$((10#$number))")
Build/release publish-local "$key" Build/Heliopause.app Build/Updates "$notes"
open "Build/Heliopause Launcher.app"
```

When installed directly in Applications, the local launcher reads its feed from `~/Library/Application Support/Heliopause Launcher/Updates`. Use that folder as the output directory for `publish-local` on the test Mac. Outside Applications, keep the launcher with its sibling `Updates` folder. It stores verified games in `~/Library/Application Support/Heliopause Launcher`. A signed manifest covers the build number, executable hash, archive length and hash, and test notes. The launcher verifies the app bundle before switching builds and again at launch. Installs use a staging directory and an atomic state file. Only the current and previous builds appear in the restore controls. Older version directories can remain on disk.

## Publish the next game

1. Increment the Unity macOS build number and keep the in-game build label in sync. Each number identifies a single release. Keep the bundle identifier `com.madebywelch.heliopause`.
2. Add a file named for that build under `Tools/Launcher/Notes`. Write one to five short tests, one per line, up to 110 characters each. Use plain text. Describe the change and how to see it.
3. Run `Tools/Launcher/test.sh` to check the notes against the current macOS build number. The tests install signed sample players in a temporary folder and verify updates and offline restore from builds 0008, 0010 and 0015.
4. Build and verify the Mac player. Run `publish-local` again with the same key, the new app, feed and new notes file. Leave older release files intact. Rebuild the launcher only for a launcher change, a new key or a different feed URL.

Players can skip builds. Include the main changes since the last distributed build in the latest notes. **Restore** returns to the last installed build and its own notes, even offline.

When sharing a build, link to its exact source revision on the external release page. The launcher accepts plain text only and rejects links. If you distribute a modified build, update [the source notice](../../Assets/StreamingAssets/Source.txt) before building and check the [asset permissions](../../NOTICE.md).

## Friends and headless builds

The local build is ad hoc signed. For internet distribution, create a separate release key and give the headless builder access to it through secure storage. Build the launcher with the matching public key and `FEED_URL` set to the final HTTPS directory. Sign the launcher and game with Developer ID, notarize and staple both before packaging. Use [Apple’s distribution guide](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution) for the signing workflow.

Serve the versioned ZIP first, then atomically publish `manifest.json` with revalidation enabled. Use direct HTTPS URLs. Verify the downloaded archive on another Mac before sending out the launcher. No player login is required. Anyone who can access that URL can download the game. The signature verifies the publisher and cannot make a feed private.

The local prototype includes no hosting, delta patch generator, automatic publication or launcher self-update.
