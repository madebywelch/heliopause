"""Looks at Vesper's ground without Unity: builds the text of Relief.hlsl for this
Mac's processor and draws it from a bake. For shape only, the game has the last word.
  python3 Tools/Relief/look.py MAP.bytes OUT [--formula Relief.hlsl] [--views a,b] [--check]
Use --views coast,bay with Vesper2.bytes for the old coast and revision 3 inlet.
--views river --beds draws the water of terrain 4 at a bend, a join and a mouth,
--views water --beds tests the contact triangles of 3000 reaches by dice. Pictures are PPM. 
--views forms measures what stands out of the ground within 40 m, FORMS="east north bearing ..." adds eye views
of those places, --views cost times one sample. --check walks every river of the 100 km square down to the sea."""
import argparse, gzip, pathlib, re, subprocess, sys

here = pathlib.Path(__file__).resolve().parent
ask = argparse.ArgumentParser()
ask.add_argument('map'); ask.add_argument('out')
ask.add_argument('--formula', default=here / '../../Assets/Heliopause/Shaders/Relief.hlsl')
ask.add_argument('--views', default='valley,spur,crest,saddle,square,globe')
ask.add_argument('--beds', action='store_true', help='revision 4 on Vesper2.bytes')
ask.add_argument('--check', action='store_true')
a = ask.parse_args()
out = pathlib.Path(a.out).resolve(); out.mkdir(parents=True, exist_ok=True)
text = pathlib.Path(a.formula).read_text()
# Use the same biome and thermal curves as the ground compute shader.
if '#include "Country.hlsl"' in text:
    country = pathlib.Path(a.formula).with_name('Country.hlsl').read_text()
    text = text.replace('#include "Country.hlsl"', country.replace('[branch] ', ''))
    text = text.replace('#include "TerrainNoise.hlsl"', '#define BED_CLIMATE')
revision = 2 if pathlib.Path(a.map).name == 'Vesper2.bytes' else 1
if a.beds:
    if revision != 2:
        ask.error('--beds needs Vesper2.bytes')
    # Distinguish a sea-level clamp inside the channel from a missing bank.
    text = text.replace('float height, floor, flow, cut, standing;', 'float height, floor, flow, cut, standing, inChannel;')
    text = re.sub(r'(if \(river\.edge\s*<\s*\d+\))\s*s\.standing = ([^;]+);',
                  r'\1 { s.inChannel = 1; s.standing = \2; }', text)
    text = '#define RELIEF_BEDS\n' + text
elif revision == 2:
    text = '#define RELIEF_SPURS\n' + text
if 'float Terraces(' in text:
    text = '#define RELIEF_BAY\n' + text
# Older formulas took the revision as a uniform.
text = text.replace('int ReliefRevision;', f'int ReliefRevision = {revision};')
text = re.sub(r'\b(?:inout|out) (\w+) (\w+)', r'\1& \2', text)
text = re.sub(r'StructuredBuffer<(\w+)> (\w+);', r'static \1* \2;', text)
text = text.replace('precise ', '').replace('(Chart)0', '{}').replace('(Terrain)0', '{}').replace('(River)0', '{}')
text = re.sub(r'(?<![\w.])(\d+\.\d*|\.\d+)(?![\w.])', r'\1f', text)
(out / 'formula.inc').write_text(text)
data = pathlib.Path(a.map).read_bytes()
(out / 'planes').write_bytes(gzip.decompress(data) if data[:2] == b'\x1f\x8b' else data)
subprocess.run(['clang++', '-O3', '-std=c++20', '-Wno-everything', '-I', out, '-o', out / 'look', here / 'look.cpp'], check=True)
sys.exit(subprocess.run([out / 'look', out, a.views, str(int(a.check))]).returncode)
