"""Make an offline viewer from an MCP 1.7 FUEL output folder (standard library only)."""
import argparse
import json
from pathlib import Path

def encode(data):
    return json.dumps(data,allow_nan=False,ensure_ascii=True,separators=(',',':')).replace('<',r'\u003c')

def viewer(folder):
    inspection=json.loads((folder/'inspection.json').read_text(encoding='utf8'))
    g=json.loads((folder/'geometry.json').read_text(encoding='utf8'))
    s=inspection['spec']
    if (s['profile']!='fuel_module' or len(g['poses'])!=106 or len(g['parts'])!=17
            or not inspection['reopened'] or inspection['clashes']!=0
            or not (folder/'build.log').read_text().strip().endswith('Verified')):
        raise ValueError('Expected an accepted FUEL assembly')
    for k in ('upper_entry_y_mm','lower_release_y_mm','uncontacted_travel_mm'):
        if k not in s:raise ValueError('Missing contact analysis')
    template=Path(__file__).with_name('fuel-template.html').read_text(encoding='utf8')
    return template.replace('/*DATA*/','const g='+encode(g)+',s='+encode(s)+',mid=s.inside_width_mm/2+6.35;')

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder',type=Path)
    parser.add_argument('output',type=Path)
    args=parser.parse_args()
    if args.output.suffix.lower()!='.html':parser.error('Expected a new .html file')
    page=viewer(args.folder)
    with args.output.open('x',encoding='utf8',newline='\n') as f:f.write(page)
    print(args.output)
