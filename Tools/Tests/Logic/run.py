"""Run the managed checks from the game root with python3 Tools/Tests/Logic/run.py."""
from concurrent.futures import ThreadPoolExecutor
import hashlib
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import tempfile
import time

HERE = Path(__file__).resolve().parent
TESTS = HERE.parent
ROOT = TESTS.parents[1]
TEMP = ROOT / "Temp/logic"
RELEASES = Path.home() / "Development/heliosphere/internal/store.noindex/linux"
CREW = {"TwoPilots", "NetChecks", "PlacesChecks", "WildlifeChecks", "MortalityChecks"}
FLIGHT = ["CheckShotHistory()", "CheckShotCosts()", "CheckShotNumbers()", "CheckRenderScale()"]
TRACKS = ["CrushMarks()"]

# SHA512 from Microsoft's .NET 8 release metadata for linux-x64.
VERSION = "8.0.408"
SHA512 = ("a9a1e54d10a37f91e1bd9b2e9e8ce6ed31917559898e4d6d36296bd5324f67cc"
          "7a13a9106703003cbebc5a7ee50188747ba816f5d828c0cb3a4a9f9920ebac4a")


def sdk_folder(work):
    installed = shutil.which("dotnet")
    for path in (os.getenv("DOTNET_ROOT"), Path(installed).resolve().parent if installed else None,
                 TEMP / VERSION):
        if path and list(Path(path).glob("sdk/8.*/Roslyn/bincore/csc.dll")):
            return Path(path).resolve()
    if sys.platform != "linux" or platform.machine() != "x86_64":
        sys.exit("Set DOTNET_ROOT to a .NET 8 SDK.")
    print(f"Caching Microsoft .NET SDK {VERSION} in {TEMP}", flush=True)
    archive = work / "sdk.tar.gz"
    url = f"https://dotnetcli.blob.core.windows.net/dotnet/Sdk/{VERSION}/dotnet-sdk-{VERSION}-linux-x64.tar.gz"
    subprocess.run(["curl", "-fsS", url, "-o", archive], check=True)
    digest = hashlib.sha512()
    with archive.open("rb") as stream:
        while block := stream.read(1024 * 1024):
            digest.update(block)
    if digest.hexdigest() != SHA512:
        sys.exit("SDK checksum mismatch")
    unpacked = work / VERSION
    unpacked.mkdir()
    subprocess.run(["tar", "-xzf", archive, "-C", unpacked], check=True)
    if not (TEMP / VERSION).exists():
        unpacked.rename(TEMP / VERSION)
    return TEMP / VERSION


def libraries(work):
    if "HELIOPAUSE_MANAGED" in os.environ:
        return Path(os.environ["HELIOPAUSE_MANAGED"]).resolve()
    releases = sorted(RELEASES.glob("Heliopause-*-Linux.tar.zst"))
    if not releases:
        sys.exit("No Linux release found. Set HELIOPAUSE_MANAGED to its Managed folder.")
    archive = releases[-1]
    print(f"Using managed libraries from {archive.name}", flush=True)
    # Never reference the release's Assembly-CSharp. Compile this checkout instead.
    subprocess.run(["tar", "-xf", archive, "-C", work, "--strip-components=3", "--wildcards",
                    "*/Managed/Unity*.dll", "*/Managed/Newtonsoft.Json.dll"], check=True)
    return work


def exclusions():
    # Whole fixtures are discovered afresh so new suites cannot disappear silently.
    mixed = {"RunChecks.cs", "Crew/GearChecks.cs", "Crew/WildlifeChecks.cs", "Crew/NetChecks.cs", "Crew/PlacesChecks.cs", "Home/HomeChecks.cs",
             "Home/FrameChecks.cs", "Home/PowerChecks.cs", "Home/PrinterChecks.cs", "Tracks/CrushChecks.cs"}
    mixed.update({"Crew/FuelCellChecks.cs", "Crew/HosePair.cs", "Crew/TouchPair.cs", "Crew/TransportChecks.cs"})
    covered = {"Moon/RockFindChecks.cs", "Crew/ChatChecks.cs", "Crew/MortalityChecks.cs", "Crew/MarineChecks.cs", "Crew/TracksChecks.cs",
               "Home/HearingChecks.cs"}
    print("Left out of mixed fixtures (only the reported checks and their callees run)")
    print("  Crew packet and join checks left out (18, including callees and integration checks)")
    print("    Resources: Ground, Terrain (Welcome and JoinGravity run with fixed survey input, restoring gravity on leaving does not), ClockChecks")
    print("    Native rotations: Golden, Seats, CheckRosterPacing, Collisions, Fuzz, CheckContacts, "
          "CheckTrikeService, CheckCellRange, CheckPlantPackets, CheckDamageWire, TrikePackets, RoverPackets, StrapRecords")
    print("    Integration: Sockets, CheckCellAuthority. HosePair and TouchPair run packet checks only.")
    print("  Crew/GearChecks CheckHeldTools, PlacesChecks SharedPlaces, WildlifeChecks WildlifePair")
    print("  Home/HomeChecks: ListenerRocks, ArrayCargo, ArrayTransfer, Addresses, Slopes, Refusals, "
          "Kits, Edits, Order, Founders, Nursery, Air, Records and scene checks")
    print("  Home/PowerChecks: Bus, Ledgered, Climate, Nights, Absence, ServerHour, "
          "FurnaceDay, StoredMelt, Cable, PrintOrders, Deliveries, TakenDownHot")
    print("  Home/PrinterChecks: Printers placement, live machines and JSON save checks")
    print("  Home/FrameChecks: all except Openings")
    print("  Tracks/CrushChecks: CrushPackets and driving scenes")
    print("  RunChecks: all except CheckShotHistory (including CheckShotCosts), CheckShotNumbers, CheckRenderScale")
    print("Other C# fixtures left out (Unity, player, editor, tools or unreviewed)")
    for folder in sorted({p.parent for p in TESTS.rglob("*.cs")}):
        names = [p.stem for p in sorted(folder.glob("*.cs"))
                 if p.relative_to(TESTS).as_posix() not in mixed | covered]
        if names:
            print(f"  {folder.relative_to(TESTS)}: {', '.join(names)}")
    sys.stdout.flush()


def methods(source, names):
    # Keep whole methods from mixed editor fixtures. Fail if the layout changes.
    text = source.read_text()
    for name in names:
        start = text.index(f"\n        static void {name}\n        {{")
        end = text.index("\n        }", start) + len("\n        }")
        yield text[start:end]


def compile_checks(work, sdk, lib):
    compiler = max(sdk.glob("sdk/8.*/Roslyn/bincore/csc.dll"))
    runtime = max(sdk.glob("shared/Microsoft.NETCore.App/8.*"), key=lambda p: tuple(map(int, p.name.split("."))))
    refs = [*runtime.glob("*.dll"), *lib.glob("Unity*.dll"), lib / "Newtonsoft.Json.dll"]
    files = [p for p in (ROOT / "Assets/Heliopause").rglob("*.cs") if "Editor" not in p.parts]
    for source in (TESTS / "Crew").glob("*.cs"):
        if source.stem in CREW:
            # Only the test's success log needs the engine.
            target = work / source.name
            text = source.read_text().replace('Debug.Log("CREW PASS "+Role+" "+message);', 'Logic.Check(ok,message);')
            text = text.replace('Debug.Log(', 'System.Console.WriteLine(')
            target.write_text(text.replace('static class NetChecks', 'static partial class NetChecks'))
            source = target
        files.append(source)
    for source in (TESTS / "Home").glob("*.cs"):
        if source.name == "HearingChecks.cs":
            target = work / source.name
            target.write_text(source.read_text().replace("UnityEngine.Debug.Log(", "Console.WriteLine("))
            source = target
        if source.name == "HomeChecks.cs":
            target = work / source.name
            target.write_text(source.read_text().replace('Debug.Log("PASS "+what);', 'Logic.Check(ok,what);'))
            source = target
        files.append(source)
    files.append(TESTS / "Moon/RockFindChecks.cs")
    driver = work / "Main.cs"
    selected = [*methods(TESTS / "RunChecks.cs", FLIGHT), *methods(TESTS / "Tracks/CrushChecks.cs", TRACKS)]
    driver.write_text((HERE / "Main.cs.in").read_text().replace("// METHODS", "\n".join(selected)))
    files.append(driver)
    for ref in refs:
        if ref.parent == lib and lib != work:
            (work / ref.name).symlink_to(ref)
    args = work / "check.rsp"
    args.write_text("".join(f'-r:"{p}"\n' for p in refs) + "".join(f'"{p}"\n' for p in files))
    subprocess.run([sdk / "dotnet", compiler, "-noconfig", "-nostdlib", "-nologo", "-unsafe",
                    "-langversion:10", "-warn:0", "-main:Heliopause.Logic", "-out:checks.dll",
                    f"@{args}"], cwd=work, check=True)
    return [sdk / "dotnet", "exec", "--runtimeconfig", compiler.with_name("csc.runtimeconfig.json"), "checks.dll"]


if __name__ == "__main__":
    start = time.monotonic()
    TEMP.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=TEMP) as folder:
        work = Path(folder)
        os.environ["TMPDIR"] = str(work)
        with ThreadPoolExecutor(2) as pool:
            sdk = pool.submit(sdk_folder, work)
            lib = libraries(work)
        sdk = sdk.result()
        ready = time.monotonic()
        command = compile_checks(work, sdk, lib)
        exclusions()
        result = subprocess.run(command, cwd=work)
    print(f"{ready-start:.1f}s setup, {time.monotonic()-ready:.1f}s compile and run")
    sys.exit(result.returncode)
