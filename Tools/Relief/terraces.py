"""Regenerate the revision 3 height functions in Relief.hlsl from Relief.cs."""
from pathlib import Path
import re
import textwrap

root = Path(__file__).resolve().parents[2] / 'Assets/Heliopause'
source = (root / 'Runtime/Relief.cs').read_text()
target = root / 'Shaders/Relief.hlsl'
start = '// Terraces (Tools/Relief/terraces.py)'
end = '// End terraces'
body = textwrap.dedent(source.split(start)[1].split(end)[0].rstrip())
body = re.sub(r'\bstatic (float2?) ', r'\1 ', body)
body = re.sub(r'(?<=\d)f\b', '', body)
old = target.read_text()
target.write_text(old[:old.index(start)] + start + body + '\n' + old[old.index(end):])
