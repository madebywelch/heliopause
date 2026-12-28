# The settings of the launcher. The first is built into it, so a change needs a new launcher.
# Where testers load from: the domain that is connected to the bucket, without a slash at the end, for example https://play.example.com
FEED_URL=${FEED_URL:-https://heliopause-dl.madebywelch.com}
# A second address, at another company, that launchers ask when the first does not answer. It may stay empty until the first is
# lost, but it has to be built into the launcher now. Then a copy of feed.json there leads everybody to the new place.
SECOND_URL=${SECOND_URL:-}
# Where publish.sh puts a release: https://ACCOUNT.r2.cloudflarestorage.com/BUCKET
STORE_URL=${STORE_URL:-}
# Names of the keys in the login keychain. The public halves of the first and of its spare lie in release.pub. The third belongs to the bucket.
KEY_NAME=${KEY_NAME:-Heliopause release key}
SPARE_NAME=${SPARE_NAME:-Heliopause spare key}
STORE_KEY_NAME=${STORE_KEY_NAME:-Heliopause store key}
# Another keychain than the login keychain, only for trying things out.
KEYCHAIN=${KEYCHAIN:-}
# What this Mac remembers of the last release, to notice when somebody else changed the bucket.
BOOK=${BOOK:-$HOME/Library/Application Support/Heliopause releases/book.json}

# The tool that publishes. A Mac without Rust can use one that was built on another Mac: PUBLISH=/path/to/publish.
publish_tool() {
    local folder; folder=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)
    if [[ -z "${PUBLISH:-}" ]]; then
        cargo build --release --quiet --locked --manifest-path "$folder/Cargo.toml" --features publish --bin publish
        PUBLISH="$folder/target/release/publish"
    fi
}
read_key() { security find-generic-password -s "$KEY_NAME" -w ${KEYCHAIN:+"$KEYCHAIN"}; }
# Two lines: the id, which the keychain keeps as the name of the account, and the secret.
read_store_key() {
    security find-generic-password -s "$STORE_KEY_NAME" ${KEYCHAIN:+"$KEYCHAIN"} | sed -n 's/^ *"acct"<blob>="\(.*\)"$/\1/p'
    security find-generic-password -s "$STORE_KEY_NAME" -w ${KEYCHAIN:+"$KEYCHAIN"}
}
