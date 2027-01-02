#!/usr/bin/env python3
"""Measure frame times in a built player along a fixed route.

perf.py build SOURCE CACHE APP   make a development player with the route inside
perf.py play APP OUT             run it alone on this Mac and print the report
perf.py four APP OUT             measure a crew host with three local snapshot clients and reload each save
perf.py machines APP OUT         time a fixed deck with 0, 5, 20, 60 active furnaces and Continue
perf.py homes APP OUT            time empty ground and 50, 200, 800 panels before and after Continue
perf.py digging APP OUT          measure excavations and revisit each after Continue
perf.py view APP OUT             run one view of LookViews in the player, HELIOPAUSE_LOOK_VIEWS names it
perf.py explain CACHE OUT        name the calls inside the longest traced frames
perf.py report OUT               print the report again
perf.py survey APP OUT SOURCE    visit every world and weather, renew both Pipelines assets of SOURCE
perf.py first APP OUT SOURCE     renew only PipelinesFirst, the part that the first minute needs
perf.py add STATE SOURCE         put a recording of the doorway (HELIOPAUSE_PERF_RECORD=1) into both, after a renewal
perf.py compare SOURCE           count both lists and name what only the first one has

Each play starts with fresh High settings. Doorway and hover switch to Low for the flight.
HELIOPAUSE_PERF_PRESET (Low, Medium, High or Ultra) overrides both choices.
The route reads HELIOPAUSE_PERF_LEGS (cabin,foot,scan,trike,ships,satellites,dig,dunes,climb,sky,crash,skid,cost,snow,space,afloat,yard,woods and, only when named, flight or present), _CAP (60, or 0 for
no limit), _SYNC (0 leaves the display out of it), _SIZE, _WEATHER, _CLIMB, _TRACE, _SHOTS (1 saves live
frames of space), _SCALE (pixels per
axis during cost) and _WARM (1 keeps the compiled shaders of the
last run). HELIOPAUSE_PERF_RELEASE=1 builds a release player, which times
scripts honestly but names no markers. HELIOPAUSE_PERF_DEEP=1 for build, play and
explain names every C# call in the first second of each leg. Its times are inflated and
buffer writes add 300 ms and more to random calls, so look at frames by number.
HELIOPAUSE_PERF_LEGS=keep checks ground reuse over both Vespers, Ochre and Lumen.
Use foot,dig,keep to include prints and a pit. Ignore timings with keep enabled.
It dyes the cache magenta and reads it back after each frame. PERF ground logs
count intact magenta pixels, a lower bound after filtering. Expect zero by frame
four at rest. The moving probe shifts the origin half a metre per frame.
For journey use HELIOPAUSE_SHIP=Swift HELIOPAUSE_SITE_SEED=987735 and a fresh output folder.
It presses Enter five seconds after the menu appears and tries a step when the cabin opens.
For settle use HELIOPAUSE_SHIP=Swift HELIOPAUSE_SITE_SEED=2698193129 HELIOPAUSE_PERF_SYNC=0.
Legs settle,short stop after the pad, before its weld and the ore.
Set HELIOPAUSE_PERF_SAVE to a journey file for Continue. HELIOPAUSE_PERF_RECORD=1
saves cumulative state traces between actions and invalidates timing.
For doorway use HELIOPAUSE_SHIP=Swift HELIOPAUSE_SITE_SEED=987735 HELIOPAUSE_PERF_SIZE=3456x2168
HELIOPAUSE_PERF_CAP=-1 HELIOPAUSE_PERF_METAL=1. It walks in and out of Swift ten times beside a shelter,
HELIOPAUSE_PERF_DAMAGE=1 with a bent hull. HELIOPAUSE_PERF_FLOOR sets the least ms that explain names.
For hover set HELIOPAUSE_PERF_SAVE to the .sav of a shot from the helm in the air and _STATE to its .json, with _SIZE and _METAL as for doorway.
It prices the view from the helm and from outside. HELIOPAUSE_PERF_SHOT=1 saves both ways to paint the ground.
For present use HELIOPAUSE_SHIP=Swift HELIOPAUSE_SITE_SEED=987735 HELIOPAUSE_PERF_WEATHER=Clear
HELIOPAUSE_PERF_SIZE=1900x933 and leave _SYNC unset. Each view runs uncapped,
then synced and software 60 in both orders, then uncapped again. gpu.tsv pairs
each CPU frame and its present wait with the same Metal timing sample.
HELIOPAUSE_PERF_SECONDS shortens the synced and capped legs from 60.
HELIOPAUSE_PERF_METAL=1 inserts metaltrace.m and prints the time each picture stayed
on screen and what surrounded the longest waits for a drawable. For development builds and shader recordings,
set UNITY_EDITOR to a Unity executable with Mac development player support. Do not use the machine during play.
"""
import bisect
import contextlib
import csv
import json
import os
from pathlib import Path
import re
import shutil
import statistics
import subprocess
import sys
import tempfile
import time

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
import verify

# Preferences, saves and compiled shaders must never mix with the real game.
NAME, IDENTIFIER = "HeliopausePerf", "com.madebywelch.heliopause.perf"

PIPELINES = "Assets/Heliopause/Shore/Resources/Pipelines.graphicsstate"
FIRST = PIPELINES.replace("Pipelines.", "PipelinesFirst.")


def editor(cache, method, out, log, *extra):
    version = (cache / "ProjectSettings/ProjectVersion.txt").read_text().split()[1]
    binary = os.environ.get("UNITY_EDITOR", f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")
    command = [binary, "-batchmode", "-projectPath", str(cache), "-logFile", str(log),
               "-executeMethod", "Heliopause.PerfBuilder." + method, *extra]
    with verify.unity_slot():
        return subprocess.run(command, env=dict(os.environ, **out)).returncode


def trace_join(runtime):
    # Only in the copied player. Fail if a probe moves or becomes ambiguous.
    for name, scopes in {
        "CrewSession": {"Tick": "internal void Tick()", "Present": "internal void Present(float dt)",
                        "Exchange": "void Exchange(float dt)"},
        "CrewDisplay": {"Display": "internal void Tick(CrewPilot[] pilots,CrewPilot me,float dt)"},
        "CrewShip": {"Ship": "public CrewShip(Expedition game,KestrelModel variant=null)"},
        "CrewSuit": {"Suit": "public CrewSuit(Expedition game, int peer)"},
    }.items():
        path = runtime / (name + ".cs")
        source = path.read_text()
        for part, signature in scopes.items():
            start = signature + "\n        {"
            if source.count(start) != 1:
                sys.exit(f"Missing or ambiguous join timer in {name} {signature}")
            source = source.replace(start, start + f"\n            using var joinTimer=new PerfRoute.JoinTimer(PerfRoute.Part.{part});")
        path.write_text(source)


def build(source, cache, app, prepare=None):
    env = {"HELIOPAUSE_PERF_APP": str(app)}
    wrapper = Path(os.environ.get("UNITY_EDITOR", ""))
    if os.environ.get("HELIOPAUSE_PERF_RELEASE") != "1" and wrapper.name == "editor":
        # Keep the farm wrapper for project checks and the warm Library. Its
        # default Unity silently substitutes a release player for development.
        unity = Path(os.environ.get("UNITY_REAL") or wrapper.parent / "perf-unity/Unity.app/Contents/MacOS/Unity")
        variants = unity.parents[3] / "PlaybackEngines/MacStandaloneSupport/Variations"
        player = variants / "macos_arm64_player_development_mono/UnityPlayer.app/Contents/Frameworks/UnityPlayer.dylib"
        if not unity.is_file() or not player.is_file():
            sys.exit(f"PERF missing development player for {unity}. Set UNITY_REAL to Unity with Mac development player support.")
        env["UNITY_REAL"] = str(unity)
    cache.mkdir(parents=True, exist_ok=True)
    for part in ("Assets", "Packages", "ProjectSettings"):
        subprocess.run(["rsync", "-a", "--delete", f"{source / part}/", f"{cache / part}/"], check=True)
    shutil.copy(HERE / "PerfBuilder.cs", cache / "Assets/Heliopause/Editor/")
    shutil.copy(HERE / "PerfRoute.cs", cache / "Assets/Heliopause/Runtime/")
    shutil.copy(HERE / "PerfCrew.cs", cache / "Assets/Heliopause/Runtime/")
    look = HERE.parent / "Look"
    runtime = cache / "Assets/Heliopause/Runtime"
    shutil.copy(look / "PlayerViews.cs", runtime)
    # Unity compiles this copy in the editor too, without Look's HomeRoundViews.cs.
    (runtime / "PlayerHomes.cs").write_text("#define HELIOPAUSE_PERF\n" + (look / "PlayerHomes.cs").read_text())
    if os.getenv("HELIOPAUSE_PAD_BUILD") == "1":
        for script in ("Pad/PadChecks.cs", "Crew/FoulAir.cs"):
            shutil.copy(HERE.parent / script, cache / "Assets/Heliopause/Runtime/")
    if os.getenv("HELIOPAUSE_HOME_BUILD") == "1":
        for script in (HERE.parent / "Home").glob("*.cs"):
            shutil.copy(script, cache / "Assets/Heliopause/Runtime/")
    if os.getenv("HELIOPAUSE_JOURNEY_BUILD") == "1":
        subprocess.run([sys.executable, "-B", HERE.parent / "Journey/stage.py", cache], check=True)
    session = cache / "Assets/Heliopause/Runtime/CrewSession.cs"
    if prepare:
        prepare(session.parent)
    session.write_text(session.read_text().replace("static uint FreshSeed() =>",
                                                   "static uint FreshSeed() => PerfRoute.CrewSeed ??"))
    if os.environ.get("HELIOPAUSE_PERF_JOIN") == "1":
        trace_join(session.parent)
    verify.player_terrain(cache / "Assets/Heliopause/Runtime", "PerfRoute.Terrain(DefaultTerrain)")
    # The skid leg has to be able to leave the ruts out.
    furrow = cache / "Assets/Heliopause/Runtime/Furrow.cs"
    furrow.write_text(furrow.read_text().replace("ImpactField.Lay(", "PerfRoute.Cut("))
    settings = cache / "ProjectSettings/ProjectSettings.asset"
    text = settings.read_text().replace("enableFrameTimingStats: 0", "enableFrameTimingStats: 1")
    text = text.replace("productName: Heliopause\n", f"productName: {NAME}\n")
    settings.write_text(text.replace("Standalone: com.madebywelch.heliopause\n", f"Standalone: {IDENTIFIER}\n"))
    log = cache / "perf-build.log"
    code = editor(cache, "Build", env, log, "-nographics")
    for line in sorted({l for l in log.read_text(errors="replace").splitlines() if "error CS" in l or l.startswith(("PERF", "Shader error"))}):
        print(line)
    return code


@contextlib.contextmanager
def slot(patience):
    # Wait for other checks to finish, for at most this many seconds.
    deadline = time.monotonic() + patience
    while True:
        with contextlib.ExitStack() as held:
            try:
                held.enter_context(verify.unity_slot())
            except RuntimeError:
                if time.monotonic() >= deadline:
                    raise
            else:
                yield
                return
        time.sleep(5)


def run_with_memory(command, env, timeout, out):
    # Sample from outside the release player. Unity profiler counters may be
    # unavailable there. RSS includes shared pages and is not a leak diagnosis.
    start = time.monotonic()
    with (out / "memory.tsv").open("w", buffering=1) as memory, subprocess.Popen(command, env=env) as player:
        try:
            print("seconds\trss_kib", file=memory)
            while player.poll() is None:
                elapsed = time.monotonic() - start
                if elapsed >= timeout:
                    raise subprocess.TimeoutExpired(command, timeout)
                rss = subprocess.run(["/bin/ps", "-o", "rss=", "-p", str(player.pid)],
                                     capture_output=True, text=True, timeout=5).stdout.strip()
                if rss.isdigit():
                    print(f"{elapsed:.2f}\t{rss}", file=memory)
                try:
                    player.wait(timeout=2)
                except subprocess.TimeoutExpired:
                    pass
            if player.returncode:
                raise subprocess.CalledProcessError(player.returncode, command)
        finally:
            if player.poll() is None:
                player.kill()


def four(app, out):
    if os.environ.get("HELIOPAUSE_SHARED") != "0":
        sys.exit("Set HELIOPAUSE_SHARED=0 for exclusive timing.")
    os.environ.update(HELIOPAUSE_PERF_LEGS="four", HELIOPAUSE_PERF_CAP="-1",
                      HELIOPAUSE_PERF_WARM="1", HELIOPAUSE_SHIP="Swift")
    os.environ.pop("HELIOPAUSE_PERF_SAVE", None)
    for state in ("together", "apart"):
        os.environ["HELIOPAUSE_PERF_CREW"] = state
        fresh = out / state
        for folder in (fresh, out / (state + "-continued")):
            os.environ["HELIOPAUSE_PERF_RESUME_CREW"] = str(fresh / "host.sav") if folder != fresh else ""
            play(app, folder, patience=1800)
            log = (folder / "player.log").read_text(errors="replace")
            if "PERF PASS" not in log or not table(folder / "memory.tsv"):
                sys.exit(f"Incomplete run in {folder}")


def homes(app, out, route):
    if os.environ.get("HELIOPAUSE_SHARED") != "0":
        sys.exit("Set HELIOPAUSE_SHARED=0 for exclusive timing.")
    os.environ.update(HELIOPAUSE_PERF_LEGS=route, HELIOPAUSE_PERF_CAP="-1",
                      HELIOPAUSE_PERF_WARM="1", HELIOPAUSE_SHIP="Swift")
    machines = route == "machines"
    for size in ((0, 5, 20, 60) if machines else (0, 1, 2, 4)):
        os.environ["HELIOPAUSE_PERF_MACHINES" if machines else "HELIOPAUSE_PERF_BLOCKS"] = str(size)
        count = size if machines else 50 * size ** 2
        fresh = out / str(count)
        os.environ.pop("HELIOPAUSE_PERF_SAVE", None)
        for folder in (fresh, out / f"{count}-continued"):
            if folder != fresh:
                os.environ["HELIOPAUSE_PERF_SAVE"] = str(fresh / "home.sav")
            play(app, folder, patience=1800)
            log = (folder / "player.log").read_text(errors="replace")
            if "PERF PASS" not in log or not table(folder / "memory.tsv"):
                sys.exit(f"Incomplete run in {folder}")


def play(app, out, patience=0, timeout=1500, library=None):
    out.mkdir(parents=True, exist_ok=True)
    if any(out.iterdir()):
        sys.exit("Choose an empty output directory.")
    if os.environ.get("HELIOPAUSE_PERF_PRESET", "High") not in ("Low", "Medium", "High", "Ultra"):
        sys.exit("HELIOPAUSE_PERF_PRESET must be Low, Medium, High or Ultra")
    env = dict(os.environ, HELIOPAUSE_PERF=str(out), HELIOPAUSE_SAVE_ROOT=str(out / "save"))
    if crew := env.get("HELIOPAUSE_PERF_RESUME_CREW"):
        root = Path(env["HELIOPAUSE_SAVE_ROOT"]) / "Crew" / "Host"
        root.mkdir(parents=True)
        shutil.copyfile(crew, root / "Journey.sav")
    if save := env.get("HELIOPAUSE_PERF_SAVE"):
        root = Path(env["HELIOPAUSE_SAVE_ROOT"])
        root.mkdir()
        shutil.copyfile(save, root / "Journey.sav")
    env.setdefault("HELIOPAUSE_SITE_SEED", "1")
    env.setdefault("HELIOPAUSE_SHIP", "Kestrel")
    width, height = env.get("HELIOPAUSE_PERF_SIZE", "2974x1466").split("x")
    binary = next((app / "Contents/MacOS").iterdir())
    if env.get("HELIOPAUSE_PERF_WARM") != "1":
        # A new build meets an empty Metal cache, as on its first launch.
        folder = subprocess.check_output(["getconf", "DARWIN_USER_CACHE_DIR"], text=True).strip()
        shutil.rmtree(Path(folder) / IDENTIFIER, ignore_errors=True)
    if library:
        env["DYLD_INSERT_LIBRARIES"] = str(library)
    elif env.get("HELIOPAUSE_PERF_METAL") == "1":
        tracer = out / "metaltrace.dylib"
        subprocess.run(["xcrun", "clang", "-dynamiclib", "-fobjc-arc", "-O2", "-Wno-deprecated-declarations",
                        *(w for f in ("AppKit", "Foundation", "Metal", "QuartzCore", "CoreVideo") for w in ("-framework", f)),
                        str(HERE / "metaltrace.m"), "-o", str(tracer)], check=True)
        env.update(DYLD_INSERT_LIBRARIES=str(tracer), HELIOPAUSE_PERF_METAL_OUT=str(out / "metal.tsv"))
    command = [str(binary), "-logFile", str(out / "player.log"), "-screen-fullscreen", "0",
               "-screen-width", width, "-screen-height", height]
    if env.get("HELIOPAUSE_PERF_DEEP") == "1":
        command.append("-deepprofiling")
    with slot(patience):
        if env.get("HELIOPAUSE_PERF_LEGS") in ("four", "homes", "machines", "digging"):
            run_with_memory(command, env, timeout, out)
        else:
            subprocess.run(command, env=env, timeout=timeout, check=True)
    report(out, f"{width}x{height}")


def view(app, out):
    """The picture that Look/render.sh takes in the editor, taken by the player."""
    out.mkdir(parents=True, exist_ok=True)
    if any(out.iterdir()):
        sys.exit("Choose an empty output directory.")
    env = dict(os.environ, HELIOPAUSE_LOOK=str(out), HELIOPAUSE_SAVE_ROOT=str(out / "save"))
    env.pop("HELIOPAUSE_PERF", None)
    env.setdefault("HELIOPAUSE_LOOK_VIEWS", "quarter")
    env.setdefault("HELIOPAUSE_SHIP", "Swift")
    env.setdefault("HELIOPAUSE_SITE_SEED", "1")
    width, height = env.setdefault("HELIOPAUSE_LOOK_SIZE", "1920x1080").split("x")
    # A Mac app, or the program itself where the player has no bundle.
    binary = next((app / "Contents/MacOS").iterdir()) if app.is_dir() else app
    # These two checks switch to 2560x1080 for the controller. AppKit can
    # clip that window to 931 lines. Use the release check's full window.
    name = env["HELIOPAUSE_LOOK_VIEWS"]
    if sys.platform == "darwin" and name in ("fixed-printer", "home-quests"):
        window = out / "release.dylib"
        subprocess.run(["xcrun", "clang", "-dynamiclib", "-fobjc-arc", "-O2", "-framework", "AppKit",
                        str(HERE / "release.m"), "-o", str(window)], check=True)
        env["DYLD_INSERT_LIBRARIES"] = str(window)
    log = out / "player.log"
    with slot(600):
        code = subprocess.run([str(binary), "-logFile", str(log), "-screen-fullscreen", "0", "-screen-width", width,
                               "-screen-height", height], env=env, timeout=900).returncode
    lines = log.read_text(errors="replace").splitlines()
    print("\n".join(l for l in lines if l.startswith("LOOK ") or "Exception" in l))
    ship = env["HELIOPAUSE_SHIP"].lower()
    labels = {
        "room-air": [f"room-air-{ship}-{state}" for state in ("whole", "leak")],
        "fixed-printer": ["fixed-printer", "printer-storage", "fixed-printer-pad"],
        "home-quests": ["quests-visor", "quests", "quests-preview-pad", "quests-furnace-pad"],
        "home-cases": ["home-case-0-door", "home-case-1-ready", "home-case-2-blocked", "home-case-3-placed"],
    }.get(name, [name])
    missing = [label for label in labels if not (out / (label + ".png")).is_file()]
    if code or "LOOK PASS" not in lines or missing:
        sys.exit(f"Player view failed (exit {code}, missing {missing}). See {log}")


def digging(app, out):
    if os.environ.get("HELIOPAUSE_SHARED") != "0":
        sys.exit("Set HELIOPAUSE_SHARED=0 for exclusive timing.")
    os.environ.update(HELIOPAUSE_PERF_LEGS="digging", HELIOPAUSE_PERF_CAP="-1",
                      HELIOPAUSE_PERF_WARM="1", HELIOPAUSE_SHIP="Swift")
    failed = []
    for minutes in (0, 15, 30, 60):
        os.environ["HELIOPAUSE_PERF_MINUTES"] = str(minutes)
        fresh = out / str(minutes)
        os.environ.pop("HELIOPAUSE_PERF_SAVE", None)
        for folder in (fresh, out / f"{minutes}-continued"):
            if folder != fresh:
                os.environ["HELIOPAUSE_PERF_SAVE"] = str(fresh / "digging.sav")
            play(app, folder, patience=1800)
            log = (folder / "player.log").read_text(errors="replace")
            memory = table(folder / "memory.tsv")
            frames = table(folder / "frames.tsv")
            if "PERF PASS" not in log or not memory:
                failed.append(folder)
                break
            for leg in ("excavation", "overhead 0", "overhead 1", "overhead 2"):
                # ps starts just before launch. Use the middle ten seconds to
                # stay clear of the transition and the startup clock offset.
                times = [float(f["at"]) for f in frames if f["leg"] == leg]
                rss = [int(m["rss_kib"]) for m in memory
                       if times and times[-1] - 12 <= float(m["seconds"]) <= times[-1] - 2]
                if not rss:
                    failed.append(folder)
                    break
                print(f"{folder.name} {leg} median RSS {statistics.median(rss)/1024:.1f} MiB")
    if failed:
        sys.exit(f"Incomplete digging runs: {failed}")


def record(app, out, ship, legs):
    # A failed route can still write a partial collection in Finish.
    os.environ["HELIOPAUSE_SHIP"] = ship
    os.environ["HELIOPAUSE_PERF_LEGS"] = legs
    # Leave room for both vehicles on four worlds and all three crashes.
    play(app, out, patience=1800, timeout=2100)
    state = out / "Pipelines.graphicsstate"
    log = (out / "player.log").read_text(errors="replace")
    lines = log.splitlines()
    if ("PERF recording True" not in lines or "PERF PASS" not in lines
            or (ship == "Swift" and not {"PERF aboard True ship Swift", "PERF aboard again True ship Swift"} <= set(lines))
            or not re.search(r"^PERF [1-9][0-9]* variants, [1-9][0-9]* states, saved True$", log, re.M)
            or re.search(r"PERF FAIL|Exception:|Crash!!!|Fatal error", log)
            or not state.is_file() or not state.stat().st_size):
        raise RuntimeError(f"Incomplete {ship} shader recording in {out}")
    return state


def first(app, out):
    # Swift keeps tracing after Continue to seed the full survey with foam and scans.
    os.environ.pop("HELIOPAUSE_PERF_STATES", None)
    os.environ["HELIOPAUSE_PERF_CONTINUE"] = "1"
    try:
        survey = record(app, out, "Swift", "start,survey")
        walk = out / "Walk.graphicsstate"
        if not walk.is_file() or not walk.stat().st_size:
            raise RuntimeError(f"Missing Swift walk in {out}")
        return drawn(walk), survey
    finally:
        del os.environ["HELIOPAUSE_PERF_CONTINUE"]


def aligned(found):
    # Unity 6 warms every state with the attachments of the last subpass in its
    # pass. On Metal those are constants inside the fragment shader, so the first
    # draw compiled the sky and the ground again, 1.8 s in one frame (hp-c1sj).
    # Such a state gets a copy of its pass that ends with its own subpass.
    # Check again with a new Unity.
    passes = {entry["first"]: entry["second"] for entry in found["m_RenderPassInfoMap"]}
    unused = {"inputs": {"attachments": [0] * 8, "activeAttachments": 0},
              "colorOutputs": {"attachments": [0] * 8, "activeAttachments": 0}, "flags": 0}
    shortened = {}
    for variant in found["m_VariantInfoMap"]:
        for state in variant["second"]["graphicsStateInfoSet"]:
            key, count = state["renderPass"], state["subPassIndex"] + 1
            whole = passes[key]
            if not 0 < count < whole["subPassCount"]:
                continue
            if (key, count) not in shortened:
                name = (key + count) % 2 ** 64
                if name in passes:
                    raise ValueError(f"Render pass {name} exists already")
                parts = whole["subPasses"]
                passes[name] = dict(whole, subPassCount=count, subPasses=parts[:count] + [unused] * (len(parts) - count))
                shortened[key, count] = name
            state["renderPass"] = shortened[key, count]
    found["m_RenderPassInfoMap"] = [{"first": key, "second": passes[key]} for key in sorted(passes)]
    return found


def keep_builder(found, first):
    # Swift draws the robot in daylight. In a yard, a lamp can cast shadows
    # with either sun keyword. Keep those measured combinations only for
    # layouts still drawn by the survey. The walk leaves no tyre prints.
    def key(v):
        # Emission on the lamp lens also changes the shadow caster variant.
        keywords = tuple(k for k in v["keywordNames"].split()
                         if "SHADOW" not in k and not (v["passIndex"] == 1 and k == "_EMISSION"))
        return (v["shaderAssetGUID"], v["shaderAssetLocalIdentifierInFile"],
                v["subShaderIndex"], v["passIndex"], keywords)

    # Continue draws Maker and Foam into RG11B10Float when leaving the cabin.
    # The Swift walk only records their RGBA16Float single-color pass.
    # First dig draws Packed Soil in RG11B10Float too, but the walk
    # records both forward variants in a merged pass (hp-me888).
    single_color = {
        "cb5274008f180e243f9ff7a511497613": 15356609372436288381,  # Maker
        "2f62cb78541c777d86187bf73a911d5a": 235578897188125187,    # Foam
        "aee7382a9c014687be5af259d9bd2256": 235578897188125187,    # Packed Soil
        "6df9f524945021957c3d8f1d470ef892": 235578897188125187,    # Packed Soil instanced
    }
    variants = found["m_VariantInfoMap"]
    current = {e["first"]["Hash"]: e["second"] for e in variants}
    drawn = {(key(v), json.dumps(s, sort_keys=True)) for v in current.values() for s in v["graphicsStateInfoSet"]}
    # The Swift walk records effects on. Release also draws the first shelter
    # and ore without them. Keep only the layouts traced in hp-ru2eb.
    settlement = {
        "d408254b9d1e0bc91c7ef992af7584ed": 16303280552405982358,  # Hull ForwardLit
        "473cf4265399b2c5a8b9a6445af11430": 2655274578388584954,   # Hull DepthNormalsOnly
        "caa3aa27d5f79b9dca3b7879f6ada12e": 235578897188125187,    # Lit ForwardLit
    }
    for entry in first["m_VariantInfoMap"]:
        v = entry["second"]
        # RobotFire.Feel loads Jet dust on first ground contact, even
        # without a visible puff. Swift can miss the single-shadow variant.
        if v["shaderName"] in ("Heliopause/Tyre tread", "Heliopause/Jet dust"):
            states = v["graphicsStateInfoSet"]
        elif entry["first"]["Hash"] in settlement:
            layout = settlement[entry["first"]["Hash"]]
            states = [s for s in v["graphicsStateInfoSet"] if s["vertexLayout"] == layout]
        elif (v["shaderName"] in ("Heliopause/Hull surface", "Universal Render Pipeline/Lit")
              and (v["passIndex"] == 1 or "_CASTING_PUNCTUAL_LIGHT_SHADOW" in v["keywordNames"].split())):
            states = [s for s in v["graphicsStateInfoSet"] if (key(v), json.dumps(s, sort_keys=True)) in drawn]
        elif entry["first"]["Hash"] in single_color:
            layout = single_color[entry["first"]["Hash"]]
            states = [s for s in v["graphicsStateInfoSet"] if s["vertexLayout"] == layout
                      and s["renderPass"] == 15945554207292896147 and s["subPassIndex"] == 0]
        else:
            continue
        if not states:
            continue
        target = current.get(entry["first"]["Hash"])
        if target is None:
            variants.append(dict(entry, second=dict(v, graphicsStateInfoSet=states)))
        else:
            have = target["graphicsStateInfoSet"]
            have.extend(s for s in states if s not in have)

    for field, table in (("vertexLayout", "m_VertexLayoutInfoMap"), ("renderPass", "m_RenderPassInfoMap"),
                         ("renderState", "m_RenderStateMap")):
        needed = {s[field] for e in variants for s in e["second"]["graphicsStateInfoSet"]}
        needed.difference_update(e["first"] for e in found[table])
        found[table].extend(e for e in first[table] if e["first"] in needed)


def renew(state, asset):
    # The farm compares the final survey file byte for byte with the installed list.
    with tempfile.TemporaryDirectory(dir=state.parent) as tmp:
        result = Path(tmp) / state.name
        found = aligned(json.loads(state.read_text()))
        first = asset.with_name(Path(FIRST).name)
        if first.exists():
            keep_builder(found, json.loads(first.read_text()))
        # The daylight walk misses Swift's night approach and exit. Keep the
        # exact 35 states timed together in hp-8ph0j in both renewed lists.
        merge_recording(found, Path(__file__).with_name("night.json"))
        result.write_text(json.dumps(found, indent=4))
        result.replace(state)
    with tempfile.TemporaryDirectory(dir=asset.parent) as tmp:
        staged = Path(tmp) / asset.name
        shutil.copy(state, staged)
        staged.replace(asset)


def add(state, asset):
    # Puts all that a short recorded route drew into a list without renewing it.
    # The doorway draws in Low what the survey in High never meets, like the
    # country in a helmet beside the door (hp-cli3r).
    whole = json.loads(asset.read_text())
    new = merge_recording(whole, state)
    asset.write_text(json.dumps(whole, indent=4))
    print(f"{new} states added to {asset.name}")


def merge_recording(whole, state):
    found = aligned(json.loads(state.read_text()))
    have = {e["first"]["Hash"]: e["second"]["graphicsStateInfoSet"] for e in whole["m_VariantInfoMap"]}
    new = 0
    for entry in found["m_VariantInfoMap"]:
        states = entry["second"]["graphicsStateInfoSet"]
        if not states:
            continue
        kept = have.get(entry["first"]["Hash"])
        if kept is None:
            whole["m_VariantInfoMap"].append(entry)
            new += len(states)
        else:
            fresh = [s for s in states if s not in kept]
            kept.extend(fresh)
            new += len(fresh)
    for name in ("m_VertexLayoutInfoMap", "m_RenderPassInfoMap", "m_RenderStateMap"):
        known = {e["first"]: e["second"] for e in whole[name]}
        for entry in found[name]:
            key = entry["first"]
            if key not in known:
                whole[name].append(entry)
            elif known[key] != entry["second"]:
                raise ValueError(f"Conflicting {name} key {key} in {state}")
    return new


def drawn(state):
    # The player builds the whole list while it records, which leaves every
    # variant in the recording. Only the drawn ones have a state.
    found = json.loads(state.read_text())
    found["m_VariantInfoMap"] = [v for v in found["m_VariantInfoMap"] if v["second"]["graphicsStateInfoSet"]]
    if not found["m_VariantInfoMap"]:
        raise RuntimeError(f"No Swift draws in {state}")
    kept = state.with_name("PipelinesFirst.graphicsstate")
    kept.write_text(json.dumps(found, indent=4))
    return kept


def variants(path):
    # The states of each variant. Some variants have none of their own.
    return {(v["shaderName"], v["subShaderIndex"], v["passIndex"], v["keywordNames"]):
            {json.dumps(state, sort_keys=True) for state in v["graphicsStateInfoSet"]}
            for v in (entry["second"] for entry in json.loads(path.read_text())["m_VariantInfoMap"])}


def compare(source):
    short, whole = variants(source / FIRST), variants(source / PIPELINES)
    for name, found in (("first", short), ("whole", whole)):
        print(f"{name} list: {len(found)} variants, {sum(map(len, found.values()))} states")
    new = {v: len(found - whole.get(v, set())) for v, found in short.items()}
    print(f"only in the first list: {len(short.keys() - whole.keys())} variants, {sum(new.values())} states")
    for v in sorted(short):
        if new[v] or v not in whole:
            print(f"  {new[v]} states{'' if v in whole else ' of a new variant'}: {v[0]} pass {v[2]} {v[3]}")


def survey(app, out, source):
    # The starter's first minute is a list of its own and the seed of the whole
    # one, which the longer routes with their own machinery add to.
    start, state = first(app, out / "Swift")
    for ship in ("Kestrel", "Dray", "Turnstone"):
        os.environ["HELIOPAUSE_PERF_STATES"] = str(state)
        state = record(app, out / ship, ship, "cabin,foot,dig,climb,survey,crash")
    renew(state, source / PIPELINES)
    renew(start, source / FIRST)


def table(path):
    with path.open() as handle:
        return list(csv.DictReader(handle, delimiter="\t"))


def spread(values):
    values = sorted(values)
    pick = lambda q: values[min(len(values) - 1, int(q * len(values)))]
    return pick(.5), pick(.95), pick(.99), values[-1]


def report(out, requested=None):
    log = (out / "player.log").read_text(errors="replace")
    print(f"{log.count('Exception:')} exceptions")
    if not re.search(r"^PERF leg title .* preset ", log, re.M):
        print("PERF preset unknown, rebuild the timing player before comparing runs")
    # Cached players only logged screen and camera. Never infer the request from the screen.
    size = re.search(r"^PERF .*?(?:requested (\d+x\d+) screen )?\d+x\d+ camera (\d+x\d+) focused ", log, re.M)
    if not size:
        sys.exit("Perf camera size missing from player.log")
    requested = requested or size[1]
    if not requested:
        print("PERF requested size unknown, native resolution unverified")
    elif requested != size[2]:
        message = f"PERF camera mismatch: requested {requested}, camera {size[2]}. No timings."
        if "PERF recording True" in log:
            print(message)
            return
        sys.exit(message)
    for line in log.splitlines():
        if line.startswith(("PERF", "Built")) and " | " not in line:
            print(line)
    frames = table(out / "frames.tsv")
    timing = table(out / "gpu.tsv") if (out / "gpu.tsv").exists() else []
    # Update i reports the preceding frame. With sync, Unity can spread a
    # stall across two delta times. Match both Update clocks to the Metal
    # frame boundaries instead. Anchor early so a lost sample cannot shift
    # the rest of the run into a plausible but incorrect pairing.
    aligned = {}
    if timing and any(f["leg"] == "builder" for f in frames):
        offsets = [float(f["at"]) * 1000 - int(t["frameStartTimestamp"]) / 1e6
                   for f, t in zip(frames, timing)]
        origin = statistics.median(offsets[:120])
        for i in range(1, len(offsets)):
            if max(abs(offsets[i - 1] - origin), abs(offsets[i] - origin)) < 3:
                aligned[i] = timing[i - 1]
    excluded = sum(t["leg"] == "unknown" for t in timing)
    if excluded:
        print(f"Excluded {excluded} timing samples at leg boundaries")
    all_timing = timing
    timing = [t for t in timing if t["leg"] != "unknown"]
    legs = list(dict.fromkeys(f["leg"] for f in frames))
    print(f"\n{'place':22}{'frames':>7}  median    p95    p99  worst  >25ms   main   p99  render  gpu(median p95)")
    for leg in legs:
        if "|" in leg:
            continue
        ms = [float(f["ms"]) for f in frames if f["leg"] == leg]
        row = [t for t in timing if t["leg"] == leg]
        render = [float(t["render"]) for t in row if float(t["render"]) > 0]
        gpu = [float(t["gpu"]) for t in row if float(t["gpu"]) > 0]
        work = spread([float(f["work"]) for f in frames if f["leg"] == leg])
        render_ms = f"{statistics.median(render):7.1f}" if render else "      -"
        gpu_ms = "%9.1f%7.1f" % spread(gpu)[:2] if gpu else "        -      -"
        print(f"{leg:22}{len(ms):7}" + "".join(f"{v:7.1f}" for v in spread(ms)) + f"{sum(v > 25 for v in ms):7}"
              + f"{work[0]:7.1f}{work[2]:7.1f}{render_ms}{gpu_ms}")
    costs([(f["leg"], float(f["ms"])) for f in frames], "frame")
    if any(t["leg"].startswith(("snow", "doorstep", "helm", "outside")) for t in frames):
        costs([(t["leg"], float(t["gpu"])) for t in timing if float(t["gpu"]) > 0], "GPU")
        costs([(f["leg"], float(f["work"])) for f in frames], "script")
    if (out / "metal.tsv").exists():
        metal(out, all_timing)
    names = [n for n in frames[0] if n not in ("at", "leg", "ms", "work", "altitude", "collections")]
    typical = {n: statistics.median(int(f[n]) for f in frames) for n in names}
    settlement = "landing" in legs and "builder" in legs
    title = "Frames over 25 ms from landing" if settlement else "30 longest frames"
    print(f"\n{title}, with every marker well above its own median (ms, or KB for memory)")
    settled = [i for i, f in enumerate(frames) if f["leg"] not in ("start", "title")]
    if settlement:
        first = next(i for i in settled if frames[i]["leg"] == "landing")
        selected = [i for i in settled if i >= first and frames[i]["leg"] != "drain" and float(frames[i]["ms"]) > 25]
    else:
        selected = sorted(settled, key=lambda i: -float(frames[i]["ms"]))[:30]
    for i in selected:
        f = frames[i]
        cause = sorted(((int(f[n]) - typical[n], n) for n in names if n != "PlayerLoop"), reverse=True)
        cause = [f"{n} {(int(f[n])) / (1024 if 'Allocated' in n else 1e6):.1f}" for d, n in cause
                 if d > (200000 if "Allocated" in n else 1.5e6)]
        swept = " collected" if i and f["collections"] != frames[i - 1]["collections"] else ""
        detail = f"#{i} work={f['work']} draws={f['Draw Calls Count']} " if settlement else ""
        if settlement:
            if i in aligned:
                t = aligned[i]
                detail += f"main={t['main']} wait={t['presentWait']} render={t['render']} gpu={t['gpu']} "
            else:
                detail += "timing unavailable "
        print(f"{detail}{float(f['ms']):6.1f} {f['leg']:12} t={float(f['at']):6.1f} h={f['altitude']:>6}{swept}  " + ", ".join(cause[:9]))


def metal(out, timing):
    rows = [dict(r, **{k: float(r[k]) for k in "abcd"}) for r in table(out / "metal.tsv")]
    if len(rows) >= 1 << 20:  # Limit in metaltrace.m, including older captures
        print(f"WARNING: Metal trace full at {len(rows)} rows. Later frames may be truncated.")
    # PerfRoute leaves delayed samples unassigned at each change of leg.
    # Extending the last known leg through them charges shutdown to ore.
    starts = [int(t["frameStartTimestamp"]) / 1e9 for t in timing]

    def leg(at):
        i = bisect.bisect(starts, at) - 1
        return timing[i]["leg"] if i >= 0 and at - starts[i] < .5 else "unknown"

    drawn = [r for r in rows if r["kind"] == "D"]
    called = [r for r in rows if r["kind"] == "H"]
    known = sum(r["b"] > 0 for r in called)
    # Without a time from the system, the call of the handler stands in for it.
    shown = sorted((r["b"] if known else r["a"], r["id"]) for r in called if r["b"] > 0 or not known)
    print(f"\nShown times from {'Metal' if known else 'the handler calls, Metal gives none here'}, {len(called)} calls, {known} times")
    # Older traces include idle workers.
    busy = {r["thread"] for r in rows if r["kind"] in "MDB"}
    rows = [r for r in rows if r["kind"] != "S" or r["thread"] in busy and r["b"] - r["a"] < 2]
    print(f"Metal: {len(drawn)} drawables, {len(shown)} shown, {sum(r['kind'] == 'B' for r in rows)} command buffers")
    label = "on screen, ms" if known else "handler gaps, ms"
    print(f"{label:22}{'gaps':>7}  median    p95    p99  worst  >33ms")
    held = {}
    late = []
    for (before, _), (now, number) in zip(shown, shown[1:]):
        previous, current = leg(before), leg(now)
        gap = (now - before) * 1000
        name = current if previous == current else "boundary"
        held.setdefault(name, []).append(gap)
        if gap > 33 and (name == "boundary" or name == "unknown"):
            late.append((number, gap, before, now))
    for name, ms in held.items():
        print(f"{name:22}{len(ms):7}" + "".join(f"{v:7.1f}" for v in spread(ms)) + f"{sum(v > 33 for v in ms):7}")
    if late:
        print("\nGaps over 33 ms outside a single known leg, with surrounding legs")
        for number, gap, before, now in late:
            left = bisect.bisect(starts, before) - 1
            right = bisect.bisect(starts, now) - 1
            while left >= 0 and timing[left]["leg"] == "unknown":
                left -= 1
            right = max(0, right)
            while right < len(timing) and timing[right]["leg"] == "unknown":
                right += 1
            source = timing[left]["leg"] if left >= 0 else "start"
            target = timing[right]["leg"] if right < len(timing) else "end"
            print(f"   drawable {number} {gap:.2f} ms between {source} and {target}")
    print("\nLongest waits for a drawable, with all that ended or began meanwhile (ms from the call)")
    for d in sorted((r for r in drawn if leg(r["a"]) not in ("unknown", "start", "title", "begin", "settle")), key=lambda r: r["a"] - r["b"])[:4]:
        start, end = d["a"], d["b"]
        print(f"== {(end - start) * 1000:.1f} ms {leg(start)} drawable {d['id']} asked {start:.4f} mode {d['d']:.0f}")
        near = []
        for r in rows:
            marks = [r[k] for k in "abcd" if r[k] > 1000]
            if marks and max(marks) > start - .03 and min(marks) < end + .015:
                near.append((min(marks), r))
        near.sort(key=lambda n: n[0])
        # The display link ticks all the time. Its longest gap says enough.
        ticks = [t for t, r in near if r["kind"] == "V"]
        print("   display link longest gap %.1f ms" % max([(b - a) * 1000 for a, b in zip(ticks, ticks[1:])] or [0]))
        near = [n for n in near if n[1]["kind"] != "V"]
        for _, r in near[:45] + near[45:][-15:]:
            print(f"   {r['kind']} {r['id']:>7} thread {r['thread']}" + "".join(f"{(r[k] - start) * 1000:10.2f}" if r[k] > 1000 else f"{'-':>10}" for k in "abcd"))


def costs(frames, what):
    # Compare each trial with the full image just before and after it, so that
    # drifting clocks and other programs cancel.
    spans = []
    for leg, ms in frames:
        if not spans or spans[-1][0] != leg:
            spans.append((leg, []))
        spans[-1][1].append(ms)
    spans = [(leg, statistics.median(ms)) for leg, ms in spans if "|" in leg and not leg.endswith("settle")]
    saved, full = {}, {}
    for i, (leg, ms) in enumerate(spans):
        place, name = (p.strip() for p in leg.split("|"))
        if name == "all":
            full.setdefault(place, []).append(ms)
            continue
        beside = [v for l, v in spans[max(0, i - 1):i + 2] if l == place + " | all"]
        if not beside:
            continue
        saved.setdefault(place, {}).setdefault(name, []).append(statistics.mean(beside) - ms)
    for place, names in saved.items():
        whole = statistics.median(full[place])
        if not whole:
            continue
        print(f"\n{place}: full {what} {whole:.2f} ms, and what each part adds (spread of the trials)")
        for name, values in sorted(names.items(), key=lambda n: -statistics.median(n[1])):
            print(f"  {name:40}{statistics.median(values):6.2f} ms {100 * statistics.median(values) / whole:4.0f}%   ({min(values):.1f} to {max(values):.1f})")


if __name__ == "__main__":
    action, paths = sys.argv[1:2], [Path(a).resolve() for a in sys.argv[2:]]
    if action == ["build"] and len(paths) == 3:
        sys.exit(build(*paths))
    elif action == ["four"] and len(paths) == 2:
        four(*paths)
    elif action in (["homes"], ["machines"]) and len(paths) == 2:
        homes(*paths, action[0])
    elif action == ["digging"] and len(paths) == 2:
        digging(*paths)
    elif action == ["view"] and len(paths) == 2:
        view(*paths)
    elif action == ["play"] and len(paths) == 2:
        play(*paths)
    elif action == ["survey"] and len(paths) == 3:
        survey(*paths)
        compare(paths[2])
    elif action == ["first"] and len(paths) == 3:
        start, _ = first(*paths[:2])
        renew(start, paths[2] / FIRST)
        compare(paths[2])
    elif action == ["add"] and len(paths) == 2:
        add(paths[0], paths[1] / FIRST)
        add(paths[0], paths[1] / PIPELINES)
    elif action == ["compare"] and len(paths) == 1:
        compare(*paths)
    elif action == ["explain"] and len(paths) == 2:
        sys.exit(editor(paths[0], "Explain", {"HELIOPAUSE_PERF": str(paths[1])}, paths[1] / "explain.log", "-nographics"))
    elif action == ["report"] and len(paths) == 1:
        report(*paths)
    else:
        sys.exit(__doc__)
