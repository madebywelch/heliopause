#!/bin/sh
set -eu
cd "$(dirname "$0")"
export KESTREL_OUT="${KESTREL_OUT:-$PWD/..}"
export SAVE="${SAVE-1}" FINAL="${FINAL-1}" VIEWS="${VIEWS-Bow,Stern,Deck,Helm,Bridge,Saloon,Boarding,Engineering,Rear,Lounge,WetRoom,Companionway,Berth,Entrance}"
exec "${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}" --background --factory-startup -t "${THREADS:-3}" --python-exit-code 1 --python "$PWD/Kestrel.py"
