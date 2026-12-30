"""Vehicle planning tests. --build constructs a new CAD sample."""
from pathlib import Path
import os,sys,json,subprocess,argparse
ap=argparse.ArgumentParser()
ap.add_argument('exe',type=Path)
ap.add_argument('--root',type=Path,default=Path('outputs/FRC-Vehicle'))
ap.add_argument('--build',action='store_true')
args=ap.parse_args()
proc=subprocess.Popen([str(args.exe.resolve())],stdin=-1,stdout=-1,encoding='utf8',env=dict(os.environ,FRC_SW_OUTPUT_DIR=str(args.root.resolve())))
def req(method,**params):
    proc.stdin.write(json.dumps(dict(jsonrpc='2.0',id=1,method=method,params=params))+'\n')
    proc.stdin.flush()
    return json.loads(proc.stdout.readline())['result']
def call(bad=False,name='vehicle_plan',**kw):
    r=req('tools/call',name='sw_frc_'+name,arguments=kw)
    d=json.loads(r['content'][0]['text'])
    assert r['isError']==bad,d
    return d
try:
    assert req('initialize',protocolVersion='2025-06-18')['serverInfo']['version']=='1.10.0'
    assert len(req('tools/list')['tools'])==20
    for h in [102,105,155]:
        for y in [105,110,155]:
            p=call(standoff_mm=h,mast_y_mm=y)
            q=p['parameters']
            assert q['mast_radial_bound_mm']>0 and q['arm_to_battery_vertical_bound_mm']>0
            assert q['proposed']['unresolved']==0 and q['proposed']['lower_bound_mm']>0
            c=q['control']
            assert min(c['coarse_end_bounds_mm'])>0 and c['mid_bound_mm']<0
            assert any(lo<=.5<=hi for lo,hi in c['review_windows'])
    for v in [dict(standoff_mm=101),dict(mast_y_mm=156),dict(mast_y_mm=True),dict(tilt_mm=3)]:
        call(True,**v)
    call(True,'build',token=p['token'])
    print('Vehicle plan PASS',flush=True)
    if args.build:
        plan=call()
        result=call(name='build',token=plan['token'])
        root=Path(result['primary']).parent
        assert root.parent==args.root.resolve()
        data=json.loads((root/'inspection.json').read_text())
        assert data['spec']==plan['parameters'] and data['mates']==4
        assert len(list(root.glob('*.SLDPRT')))==26 and len(list(root.glob('*.SLDASM')))==4
        s=data['samples']
        assert len(s)==25 and [len(r['interferences']) for r in s]==[0,1,0]+[0]*22
        assert sum(i['control'] for i in s)==3 and s[1]['interferences'][0]['volume_mm3']>0
        assert len({(t['yaw_deg'],t['pitch_deg']) for t in s if not t['control']})==21
        assert s[-1]['yaw_deg']==s[-1]['pitch_deg']==0
        call(True,'build',token=plan['token'])
        print('Verified',root)
finally:
    proc.stdin.close()
    assert proc.wait(timeout=45)==0
