"""Generate an offline vehicle viewer from a verified build and its independent sweep check."""
from pathlib import Path
import sys,json,hashlib
def generate(folder):
    g,r,a=[json.loads((folder/f).read_text(encoding='utf8')) for f in ('geometry.json','inspection.json','sweep-check.json')]
    if (len(g['poses'])!=(60 if r['spec'].get('transmission') else 53 if r['spec'].get('guard') else 50) or a['geometry_sha256']!=hashlib.sha256((folder/'geometry.json').read_bytes()).hexdigest() or len(r['samples'])!=25 or r['spec']['profile']!='vehicle_sweep'
        or a['step_sha256']!=hashlib.sha256((folder/'FRC_VehicleSweep.STEP').read_bytes()).hexdigest()
        or not (folder/'build.log').read_text().strip().endswith('Verified')):
        raise ValueError('Need a verified assembly with its matching independent check')
    src=Path(__file__).with_name('vehicle-template.html').read_text(encoding='utf8')
    if r['spec'].get('transmission'):
        src=src.replace('·　 1.12','·　 '+a['step_sha256'][:12].upper())
        src=src.replace("['G_Panel','G_Hood'", "['D_Belt','D_Shaft','D_Pulley','D_Flange','G_Panel','G_Hood'")
        src=src.replace('const col={','const col={D_Belt:[26,38,52],D_Pulley:[245,148,48],D_Flange:[223,108,14],D_Shaft:[180,196,208],')
        src=src.replace('az=.62;el=closeup?.36','az=closeup?2.22:.62;el=closeup?.36')
    def data(obj):
        return json.dumps(obj,separators=(',',':'),ensure_ascii=True,allow_nan=False).replace('<','\\u003c')
    return src.replace('/*MODEL*/','const g='+data(g)+',r='+data(r)+',audit='+data(a)+';')
if __name__=='__main__':
    html=generate(Path(sys.argv[1]))
    out=Path(sys.argv[2])
    if out.suffix.lower()!='.html':raise ValueError('Output must be HTML')
    with out.open('x',encoding='utf8') as f:f.write(html)
