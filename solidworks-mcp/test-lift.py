"""Run plan tests without CAD. Use --build for a new native lift or --audit DIR to inspect a previous log."""
from mcp_version import VERSION
from pathlib import Path
import csv,hashlib,os,sys,json,subprocess,argparse,math

def audit(root):
    report=json.loads((root/'lift.json').read_text(encoding='utf-8-sig'))
    s=report['spec']
    travel=s['stage_travel_mm']
    assert report['part_instances']==42 and report['mates']==6
    assert 'CarLift' in report['equation'] and 'StageLift' in report['equation']
    assert len(list(root.glob('*.SLDPRT')))==8 and len(list(root.glob('*.SLDASM')))==4
    assert report['blocked_stage_interval_mm']==[(travel-25)/2,(travel+25)/2]
    assert report['cross_probe_clearance_mm']==10
    digest=lambda path:hashlib.sha256(path.read_bytes()).hexdigest().upper()
    stamp=digest(root/'FRC_CascadeLift.SLDASM')
    assert stamp==report['assembly_sha256']
    assert (root/'FRC_CascadeLift.STEP').stat().st_size>50000
    with (root/'lift-bom.csv').open(encoding='utf-8-sig') as f:rows=list(csv.DictReader(f))
    assert len(rows)==8 and sum(int(r['quantity']) for r in rows)==42
    for item in rows:
        k=item['part']
        assert item['assembly_sha256']==stamp and digest(root/(k+'.SLDPRT'))==item['part_sha256']
        assert int(item['quantity'])=={'L_Outer':2,'L_Inner':2,'L_Middle':2,'L_Guide':32}.get(k,1)
        assert item['kind']=={'L_Guide':'simplified_unverified','L_Probe':'test_only'}.get(k,'fabrication_candidate')
        assert float(item['unit_volume_mm3'])>0
    samples=report['samples']
    assert len(samples)==12
    for i,(row,u) in enumerate(zip(samples,[0,.25,.5,.75,1,0,0,.5,1,0,.5,0])):
        x=travel*u
        assert abs(row['stage_mm']-x)<.001 and abs(row['carriage_mm']-2*x)<.001
        assert row['probe_in_path']==(6<=i<=9)
        assert row['overlap_mm']==[480-x,540-x]
        z=abs(travel-2*x)-25
        d=z if 6<=i<=9 else math.hypot(max(0,z),10)
        assert abs(row['cross_probe_gap_mm']-d)<1e-6
        hits=row['interferences']
        assert len(hits)==int(i==7)
        if hits:
            names='/'.join(hits[0]['components'])
            assert 'L_Cross' in names and 'L_Probe' in names
            assert abs(hits[0]['volume_mm3']-32*24*20)<.01
    print('Lift native record PASS',root)
    return s

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('exe',type=Path)
parser.add_argument('--build',action='store_true')
parser.add_argument('--root',type=Path,default=Path('outputs/FRC-Lift'))
parser.add_argument('--audit',type=Path)
parser.add_argument('--spacing',type=float,default=360)
parser.add_argument('--travel',type=float,default=300)
args=parser.parse_args()
if args.audit:audit(args.audit)
proc=subprocess.Popen([str(args.exe.resolve())],stdin=-1,stdout=-1,encoding='utf8',env=dict(os.environ,FRC_SW_OUTPUT_DIR=str(args.root.resolve())))
def req(method,**params):
    proc.stdin.write(json.dumps(dict(jsonrpc='2.0',id=1,method=method,params=params))+'\n')
    proc.stdin.flush()
    return json.loads(proc.stdout.readline())['result']
def call(bad=False,name='lift_plan',**kw):
    r=req('tools/call',name='sw_frc_'+name,arguments=kw)
    d=json.loads(r['content'][0]['text'])
    assert r['isError']==bad,d
    return d
try:
    assert req('initialize',protocolVersion='2025-06-18')['serverInfo']['version']==VERSION
    assert len(req('tools/list')['tools'])==33
    for span in [260,360,520]:
        for travel in [160,300,360]:
            plan=call(rail_spacing_mm=span,stage_travel_mm=travel)
            s=plan['parameters']
            assert s['carriage_travel_mm']==2*travel and s['rail_spacing_mm']==span
            assert s['min_overlap_mm']==[480-travel,540-travel]
    for n in [True,0,259.9,521,'bad']:call(True,rail_spacing_mm=n)
    for n in [False,0,159.9,361,'bad']:call(True,stage_travel_mm=n)
    call(True,'build',token=plan['token'])
    print('Lift plan PASS',flush=True)
    if args.build:
        plan=call(rail_spacing_mm=args.spacing,stage_travel_mm=args.travel)
        result=call(name='build',token=plan['token'])
        root=Path(result['primary']).parent
        assert root.parent==args.root.resolve() and Path(result['primary']).is_file()
        assert audit(root)==plan['parameters']
        call(True,'build',token=plan['token'])
finally:
    proc.stdin.close()
    assert proc.wait(timeout=45)==0
