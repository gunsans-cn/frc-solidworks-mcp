"""Exercise the two-stage plan, optionally build a new assembly or verify an existing report."""
from mcp_version import VERSION
from pathlib import Path
import csv,hashlib,os,sys,json,subprocess,argparse,math

def audit(root):
    r=json.loads((root/'compound.json').read_text(encoding='utf-8-sig'))
    s=r['spec']
    digest=lambda path:hashlib.sha256(path.read_bytes()).hexdigest().upper()
    stamp=digest(root/'FRC_CompoundDrive.SLDASM')
    assert stamp==r['assembly_sha256'] and r['step_sha256']==digest(root/'FRC_CompoundDrive.STEP')
    assert r['mates']==21 and r['part_instances']==19 and len(r['equations'])==2
    with (root/'compound-bom.csv').open(encoding='utf-8-sig') as f:rows=list(csv.DictReader(f))
    quantities=dict(G_Plate=2,G_Pin=2,G_Wheel=2,G_Tie=4,G_Shaft=3,G_Support=6)
    assert len(rows)==len(quantities) and {b['part']:int(b['quantity']) for b in rows}==quantities
    for row in rows:
        assert row['assembly_sha256']==stamp and row['part_sha256']==digest(root/(row['part']+'.SLDPRT'))
        assert float(row['unit_volume_mm3'])>0
    phases=[*range(13),6,0,-3,0]
    assert len(r['samples'])==len(phases)
    for i,row in zip(phases,r['samples']):
        angle=math.pi*i/(3*s['pinion_teeth'])
        assert abs(row['input_rad']-angle)<1e-7 and row['clashes']==0
        assert len(set(row['names']))==7
        for v,w in zip(row['measured_rad'],[1,-.5,.25,1,-.5,-.5,.25],strict=True):
            assert abs(v-w*angle)<.00001
    print('Compound native record PASS',root)
    return s

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('exe',type=Path)
parser.add_argument('--build',action='store_true')
parser.add_argument('--root',type=Path,default=Path('outputs/FRC-Compound'))
parser.add_argument('--audit',type=Path)
parser.add_argument('--pinion',type=int,default=24)
parser.add_argument('--backlash',type=float,default=.12)
args=parser.parse_args()
if args.audit:audit(args.audit)
proc=subprocess.Popen([str(args.exe.resolve())],stdin=-1,stdout=-1,encoding='utf8',env=dict(os.environ,FRC_SW_OUTPUT_DIR=str(args.root.resolve())))
def req(method,**params):
    proc.stdin.write(json.dumps(dict(jsonrpc='2.0',id=1,method=method,params=params))+'\n')
    proc.stdin.flush()
    return json.loads(proc.stdout.readline())['result']
def call(bad=False,name='compound_plan',**kw):
    r=req('tools/call',name='sw_frc_'+name,arguments=kw)
    d=json.loads(r['content'][0]['text'])
    assert r['isError']==bad,d
    return d
try:
    assert req('initialize',protocolVersion='2025-06-18')['serverInfo']['version']==VERSION
    assert len(req('tools/list')['tools'])==33
    for n in (20,24,26):
        for b in (.08,.12,.2):
            plan=call(pinion_teeth=n,backlash_mm=b)
            s=plan['parameters']
            assert s['gear_teeth']==2*n and s['total_reduction']==4
            assert abs(s['stage_center_mm']-1.905*n)<1e-6 and s['pitch_backlash_target_mm']==b
            assert [g['teeth'] for g in s['reference_only']]==[n,2*n]
            assert all(g['status']=='historical_candidate' and g['quantity']==2 for g in s['reference_only'])
    for n in [True,0,22,24.2,28,'24']:call(True,pinion_teeth=n)
    for n in [False,.079,.201,'bad']:call(True,backlash_mm=n)
    call(True,'build',token=plan['token'])
    print('Compound plan PASS',flush=True)
    if args.build:
        plan=call(pinion_teeth=args.pinion,backlash_mm=args.backlash)
        result=call(name='build',token=plan['token'])
        root=Path(result['primary']).parent
        assert root.parent==args.root.resolve() and Path(result['primary']).is_file()
        assert audit(root)==plan['parameters']
        call(True,'build',token=plan['token'])
finally:
    proc.stdin.close()
    assert proc.wait(timeout=45)==0
