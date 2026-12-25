#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
: "${PUBLIC_KEY:?Use the base64 public key from release public-key KEY}"
if [[ ! "$PUBLIC_KEY" =~ ^[A-Za-z0-9+/]{43}=$ ]]; then
    echo 'Invalid release public key' >&2
    exit 1
fi
dest=${DEST:-"$PWD/../../Build/Heliopause Launcher.app"}
mkdir -p "$(dirname "$dest")"
if [[ -e "$dest" ]]; then
    echo "Choose a new DEST. Already exists at $dest" >&2
    exit 1
fi
stage=$(mktemp -d "$(dirname "$dest")/.launcher.XXXXXXXX")
trap 'rm -rf -- "$stage"' EXIT
contents="$stage/Heliopause Launcher.app/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources"
swiftc -swift-version 6 -O -warnings-as-errors -target "$(uname -m)-apple-macosx14.0" Core.swift Launcher.swift -o "$contents/MacOS/Launcher"
cp Orbit.jpg ../../Assets/StreamingAssets/Source.txt "$contents/Resources/"
plist="$contents/Info.plist"
plutil -create xml1 "$plist"
put() { plutil -insert "$1" -string "$2" "$plist"; }
put CFBundleIdentifier com.madebywelch.heliopause.launcher
put CFBundleName 'Heliopause Launcher'
put CFBundleExecutable Launcher
put CFBundlePackageType APPL
put CFBundleShortVersionString 0.1.0
put CFBundleVersion 1
put LSMinimumSystemVersion 14.0
put ReleasePublicKey "$PUBLIC_KEY"
if [[ -n "${FEED_URL:-}" ]]; then
    [[ "$FEED_URL" == https://* ]] || { echo 'Remote feed requires HTTPS.' >&2; exit 1; }
    put ReleaseFeed "$FEED_URL"
fi
plutil -lint "$plist"
codesign --force --options runtime --timestamp=none --sign - "$stage/Heliopause Launcher.app"
codesign --verify --strict "$stage/Heliopause Launcher.app"
mv "$stage/Heliopause Launcher.app" "$dest"
echo "Built $dest"
