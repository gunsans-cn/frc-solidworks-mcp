"""Protocol tests. Pass --build to start an isolated SOLIDWORKS instance for one new assembly."""
from mcp_version import VERSION
import argparse,json,os,subprocess
from pathlib import Path
ap=argparse.ArgumentParser(description=__doc__)
ap.add_argument('exe',type=Path)
ap.add_argument('--build',action='store_true')
ap.add_argument('--root',type=Path,default=Path('outputs/FRC-FUEL'))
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
    for w in [178,184,220]:
        for x in [4,6,10]:
            a=call('fuel_plan',inside_width_mm=w,compression_mm=x)
            s=a['parameters']
            assert abs(s['upper_gap_mm']-(150.114-x))<1e-6
            assert abs(s['feed_interference_mm']-(x-3.6))<1e-6
            assert s['guide_clearance_per_side_mm']>0
            assert s['handoff_review_required'] and 0<s['uncontacted_travel_mm']<150
            assert abs(s['upper_entry_y_mm']-s['lower_release_y_mm']-s['uncontacted_travel_mm'])<1e-8
            if x==6: assert abs(s['uncontacted_travel_mm']-105.4711261)<1e-5
            assert s['belt_pitch_length_mm']==2*s['stage_spacing_mm']+s['pulley_teeth']*5
    for kw in [dict(inside_width_mm=177),dict(compression_mm=11),dict(compression_mm=True)]:
        call('fuel_plan',True,**kw)
    call('build',True,token=a['token'])
    print('Plan checks PASS',flush=True)
    if args.build:
        plan=call('fuel_plan')
        r=call('build',token=plan['token'])
        root=Path(r['primary']).parent
        call('build',True,token=plan['token'])
        assert root.parent==args.root.resolve()
        i=json.loads((root/'inspection.json').read_text())
        assert i['spec']==plan['parameters'] and i['leaf_count']==106 and i['clashes']==0
        assert len(list(root.glob('*.SLDASM')))==5 and len(list(root.glob('*.SLDPRT')))==17
        assert i['counts']['F_Core']==12 and i['counts']['F_Bearing']==8
        print('PASS',root)
finally:
    p.stdin.close()
    assert p.wait(timeout=45)==0
