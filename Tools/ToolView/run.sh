#!/bin/bash
# run.sh OUT [builder|hose|monocular|scanner|foam|canister|lamp|air|kit|box|refill|claw+Dig|claw+Scan|claw+Build|claw+Look ...|ground|upgrade|ceramic]: draws the tools without Unity, in seconds.
# claw+Dig takes more words: +basic or +finned, +open without its front, +hose, +eye as its owner sees it.
set -e
cd "$(dirname "$0")"
S=${DOTNET_ROOT:-}
if [[ -z "$S" ]]; then
    editor=${UNITY_EDITOR:?Set UNITY_EDITOR to Unity or DOTNET_ROOT to a .NET 10 installation}
    if [[ ${editor##*/} == editor ]]; then
        editor="$(dirname "$editor")/Unity/Unity.app/Contents/MacOS/Unity"
    fi
    S="$(dirname "$editor")/../Resources/Scripting/DotNetSdk"
fi
T=$(mktemp -d)
trap 'rm -r "$T"' EXIT
R=()
for d in "$S"/packs/Microsoft.NETCore.App.Ref/*/ref/net10.0/*.dll; do R+=("-r:$d"); done
"$S/dotnet" "$S"/sdk/*/Roslyn/bincore/csc.dll -nologo -optimize+ -langversion:latest -nowarn:CS0660,CS0661,CS8632,CS0649,CS0414 "${R[@]}" -out:"$T/v.dll" Shim.cs View.cs Ground.cs Ceramic.cs ../../Assets/Heliopause/Runtime/{FreightCasting,ToolCasting,FieldCasting,CarryCasting,ClawCasting,ShellCasting,GroundKit,GroundCasting}.cs
echo '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' > "$T/v.runtimeconfig.json"
"$S/dotnet" "$T/v.dll" "$1" ../../Assets/Heliopause/Models/Resources/Glove.bytes "${@:2}"
