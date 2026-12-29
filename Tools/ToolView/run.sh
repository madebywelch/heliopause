#!/bin/bash
# run.sh OUT [builder|hose|monocular|scanner|foam ...|ground]: draws the tools without Unity, in seconds.
set -e
cd "$(dirname "$0")"; S=$(ls -d ~/heliosphere-farm/Unity/Unity.app/Contents/Resources/Scripting)/DotNetSdk; T=$(mktemp -d)
R=""; for d in $S/packs/Microsoft.NETCore.App.Ref/*/ref/net10.0/*.dll; do R="$R -r:$d"; done
$S/dotnet $S/sdk/*/Roslyn/bincore/csc.dll -nologo -optimize+ -langversion:latest -nowarn:CS0660,CS0661,CS8632,CS0649,CS0414 $R -out:$T/v.dll Shim.cs View.cs Ground.cs ../../Assets/Heliopause/Runtime/{FreightCasting,ToolCasting,FieldCasting,GroundKit,GroundCasting}.cs
echo '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' > $T/v.runtimeconfig.json
$S/dotnet $T/v.dll "$1" ../../Assets/Heliopause/Models/Resources/Glove.bytes "${@:2}"
rm -r $T
