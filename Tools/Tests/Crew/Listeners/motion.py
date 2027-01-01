"""Offline hp-fos41. Run motion.py <.NET 8 SDK folder> with hp-sdlh5 history available."""
from pathlib import Path
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
REPLAY = "861803a89"


def source(name):
    path = (HERE / name).relative_to(ROOT)
    return subprocess.check_output(["git", "show", f"{REPLAY}:{path}"], cwd=ROOT, text=True)


def edit(text, old, new):
    if text.count(old) != 1:
        raise ValueError(f"Expected one replay hook for {old}")
    return text.replace(old, new)


def instrument(work, life):
    runtime = work / "Assets/Heliopause/Runtime"
    change = runtime / "CrewChange.cs"
    if life > 1:
        change.write_text(edit(change.read_text(), "Life=1, Longest=1.5", f"Life={life}, Longest={life}"))
    snapshot = runtime / "CrewSnapshot.cs"
    code = edit(snapshot.read_text(), "int count=0,total=0;", "int count=0,total=0; var tally=new Tally();")
    code = edit(code, "Put(w,writer.Scratch,link,flight,d,now);", """
                int start=w.Bytes;
                Put(w,writer.Scratch,link,flight,d,now);
                if(near!=null && Tally.Active)
                    tally.Add(d,beside[d.Rank].who.Metres,now,w.Bytes-start);""")
    code = edit(code, "return w.Written;", """
            if(near!=null && Tally.Active) tally.End(w.Bytes);
            return w.Written;""")
    code = edit(code, "Encode(scratch.Write(),s,d,now);", """
                if(Tally.Active) Interlocked.Increment(ref Tally.Encodes);
                Encode(scratch.Write(),s,d,now);""")
    path = work / HERE.relative_to(ROOT) / "Soak.cs.in"
    line = path.read_text().split("            foreach(int count in new[]")[0]
    line = edit(line, "line.Begin(step);", "line.Begin(step); CrewSnapshots.Tally.Active=step>=Warm;")
    line = edit(line, "var line=new Line();", "double worst=0; var line=new Line();")
    line = edit(line, "u.Pilot.Frame=u.Frame;", """
                        var truth=Pose(u.Id,group,u.Frame.Epoch,active);
                        if((u.Parts&1)!=0) worst=Math.Max(worst,Place.Distance(Place.Of(truth),Place.Of(u.Frame)));
                        if((u.Parts&8)!=0 && u.Frame.Grounded) worst=Math.Max(worst,Place.Distance(truth.Spot,u.Frame.Spot));
                        u.Pilot.Frame=u.Frame;""")
    line = edit(line, "long total=line.Bytes.Sum();", """
            if(!(worst<=.02)) throw new Exception($"error {worst}");
            CrewSnapshots.Tally.Report(line.Bytes[0],worst);
            long total=line.Bytes.Sum();""")
    path.write_text(line + "            Run(300,100,true,12.5e6);\n        }\n    }\n}\n")
    snapshot.write_text(edit(code, "internal sealed class CrewSnapshots\n    {",
                             "internal sealed class CrewSnapshots\n    {\n" + (HERE / "Motion.cs.in").read_text()))


def run(sdk, life):
    print("key lifetime", life, flush=True)
    # Hook the pinned compiler after its two host patches, inside the temporary tree only.
    replay = edit(source("line.py"), 'compiler = runpy', 'instrument(work, life)\n    compiler = runpy')
    with tempfile.TemporaryDirectory(dir=ROOT / "Temp") as folder:
        work = Path(folder)
        mirror = work / HERE.relative_to(ROOT)
        mirror.mkdir(parents=True)
        (mirror / "Line.cs.in").write_text(source("Line.cs.in"))
        scope = dict(__file__=str(HERE / "line.py"), __name__="replay", instrument=instrument, life=life)
        replay = edit(replay, '(HERE / "Line.cs.in")', '(folder / "Line.cs.in")')
        exec(replay, scope)
        program = scope["build"](work, sdk)
        subprocess.run([sdk / "dotnet", program], check=True)


if __name__ == "__main__":
    (ROOT / "Temp").mkdir(exist_ok=True)
    for seconds in (1, 2, 4, 8):
        run(Path(sys.argv[1]).resolve(), seconds)
