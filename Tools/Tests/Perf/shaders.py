"""python3 Tools/Tests/Perf/shaders.py [Horizon.shader Regional.hlsl ...]

Check land and sky by default. Use DXC on PATH or cache Microsoft's verified
Linux x64 release locally. A clean checkout lacks Library/PackageCache, so
cache missing URP headers from Unity Graphics 6000.7/staging (17.7.0).
https://github.com/microsoft/DirectXShaderCompiler/releases/tag/v1.10.2611
https://github.com/Unity-Technologies/Graphics
"""
import hashlib
import json
import os
import platform
import re
import shutil
import subprocess
import sys
import tempfile
from collections import defaultdict
from concurrent.futures import ThreadPoolExecutor
from functools import cache
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
GAME = Path("Assets/Heliopause")
CACHE = Path(".utmp/shaders")
REV = "6de268e9fa9bf600de3ffa992d780c231f32915e"
DEFAULT = ["Regional.hlsl", "CloudField.hlsl", "Soil.hlsl", "Horizon.shader"]


def fetch(url):
    return subprocess.check_output(["curl", "-q", "-gfsS", "--proto", "=https",
                                    "--retry", "2", "-L", url])


def compiler():
    if path := shutil.which("dxc"):
        return path
    if (sys.platform, platform.machine()) != ("linux", "x86_64"):
        sys.exit("Put Microsoft dxc on PATH.")
    folder = CACHE / "1.10.2611"
    binary = folder / "bin/dxc"
    if not binary.exists():
        data = fetch("https://github.com/microsoft/DirectXShaderCompiler/releases/"
                     "download/v1.10.2611/linux_dxc_2026_11_25.x86_x64.tar.gz")
        if hashlib.sha256(data).hexdigest() != "71ee050836a94a9086dd8dfae37c7aa82e7bec55743f4601c3c38d6fb648f005":
            sys.exit("DXC archive failed SHA256 check")
        folder.mkdir(parents=True, exist_ok=True)
        subprocess.run(["tar", "-xz", "-C", folder, "./bin/dxc", "./lib/libdxcompiler.so"],
                       input=data, check=True)
    return binary


def shader_source(path):
    # DXC needs ordinary includes for Unity's pragma headers.
    return path.read_text().replace("#include_with_pragmas", "#include")


def includes(source):
    return re.findall(r'^\s*#\s*include\s*"([^"]+)"', source, re.M)


@cache
def dependencies(path):
    files = {path.name}
    if path.is_file():
        for name in includes(shader_source(path)):
            if name.startswith("Packages/"):
                files.add(name)
            else:
                files.update(dependencies(Path(os.path.normpath(path.parent / name))))
    return files


def headers(files, temp):
    lock = json.loads(Path("Packages/packages-lock.json").read_text())["dependencies"]
    packages = temp / "Packages"
    packages.mkdir()
    for name, entry in lock.items():
        if not name.startswith("com.unity.render-pipelines."):
            continue
        if Path("Packages", name).is_dir():
            continue
        for folder in Path("Library/PackageCache").glob(name + "@*"):
            if json.loads((folder / "package.json").read_text())["version"] == entry["version"]:
                (packages / name).symlink_to(folder.resolve())
                break
        else:
            if entry["version"] != "17.7.0":
                sys.exit(f"Need local Unity headers for {name} {entry['version']}")
            (packages / name).symlink_to((CACHE / REV / "Packages" / name).resolve())

    def read(name):
        if ".." in Path(name).parts:
            return []
        path = Path(name) if Path(name).is_file() else temp / name
        if not path.is_file():
            # Optional packages may be absent. DXC reports active missing
            # includes against the source line that asks for them.
            if not path.resolve().is_relative_to((CACHE / REV).resolve()):
                return []
            try:
                data = fetch(f"https://raw.githubusercontent.com/Unity-Technologies/Graphics/{REV}/{name}")
            except subprocess.CalledProcessError as error:
                if error.returncode == 22:
                    return []
                raise
            path = path.resolve()
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        return [i for i in includes(shader_source(path)) if i.startswith("Packages/")]

    todo = {i for p in files for i in dependencies(p) if i.startswith("Packages/")}
    seen = set()
    with ThreadPoolExecutor(6) as pool:
        while todo:
            seen.update(todo)
            todo = {i for group in pool.map(read, todo) for i in group} - seen


def recordings():
    result = defaultdict(set)
    for path in [*(GAME / "Shore/Resources").glob("Pipelines*.graphicsstate"),
                 Path("Tools/Windows/Pipelines.graphicsstate")]:
        for entry in json.loads(path.read_text())["m_VariantInfoMap"]:
            v = entry["second"]
            result[v["shaderName"], v["passIndex"]].add(frozenset(v["keywordNames"].split()))
    return result


def passes(path):
    source = shader_source(path)
    if path.suffix == ".compute":
        kernels = re.findall(r"#pragma\s+kernel\s+(\w+)", source)
        if not kernels:
            sys.exit(f"{path}: no kernels")
        for kernel in kernels:
            yield kernel, source
        return
    shared = ""
    number = 0
    for block in re.finditer(r'HLSL(INCLUDE|PROGRAM)(.*?)ENDHLSL', source, re.S):
        line = source.count("\n", 0, block.start()) + 1
        code = f'#line {line} "{path}"\n{block[2]}\n'
        if block[1] == "INCLUDE":
            shared += code
        else:
            yield number, shared + code
            number += 1
    if not number or number != source.count("HLSLPROGRAM"):
        sys.exit(f"{path}: missing HLSLPROGRAM or ENDHLSL")


def variants(code, stage, recorded):
    # Recordings include keywords from other passes. Respect stage suffixes.
    allowed = set()
    extras = [set()]
    for kind, args in re.findall(r'#pragma\s+(multi_compile\w*)([^\n]*)', code):
        if kind.endswith("_fragment" if stage == "vertex" else "_vertex"):
            continue
        keys = {"INSTANCING_ON"} if kind == "multi_compile_instancing" else set(args.split()) - {"_"}
        if "_CROWD" in keys:
            # Replace any recorded crowd mode with off and each alternative
            # on this pragma, preserving the recording's lighting keywords.
            extras += [e | {key} for e in extras for key in keys]
            continue
        allowed.update(keys)
        # Exercise game switches even when the capture predates them.
        if keys & {"_AIRLESS", "_CLOUD_MARCH", "GROUND_KEPT", "_DECK_WATER", "INSTANCING_ON"}:
            extras += [e | keys for e in extras]
    if not recorded:
        # New instanced draws can predate their first pipeline recording.
        recorded = {frozenset(["_MAIN_LIGHT_SHADOWS_CASCADE", "_CLUSTER_LIGHT_LOOP",
                               "_ADDITIONAL_LIGHT_SHADOWS", "_SHADOWS_SOFT",
                               "_CASTING_PUNCTUAL_LIGHT_SHADOW"])}
    return sorted({tuple(sorted((r & allowed) | e)) for r in recorded | {frozenset()} for e in extras})


def check(dxc, temp, path, index, code, recorded):
    compute = path.suffix == ".compute"
    src = path if compute else temp / f"{path.stem}{index}.hlsl"
    stages = [("compute", "cs_6_0")] if compute else [("vertex", "vs_6_0"), ("fragment", "ps_6_0")]
    if not compute:
        src.write_text(code)
    target = re.search(r"#pragma\s+target\s+(\d)\.(\d)", code)
    level = "".join(target.groups()) if target else ("50" if compute else "25")
    options = []
    if re.search(r"#pragma\s+instancing_options\s+assumeuniformscaling", code):
        options.append("-DUNITY_ASSUME_UNIFORM_SCALING")
    label = f"{path.name} pass {index}"
    count = 0
    for stage, profile in stages:
        entry = re.search(rf'#pragma\s+{stage}\s+(\w+)', code)
        if not compute and not entry:
            sys.exit(f"{label}: missing {stage} pragma")
        for keys in variants(code, stage, recorded):
            # Stop at high-level IR. No GPU code generation or validation.
            cmd = [dxc, "-fcgl", "-flegacy-macro-expansion", "-Od", "-HV", "2018", "-no-warnings", "-Fo", os.devnull,
                   "-T", profile, "-E", index if compute else entry[1], "-I", path.parent, "-I", ".", "-I", temp,
                   "-DSHADER_API_D3D11", "-DUNITY_VERSION=600070",
                   "-DSHADER_TARGET=" + level, "-DSHADER_STAGE_" + stage.upper(), src]
            run = subprocess.run(cmd + options + ["-D" + k for k in keys], capture_output=True, text=True)
            if run.returncode:
                print("FAIL", label, stage, *keys, flush=True)
                print(run.stderr or run.stdout)
                return False
            count += 1
    print(f"OK {label} ({count} stage variants)", flush=True)
    return True


def main():
    os.chdir(ROOT)
    wanted = {Path(arg).name for arg in sys.argv[1:] or DEFAULT}
    sources = [*GAME.rglob("*.shader"), *GAME.rglob("*.compute")]
    paths = [p for p in sorted(sources) if dependencies(p) & wanted]
    missing = wanted.difference(*(dependencies(p) for p in paths))
    if missing:
        sys.exit(f"No shader uses {sorted(missing)}")
    CACHE.mkdir(parents=True, exist_ok=True)
    dxc = compiler()
    recorded = recordings()
    with tempfile.TemporaryDirectory(dir=CACHE) as folder:
        temp = Path(folder)
        headers(paths, temp)
        results = []
        for path in paths:
            name = path.name if path.suffix == ".compute" else re.search(r'Shader\s+"([^"]+)"', path.read_text())[1]
            for index, code in passes(path):
                results.append(check(dxc, temp, path, index, code, recorded[name, index]))
        print(f"{sum(results)}/{len(results)} passes compiled")
        return int(not all(results))


if __name__ == "__main__":
    sys.exit(main())
