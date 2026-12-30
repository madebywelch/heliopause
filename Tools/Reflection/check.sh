#!/bin/bash
# Run on a Studio with the same dotnet and csc used for the game.
# bash Tools/Reflection/check.sh "$D" "$C" "$Q/Assembly-CSharp.dll" Tools/Tests
set -euo pipefail
dotnet=${1:?dotnet}
compiler=${2:?csc.dll}
game=${3:?game assembly}
tests=${4:?test sources}
roslyn=$(dirname "$compiler")
runtime="$("$dotnet" --list-runtimes | awk '/^Microsoft.NETCore.App / {gsub(/[][]/,"",$3); print $3 "/" $2}' | tail -1)"
work=$(mktemp -d "$(dirname "$game")/reflection.XXXXXXXX")
trap 'rm -rf "$work"' EXIT
refs=()
for dll in "$runtime"/*.dll; do refs+=("-r:$dll"); done
for dll in "$roslyn"/Microsoft.CodeAnalysis{,.CSharp}.dll; do
    ln -s "$dll" "$work/"
    refs+=("-r:$dll")
done
"$dotnet" "$compiler" -nologo -noconfig -nostdlib "${refs[@]}" -out:"$work/check.dll" "$(dirname "$0")/Check.cs"
"$dotnet" exec --runtimeconfig "$roslyn/csc.runtimeconfig.json" "$work/check.dll" "$game" "$tests" "${@:5}"
