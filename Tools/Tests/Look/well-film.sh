#!/bin/bash
# Run from the project root with the completed well-film capture directory.
# Sound is cut from ship effects. The ramp motor stands in for the two rams.
set -eu
frames=${1:?Supply the well-film directory}
for ((i=0;i<408;i++)); do
    printf -v frame "%s/well-%04d.png" "$frames" "$i"
    [[ -s "$frame" ]] || { echo "Missing $frame" >&2; exit 1; }
done
ship=Assets/Heliopause/Audio/Resources/Ship
ffmpeg -n -hide_banner -loglevel error -framerate 24 -i "$frames/well-%04d.png" \
 -i "$ship/EngineTurnstone.ogg" -i "$ship/GearSettle1.wav" -i "$ship/RampUp.wav" \
 -i "$ship/RigLock.wav" -i "$ship/RigCouple.wav" -i "$ship/RigStone.ogg" -i "$ship/CoolantPump.ogg" \
 -filter_complex '
 [1:a]afade=t=in:d=0.04,afade=t=out:st=1.5:d=1.8[engine];
 [2:a]adelay=1220:all=1,volume=1.9[feet];
 [3:a]asetrate=27000,aresample=48000,afade=t=in:d=0.18,afade=t=out:st=6.6:d=0.4,volume=3,adelay=3500:all=1[ram];
 [4:a]adelay=10500:all=1[lock];
 [5:a]adelay=11250:all=1[joint];
 [6:a]afade=t=in:d=0.12,adelay=11250:all=1[stone];
 [7:a]volume=0.42[bed];
 [engine][feet][ram][lock][joint][stone][bed]amix=inputs=7:normalize=0,alimiter=limit=0.83:level=false,afade=t=out:st=16.55:d=0.45[mix]' \
 -map 0:v -map '[mix]' -t 17 -c:v libx264 -crf 16 -pix_fmt yuv420p -preset fast -c:a aac -b:a 192k -ar 48000 -ac 2 -movflags +faststart "${2:-Turnstone.mp4}"
