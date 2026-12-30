"""Offline sensor bracket viewer. Give the build folder and a new .html path."""
from pathlib import Path
import json,sys
d=Path(sys.argv[1])
out=Path(sys.argv[2])
g,report=[json.loads((d/f).read_text(encoding='utf8')) for f in ('geometry.json','inspection.json')]
if (out.suffix.lower()!='.html' or report['spec']['profile']!='sensor_pivot' or len(g['poses'])!=17
    or len(report['samples'])!=25 or not (d/'build.log').read_text().strip().endswith('Verified')):
    raise ValueError('Expected an accepted pivot assembly and a new HTML path')
def dump(x):
    return json.dumps(x,separators=(',',':'),allow_nan=False).replace('<','\\u003c')
src=Path(__file__).with_name('pivot-template.html').read_text(encoding='utf8')
with out.open('x',encoding='utf8') as f:
    f.write(src.replace('/*MODEL*/','const g='+dump(g)+',report='+dump(report)+';'))
