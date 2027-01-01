"""hp-y0lzi. Run sparse.py <.NET 8 SDK folder> with hp-fos41 history available."""
from pathlib import Path
import subprocess
import sys

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]


def prior(name):
    path = (HERE / name).relative_to(ROOT)
    return subprocess.check_output(["git", "show", f"f311c3aaa:{path}"], cwd=ROOT, text=True)


def measure(work, life):
    instrument(work, life)
    runtime = work / "Assets/Heliopause/Runtime"
    change = runtime / "CrewChange.cs"
    code = edit(change.read_text(), "// Three numbers", (HERE / "Sparse.cs.in").read_text() + "\n        // Three numbers")
    code = edit(code, "if(part==CrewFrame.Part.Hull) Hull", """
            if(!w.Reading) Current.Begin(part==CrewFrame.Part.Body,f.Pitch,key.Pitch);
            if(part==CrewFrame.Part.Hull) Hull""")
    code = edit(code, "w.Int(ref bits,0,23);", """
            if(!w.Reading) Current.Three(a,b,c,bits);
            w.Int(ref bits,0,23);""")
    code = edit(code, "w.Flag(ref level);", """
            if(!w.Reading) Current.Turn(level,y,step);
            w.Flag(ref level);""")
    change.write_text(code)

    path = work / HERE.relative_to(ROOT) / "Soak.cs.in"
    line = edit(path.read_text(), "host.Survey();\n            host.urgent", """
            CrewSnapshots.Tally.Host=host.frames;
            host.Survey();
            host.urgent""")
    if varied:
        line = edit(line, line[line.index("            if(job==2)"):line.index("\n        }\n\n        static void Run")],
                    (HERE / "Varied.cs.in").read_text())
    path.write_text(line)

    snapshot = runtime / "CrewSnapshot.cs"
    code = edit(snapshot.read_text(), "internal int Size,ChangeSize;", """
            internal int Size,ChangeSize;
            internal CrewChange.Correction Cost;""")
    code = edit(code, "if(scratch.Ok)", """
                if(Tally.Active && this==Tally.Host) Tally.Source.Count(CrewChange.Current);
                if(scratch.Ok)""")
    code = edit(code, "lead.ChangeSize=scratch.Written.Length;", """
                    lead.ChangeSize=scratch.Written.Length;
                    lead.Cost=CrewChange.Current;""")
    code = edit(code, "static long actual,packed;", """
            internal static CrewSnapshots Host;
            internal static CrewChange.Correction Source;
            static CrewChange.Correction deliveries;
            static long actual,packed,sparse,saved;
            int saving;""")
    code = edit(code, "change+=lead.ChangeSize;", """{
                        change+=lead.ChangeSize;
                        saving+=lead.Cost.Saving(lead.ChangeSize);
                        lock(sums) deliveries.Count(lead.Cost);
                    }""")
    code = edit(code, "Interlocked.Add(ref packed,Wire(projected));", """
                Interlocked.Add(ref packed,Wire(projected));
                Interlocked.Add(ref saved,saving);
                Interlocked.Add(ref sparse,Wire(projected-saving));""")
    code = edit(code, 'Console.WriteLine($"actual', """
                Console.WriteLine($"source {Source}");
                Console.WriteLine($"deliveries {deliveries} saved {saved} sparse {sparse}");
                Console.WriteLine($"actual""")
    snapshot.write_text(code)


if __name__ == "__main__":
    (ROOT / "Temp").mkdir(exist_ok=True)
    replay = prior("motion.py").replace('(HERE / "Motion.cs.in").read_text()', 'prior("Motion.cs.in")')
    scope = dict(__file__=str(HERE / "motion.py"), __name__="motion", prior=prior)
    exec(replay, scope)
    edit, instrument = scope["edit"], scope["instrument"]
    scope["instrument"] = measure
    for varied in (False, True):
        print("varied" if varied else "circle", flush=True)
        scope["run"](Path(sys.argv[1]).resolve(), 2)
