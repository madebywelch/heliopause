#!/bin/bash
# Run only in a disposable Studio copy. Add a round trip to the isolated perf player.
set -eu
export HELIOPAUSE_PERF_RELEASE=1 HELIOPAUSE_SHIP=Swift HELIOPAUSE_SITE_SEED=1 HELIOPAUSE_PERF_SIZE=1600x900 HELIOPAUSE_PERF_LEGS=boarding
python3 - <<'PY'
from pathlib import Path
import os, re
route=Path("Tools/Tests/Perf/PerfRoute.cs")
text=route.read_text()
at=text.index('            if(Wants("settle"))',text.index('PERF title drawn'))
route.write_text(text[:at]+'''
            if(Wants("boarding"))
            {
                Leg("loading");
                game.RequestNew();
                for(int i=0;i<=4;i++)
                {
                    yield return null;
                    while(!game || game.Boarding)
                    {
                        yield return null;
                        if(!game) game=FindAnyObjectByType<Expedition>();
                    }
                    var expected=i%2==0?ShipType.Swift:ShipType.Kestrel;
                    if(game.AtTitle || game.Hull!=expected) throw new InvalidOperationException("Wrong arrival");
                    Leg("arrived"+i);
                    Debug.Log($"PERF arrived {expected.Name} {Time.realtimeSinceStartupAsDouble:F3}");
                    yield return For(3);
                    if(i==4) yield break;
                    if(i==0)
                    {
                        var origin=Place.Of(game.Berth);
                        string error="No dry site";
                        for(int angle=50;angle<410 && error!=null;angle+=10)
                        {
                            var p=origin.Tread(Quaternion.Euler(0,angle,0)*Vector3.forward*18);
                            if(OceanWorld.TryGround(p.East,p.North,out float ground))
                                error=Journey.PlaceShip(game,ShipType.Kestrel,new Place(p.World,p.East,p.North,ground),0,out _);
                        }
                        if(error!=null) throw new InvalidOperationException(error);
                        yield return For(4);
                    }
                    Leg("board"+i);
                    Debug.Log($"PERF leaving {expected.Name} {Time.realtimeSinceStartupAsDouble:F3}");
                    game.MeasureBoard();
                }
            }
'''+text[at:]+'''
namespace Heliopause
{
    public static partial class Journey
    {
        internal static ShipRecord Other => parked[0];
    }
    public sealed partial class Expedition
    {
        internal void MeasureBoard()
        {
            if(!Journey.Board(this,Journey.Other)) throw new InvalidOperationException("Save failed");
            ChangeShip(Departure.Resume,Journey.SavedShip,Journey.Seed);
        }
    }
}
''')
# Optional diagnostics in the disposable player only. The loading stages overlap,
# so time the actual calls around the first covered frames as well.
if os.getenv("BOARD_TRACE"):
    with route.open("a") as out:
        out.write('''
internal readonly struct BoardingSpan : System.IDisposable
{
    readonly string name;
    readonly long start;
    public BoardingSpan(string label) { name=label; start=Stopwatch.GetTimestamp(); }
    public void Dispose()
    {
        double elapsed=(Stopwatch.GetTimestamp()-start)/(double)Stopwatch.Frequency;
        if(elapsed>.080) Debug.Log($"BOARD {name} {elapsed:F3}");
    }
}
''')
    methods="Update|LateUpdate|OnGUI|Simulate|RestoreJourney|BeginSession|Awake|Start|PresentParked|PrepareWheel|PrepareToolRing"
    for path in Path("Assets/Heliopause/Runtime").glob("*.cs"):
        extra="|Settle|Prepare|Travel" if path.stem=="WayIn" else ""
        pattern=re.compile(r"\bvoid ("+methods+extra+r")\([^()\n]*\)\s*\{")
        source=path.read_text()
        traced=pattern.sub(lambda m: m[0]+f' using var boardingSpan=new global::BoardingSpan("{path.stem}.{m[1]}");',source)
        if traced!=source: path.write_text(traced)

PY
perf=Tools/Tests/Perf/perf.py
python3 "$perf" build . "$OUT/project" "$OUT/project/Board.app"
python3 "$perf" play "$OUT/project/Board.app" "$OUT/boarding"
grep -E '^BOARD |Ready after|PERF (arrived|leaving|PASS|FAIL)' "$OUT/boarding/player.log"
