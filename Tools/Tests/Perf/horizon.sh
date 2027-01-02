#!/bin/bash
# One editor, one compiler request at a time on a shared Studio.
set -eu
cd "$(dirname "$0")/../../.."
: "${OUT:?Set OUT to the Studio output directory}"
project="$OUT/project"
mkdir "$project"
cp -R Assets Packages ProjectSettings "$project/"
mkdir -p "$project/Assets/Editor"
cp Tools/Tests/Perf/HorizonCompile.cs "$project/Assets/Editor/"
version=$(awk '$1 == "m_EditorVersion:" { print $2 }' ProjectSettings/ProjectVersion.txt)
editor=${UNITY_EDITOR:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
python3 -B Tools/Tests/Perf/horizon.py "$editor" "$project"
