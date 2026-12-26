#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
scratch=$(mktemp -d "${TMPDIR:-/tmp}/heliopause-updater.XXXXXXXX")
scratch=$(cd "$scratch" && pwd -P)
server=
cleanup() {
    if [[ -n "$server" ]]; then kill "$server" 2>/dev/null || true; wait "$server" 2>/dev/null || true; fi
    rm -rf -- "$scratch"
}
trap cleanup EXIT
target=$(awk '$1 == "buildNumber:" { build=1; next } build && $1 == "Standalone:" { print $2; exit }' ../../ProjectSettings/ProjectSettings.asset)
if [[ ! "$target" =~ ^[1-9][0-9]{0,4}$ || ! -s $(printf 'Notes/%04d.txt' "$target") ]]; then
    echo "Expected a Unity macOS build number and matching launcher notes. Found '$target'." >&2
    exit 1
fi
swiftc -swift-version 6 -warnings-as-errors -D LAUNCHER_TESTS Core.swift Release.swift -o "$scratch/release"
swiftc -swift-version 6 -warnings-as-errors -D LAUNCHER_TESTS Core.swift LauncherTests.swift -o "$scratch/check"
cp -R Notes "$scratch/"
cd "$scratch"
key="$scratch/keys/private.key"
pin=$(./release keygen "$key")
[[ "$pin" == "$(./release keygen "$key")" && "$pin" == "$(./release public-key "$key")" ]]
[[ "$(stat -f '%Lp' "$key")" == 600 ]]
mkdir -p feed/large
dd if=/dev/zero of=feed/large/manifest.json bs=65536 count=1 2>/dev/null
echo 'PASS private key creation and reuse'
mkdir -p checkout/.git
if ./release keygen checkout/private.key > /dev/null 2>&1 || [[ -e checkout/private.key ]]; then exit 1; fi
echo 'PASS signing keys blocked in checkout'
chmod 644 "$key"
if ./release public-key "$key" > /dev/null 2>&1; then exit 1; fi
chmod 600 "$key"
echo 'PASS overexposed signing key rejected'
build() {
    local number=$1 executable=$2 identifier=$3 target=$4
    local app="$scratch/$target/Heliopause.app"
    mkdir -p "$app/Contents/MacOS"
    cp "$executable" "$app/Contents/MacOS/Heliopause"
    cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>$identifier</string>
<key>CFBundleExecutable</key><string>Heliopause</string>
<key>CFBundleVersion</key><string>$number</string>
<key>CFBundleShortVersionString</key><string>0.$number</string>
<key>CFBundlePackageType</key><string>APPL</string>
</dict></plist>
PLIST
    codesign --force --sign - "$app" 2>/dev/null
    shift 4
    ./release publish-local "$key" "$app" "$scratch/feed/$target" "$@"
}
id=com.madebywelch.heliopause.fixture
printf '  Check the cockpit.   \r\n' > first.txt
printf 'Inspect the inventory.\n  Use 6× magnification.  \n' > second.txt
build 4 /usr/bin/true "$id" first first.txt
build 4 /usr/bin/false "$id" reused
build 5 /usr/bin/true "$id" second second.txt
for note in Notes/[0-9][0-9][0-9][0-9].txt; do
    label=$(basename "$note" .txt)
    number=$((10#$label))
    build "$number" /usr/bin/true "$id" "$number" "$note"
done
reject_notes() {
    printf '%b' "$2" > invalid.txt
    if ./release publish-local "$key" first/Heliopause.app "feed/rejected-$1" invalid.txt > /dev/null 2>&1; then exit 1; fi
    [[ ! -e "feed/rejected-$1" ]]
    echo "PASS rejected $1 test notes before creating feed"
}
reject_notes empty ''
reject_notes whitespace '   \n'
reject_notes blank-line 'First.\n \nThird.'
reject_notes over-length "$(printf '%0111d' 0)"
reject_notes too-many 'a\nb\nc\nd\ne\nf'
reject_notes controls 'a\tb'
reject_notes link 'Read https://example.org/details'
reject_notes bare-link 'Read www.example.org'
printf '%0110d\nb\nc\nd\ne\n' 0 > limit.txt
./release publish-local "$key" first/Heliopause.app feed/limit limit.txt
echo 'PASS accepted five test notes including a 110-character line'
if build 5 /usr/bin/true com.example.different wrong > /dev/null 2>&1; then exit 1; fi
echo 'PASS invalid identifier rejected'
cp -R feed/first feed/tampered
cp -R feed/second feed/changed-notes
cp -R feed/second feed/corrupt
cp -R feed/second feed/truncated
python3 - <<'PY'
import pathlib, json, base64
file = pathlib.Path("feed/tampered/manifest.json")
wrapper = json.loads(file.read_text())
payload = json.loads(base64.b64decode(wrapper["payload"]))
payload["version"] = 9
wrapper["payload"] = base64.b64encode(json.dumps(payload).encode()).decode()
file.write_text(json.dumps(wrapper))
file = pathlib.Path("feed/changed-notes/manifest.json")
wrapper = json.loads(file.read_text())
payload = base64.b64decode(wrapper["payload"])
assert b"Inspect the inventory." in payload
wrapper["payload"] = base64.b64encode(payload.replace(b"Inspect the inventory.", b"Altered note.")).decode()
file.write_text(json.dumps(wrapper))
file = pathlib.Path("feed/corrupt/Heliopause-5.zip")
content = bytearray(file.read_bytes())
content[4] ^= 1
file.write_bytes(content)
pathlib.Path("feed/truncated/Heliopause-5.zip").write_bytes(content[:512])
PY
# Create two authenticated archives with bad app contents. The player must
# enforce bundle identity and code signing separately from release integrity.
for kind in mismatched unsigned; do
    mkdir -p "feed/$kind"
    if [[ $kind == mismatched ]]; then
        cp feed/first/Heliopause-4.zip "feed/$kind/Heliopause-5.zip"
    else
        codesign --remove-signature second/Heliopause.app
        ditto -c -k --keepParent second/Heliopause.app "feed/$kind/Heliopause-5.zip"
    fi
done
python3 -u - <<'PY' > "$scratch/port" 2> "$scratch/http.log" &
import os, http.server
os.chdir("feed")
class Handler(http.server.SimpleHTTPRequestHandler):
    def do_GET(self):
        if self.path.startswith("/redirect/"):
            self.send_response(302)
            self.send_header("Location", "/first/manifest.json")
            self.end_headers()
            return
        super().do_GET()
server=http.server.ThreadingHTTPServer(("127.0.0.1",0),Handler)
print(server.server_port)
server.serve_forever()
PY
server=$!
for ((n=0;n<100;n++)); do
    if [[ -s "$scratch/port" ]]; then break; fi
    sleep .05
done
[[ -s "$scratch/port" ]]
./check "$scratch/feed" "$pin" "http://127.0.0.1:$(cat "$scratch/port")" "$target"
