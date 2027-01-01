#!/bin/bash
# build.sh [OUT] : builds launchers into OUT, HeliopauseSetup.exe and "Heliopause Launcher.app". Needs `source TOOLS/env`, see tools.sh.
# SIGN_AS names a Developer ID for the Mac launcher. Without it the signature is only valid on paper (ad hoc).
set -euo pipefail
cd "$(dirname "$0")"; . ./settings.sh
out=${1:-../../Build/Launcher}
if [[ $HELIOPAUSE_MAC == 1 && -n "${NOTARY_PROFILE:-}" ]]; then
    [[ -n "${SIGN_AS:-}" && "$SIGN_AS" != - ]] || { echo 'Set SIGN_AS to a Developer ID Application identity for notarization.' >&2; exit 1; }
    [[ -z "${FEATURES:-}" ]] || { echo 'Use a release build for notarization.' >&2; exit 1; }
    [[ ! -e "$out/Heliopause Launcher.app" ]] || { echo 'Choose a fresh output folder for notarization.' >&2; exit 1; }
fi
mkdir -p "$out"; out=$(cd "$out" && pwd -P)
[[ "$FEED_URL" == https://* && "$FEED_URL" != */ ]] || { echo 'Set FEED_URL in settings.sh first. It begins with https:// and has no slash at the end.' >&2; exit 1; }
[[ -z "$SECOND_URL" || "$SECOND_URL" == https://* ]] || { echo 'SECOND_URL in settings.sh begins with https://' >&2; exit 1; }
FEED_URL="$FEED_URL${SECOND_URL:+ $SECOND_URL}"
PUBLIC_KEY=${PUBLIC_KEY:-$(paste -sd ' ' release.pub 2>/dev/null || true)}
[[ "$PUBLIC_KEY" =~ ^[A-Za-z0-9+/]{43}=(\ [A-Za-z0-9+/]{43}=)*$ ]] || { echo 'There is no release.pub. Run make-key.sh once.' >&2; exit 1; }
export FEED_URL PUBLIC_KEY
targets=(--target x86_64-pc-windows-gnullvm)
if [[ $HELIOPAUSE_MAC == 1 ]]; then
    export MACOSX_DEPLOYMENT_TARGET=12.0
    targets+=(--target aarch64-apple-darwin)
fi
export CARGO_TARGET_X86_64_PC_WINDOWS_GNULLVM_LINKER=x86_64-w64-mingw32-clang CARGO_TARGET_X86_64_PC_WINDOWS_GNULLVM_RUSTFLAGS='-C target-feature=+crt-static'
number=$(sed -nE 's/^version = "([0-9]+)\..*/\1/p' Cargo.toml | head -1)
# FEATURES=sample makes launchers for tests. publish.sh refuses them.
cargo build --release --locked --bin Heliopause --features "${FEATURES:-}" "${targets[@]}"
windows=target/x86_64-pc-windows-gnullvm/release/Heliopause.exe
echo "Launcher $number unsigned SHA-256 from Studio build"
if command -v shasum >/dev/null; then shasum -a 256 "$windows"; else sha256sum "$windows"; fi
cp "$windows" "$out/HeliopauseSetup.exe"

[[ $HELIOPAUSE_MAC == 1 ]] || exit 0
stage=$(mktemp -d "$out/.launcher.XXXXXX")
trap 'rm -rf "$stage"' EXIT
app="$stage/Heliopause Launcher.app"; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp target/aarch64-apple-darwin/release/Heliopause "$app/Contents/MacOS/"
cp mac/Heliopause.icns "$app/Contents/Resources/"
plist="$app/Contents/Info.plist"; plutil -create xml1 "$plist"
put() { plutil -insert "$1" -string "$2" "$plist"; }
put CFBundleIdentifier com.madebywelch.heliopause.launcher
put CFBundleName 'Heliopause Launcher'
put CFBundleExecutable Heliopause
put CFBundleIconFile Heliopause
put CFBundlePackageType APPL
put CFBundleShortVersionString "$number"
put CFBundleVersion "$number"
put LSMinimumSystemVersion 12.0
put NSHumanReadableCopyright madebywelch
plutil -insert NSHighResolutionCapable -bool true "$plist"
if [[ -n "${SIGN_AS:-}" ]]; then codesign --force --options runtime --timestamp --sign "$SIGN_AS" "$app"; else codesign --force --options runtime --timestamp=none --sign - "$app"; fi
codesign --verify --strict "$app"
if [[ -n "${NOTARY_PROFILE:-}" ]]; then
    ditto -c -k --keepParent "$app" "$stage/submit.zip"
    if ! xcrun notarytool submit "$stage/submit.zip" --keychain-profile "$NOTARY_PROFILE" --wait --output-format plist > "$stage/result.plist" ||
       [[ $(plutil -extract status raw "$stage/result.plist") != Accepted ]]; then
        echo 'Notarization failed. Check the submission with xcrun notarytool log.' >&2
        if [[ -s "$stage/result.plist" ]]; then plutil -p "$stage/result.plist" >&2; fi
        exit 1
    fi
    xcrun stapler staple "$app"
    xcrun stapler validate "$app"
    spctl --assess --type execute --verbose "$app"
else
    rm -rf "$out/Heliopause Launcher.app"
fi
mv "$app" "$out/"
app="$out/Heliopause Launcher.app"
ls -l "$out/HeliopauseSetup.exe" "$app/Contents/MacOS/Heliopause" | awk '{printf "%.1f MB  ", $5/1e6; $1=$2=$3=$4=$5=$6=$7=$8=""; print}'
