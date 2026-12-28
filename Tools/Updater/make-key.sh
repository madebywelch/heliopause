#!/bin/bash
# make-key.sh : makes the signing key and its spare once and puts them into the login keychain. Only the public halves are shown.
# Every launcher accepts both. The spare is for the day when the first one is stolen or lost, so it must not stay on this Mac.
set -euo pipefail
cd "$(dirname "$0")"; . ./settings.sh
for name in "$KEY_NAME" "$SPARE_NAME"; do
    if security find-generic-password -s "$name" ${KEYCHAIN:+"$KEYCHAIN"} >/dev/null 2>&1; then echo "There is already a key named '$name'. Nothing was changed." >&2; exit 1; fi
done
if [[ -e release.pub ]]; then echo 'release.pub exists already, but its key is not in this keychain. Nothing was changed.' >&2; exit 1; fi
publish_tool
# Nobody is trusted to read them (-T ""), so macOS asks for each one now, and again at every release.
echo 'macOS asks twice now whether "security" may read a key. Click Allow. If it does not ask, the keys are open to every program: tell the one who wrote this.' >&2
make() {
    local pair; pair=$("$PUBLISH" new-key)
    # Through the standard input, so that the key never stands in a list of running programs.
    printf 'add-generic-password -a release -s "%s" -w "%s" -T ""%s\n' "$1" "${pair%%$'\n'*}" "${KEYCHAIN:+ \"$KEYCHAIN\"}" | security -i >&2
    [[ "$(KEY_NAME=$1; read_key | "$PUBLISH" public)" == "${pair##*$'\n'}" ]] || { echo 'The keychain did not keep the key.' >&2; exit 1; }
    echo "${pair##*$'\n'}"
}
first=$(make "$KEY_NAME"); spare=$(make "$SPARE_NAME")
printf '%s\n' "$first" "$spare" > release.pub
echo "Done. The public halves are in release.pub: $first $spare"
echo "Copy both keys from Keychain Access into a password manager now. Then delete '$SPARE_NAME' from Keychain Access."
