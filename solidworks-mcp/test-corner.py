"""Plan tests. Pass --build to make one NEW sample using hidden SOLIDWORKS."""
from mcp_version import VERSION
import argparse,json,os,subprocess
from pathlib import Path
ap=argparse.ArgumentParser(description=__doc__)
ap.add_argument('exe',type=Path)
ap.add_argument('--build',action='store_true')
ap.add_argument('--root',type=Path,default=Path('outputs/FRC-Corner'))
ap.add_argument('--options',type=json.loads,default={})
args=ap.parse_args()
p=subprocess.Popen([str(args.exe.resolve())],stdin=subprocess.PIPE,stdout=subprocess.PIPE,encoding='utf8',
                   env=dict(os.environ,FRC_SW_OUTPUT_DIR=str(args.root.resolve())))
def request(method,params):
    p.stdin.write(json.dumps(dict(jsonrpc='2.0',method=method,params=params,id=1))+'\n')
    p.stdin.flush()
    return json.loads(p.stdout.readline())['result']
def call(name,err=False,**kw):
    r=request('tools/call',dict(name='sw_frc_'+name,arguments=kw))
    val=json.loads(r['content'][0]['text'])
    assert r['isError']==err,val
    return val
try:
    assert request('initialize',dict(protocolVersion='2025-06-18'))['serverInfo']['version']==VERSION
    p.stdin.write('{"jsonrpc":"2.0","method":"notifications/initialized"}\n')
    assert len(request('tools/list',{})['tools'])==33
    plan=call('corner_plan')
    for bad in (dict(leg_mm=158),dict(thickness_mm=7,pocket_depth_mm=6),dict(clearance_radius_mm=60.1),
                dict(radial_wall_mm=True),dict(pocket_depth_mm=1),dict(pitch_mm=100)):
        call('corner_plan',True,**bad)
    call('build',True,token=plan['token'])
    plan=call('corner_plan',**args.options)
    print('PASS plan',plan['parameters'],flush=True)
    if args.build:
        r=call('build',token=plan['token'])
        call('build',True,token=plan['token'])
        root=Path(r['primary']).parent
        print(root)
        assert root.parent==args.root.resolve() and all(Path(f).stat().st_size>1000 for f in r['files'])
        report=json.loads((root/'inspection.json').read_text())
        assert report['spec']==plan['parameters']
        a,b,c,d=report['tests']
        assert a['driver_mm']!=b['driver_mm']==c['driver_mm'] and c['width_mm']!=b['width_mm']
        assert abs(a['volume_mm3']-d['volume_mm3'])<.0001
        for t in [a,b,c,d]:
            assert len(t['features'])==10 and len(t['fully_defined_sketches'])==5
            print(t['driver_mm'],t['width_mm'],t['volume_mm3'],t['equations'])
        print('Corner rebuild tests PASS')
finally:
    p.stdin.close()
    assert p.wait(timeout=45)==0
