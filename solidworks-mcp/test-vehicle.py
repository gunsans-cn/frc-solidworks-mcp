"""Vehicle planning tests. --build constructs a new CAD sample."""
from mcp_version import VERSION
from pathlib import Path
import os,sys,json,subprocess,argparse
ap=argparse.ArgumentParser()
ap.add_argument('exe',type=Path)
ap.add_argument('--root',type=Path,default=Path('outputs/FRC-Vehicle'))
ap.add_argument('--build',action='store_true')
ap.add_argument('--guard',action='store_true')
ap.add_argument('--drawings',action='store_true')
ap.add_argument('--integrated',action='store_true')
args=ap.parse_args()
args.drawings=args.drawings or args.integrated
args.guard=args.guard or args.drawings
proc=subprocess.Popen([str(args.exe.resolve())],stdin=-1,stdout=-1,encoding='utf8',env=dict(os.environ,FRC_SW_OUTPUT_DIR=str(args.root.resolve())))
def req(method,**params):
    proc.stdin.write(json.dumps(dict(jsonrpc='2.0',id=1,method=method,params=params))+'\n')
    proc.stdin.flush()
    return json.loads(proc.stdout.readline())['result']
def call(bad=False,name='integrated_plan' if args.integrated else 'drawing_plan' if args.drawings else 'guard_plan' if args.guard else 'vehicle_plan',**kw):
    r=req('tools/call',name='sw_frc_'+name,arguments=kw)
    d=json.loads(r['content'][0]['text'])
    assert r['isError']==bad,d
    return d
try:
    assert req('initialize',protocolVersion='2025-06-18')['serverInfo']['version']==VERSION
    assert len(req('tools/list')['tools'])==33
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
    if args.guard:
        bearing=call(name='bearing_select',shaft_profile='rounded_hex',shaft_nominal_mm=12.7,
                     seat_od_mm=28.575,outer_space_mm=31.115,axial_space_mm=7.9375,quantity=4)
        choice,=bearing['matches']
        assert choice['part']['sku']=='REV-21-1916-PK4' and choice['packs']==1 and choice['surplus']==0
        for radius in (108,112,114):
            p=call(inner_radius_mm=radius)
            assert p['parameters']['native_sheets']==(['G_Panel','V_Pad','G_Hood','D_Shaft'] if args.integrated else ['G_Panel','V_Pad','G_Hood'] if args.drawings else [])
            g=p['parameters']['guard']
            assert p['model']==('integrated_vehicle' if args.integrated else 'vehicle_drawings' if args.drawings else 'guard_vehicle') and g['inner_radius_mm']==radius
            assert g['tie_clearance_lower_mm']>0 and g['roller_radial_clearance_lower_mm']>0
            assert abs(g['remaining_floor_mm']-4.35)<1e-8
        for bad in (107.99,114.01,True,'112'):
            call(True,inner_radius_mm=bad)
    else:
        call(True,inner_radius_mm=112)
    if args.integrated:
        for n in [10,15,20]:
            assert call(extension_mm=n)['parameters']['transmission']['shaft_length_mm']==480+n
        for bad in (9.9,21,True,'10'):call(True,extension_mm=bad)
    print('Vehicle plan PASS',flush=True)
    if args.build:
        plan=call()
        result=call(name='build',token=plan['token'])
        root=Path(result['primary']).parent
        assert root.parent==args.root.resolve()
        data=json.loads((root/'inspection.json').read_text())
        assert data['spec']==plan['parameters'] and data['mates']==4
        assert len(list(root.glob('*.SLDPRT')))==(31 if args.integrated else 28 if args.guard else 26) and len(list(root.glob('*.SLDASM')))==4
        if args.guard:
            gd=json.loads((root/'guard.json').read_text())
            assert gd['spec']==data['spec']['guard'] and 19<gd['reduction_percent']<21
            assert all(len(gd[k])==3 for k in ('hood','panel'))
        if args.drawings:
            assert Path(result['drawings'])==root/'drawings.json'
            subprocess.run([sys.executable,str(Path(__file__).with_name('check-drawings.py')),str(root)],check=True)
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
