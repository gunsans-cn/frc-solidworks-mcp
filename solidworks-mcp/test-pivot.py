"""Plan-only unless --build. Optional --root sets a parent directory for fresh samples."""
from mcp_version import VERSION
from pathlib import Path
import os,sys,json,subprocess,argparse
ap=argparse.ArgumentParser()
ap.add_argument('exe',type=Path)
ap.add_argument('--root',type=Path,default=Path('outputs/FRC-Pivot'))
ap.add_argument('--build',action='store_true')
ap.add_argument('--length',type=float,default=148)
args=ap.parse_args()
proc=subprocess.Popen([str(args.exe.resolve())],stdin=-1,stdout=-1,encoding='utf8',env=dict(os.environ,FRC_SW_OUTPUT_DIR=str(args.root.resolve())))
def req(method,**params):
    proc.stdin.write(json.dumps(dict(jsonrpc='2.0',id=1,method=method,params=params))+'\n')
    proc.stdin.flush()
    return json.loads(proc.stdout.readline())['result']
def call(bad=False,name='pivot_plan',**kw):
    r=req('tools/call',name='sw_frc_'+name,arguments=kw)
    d=json.loads(r['content'][0]['text'])
    assert r['isError']==bad,d
    return d
try:
    assert req('initialize',protocolVersion='2025-06-18')['serverInfo']['version']==VERSION
    assert len(req('tools/list')['tools'])==33
    for n in [132,148,165]:
        p=call(arm_length_mm=n)
        assert p['parameters']['arm_length_mm']==n
    for n in [True,0,131.9,166,'bad']:call(True,arm_length_mm=n)
    call(True,'build',token=p['token'])
    print('Pivot plan PASS',flush=True)
    if args.build:
        plan=call(arm_length_mm=args.length)
        result=call(name='build',token=plan['token'])
        root=Path(result['primary']).parent
        assert root.parent==args.root.resolve()
        data=json.loads((root/'inspection.json').read_text())
        assert data['spec']==plan['parameters'] and data['mates']==4
        assert len(list(root.glob('*.SLDPRT')))==11 and len(list(root.glob('*.SLDASM')))==3
        s=data['samples']
        assert len(s)==25 and all(t['outside']==bool(t['interferences']) for t in s)
        assert sum(len(t['interferences']) for t in s)==6
        assert len({(t['yaw_deg'],t['pitch_deg']) for t in s if not t['outside']})==20
        assert s[-1]['yaw_deg']==s[-1]['pitch_deg']==0
        call(True,'build',token=plan['token'])
        print('Verified',root)
finally:
    proc.stdin.close()
    assert proc.wait(timeout=45)==0
