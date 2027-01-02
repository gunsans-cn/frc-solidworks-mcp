"""Without --build only tests the MCP planner. --build makes one new CAD part."""
from mcp_version import VERSION
import argparse,json,os,subprocess,math,random
from pathlib import Path
def H(x,y,d,r):
    return dict(x_mm=x,y_mm=y,diameter_mm=d,rim_mm=r)
cases={
 'arm':dict(holes_mm=[H(0,0,28.575,8),H(125,0,12,8),H(85,93,28.575,10),H(14,60,6,7)]),
 'carrier':dict(holes_mm=[H(-95,-56,8,8),H(78,-53,6,9),H(102,15,10,8),H(40,77,8,10),H(-77,64,8,7),H(0,0,28.575,11)],web_mm=8,fillet_mm=4,pocket_depth_mm=3.175),
 'link':dict(holes_mm=[H(0,0,28.575,8),H(124,36,12.7,6.5)],thickness_mm=4.76),
}
ap=argparse.ArgumentParser(description=__doc__)
ap.add_argument('exe',type=Path)
ap.add_argument('--build',choices=list(cases))
ap.add_argument('--root',type=Path,default=Path('outputs/FRC-Envelope'))
ap.add_argument('--stress',action='store_true')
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
def point(z):return complex(z['x'],z['y'])
def check(s):
    holes=s['holes']
    arcs=s['arcs']
    assert abs(sum(a['sweep_rad'] for a in arcs)-math.tau)<1e-7
    for a,b in zip(arcs,arcs[1:]+arcs[:1]):
        start,end=point(a['end']),point(b['start'])
        v=(end-start)/abs(end-start)
        for j,h in enumerate(holes):
            gap=((point(h['center'])-start)/v).imag-h['radius_mm']
            assert gap>=-1e-6
            if j in (a['hole'],b['hole']):assert abs(gap)<1e-6
    for win in s['windows']:
        pts=list(map(point,win['corners']))
        for h in holes:
            for a,b in zip(pts,pts[1:]+pts[:1]):
                u=(point(h['center'])-a)/(b-a)
                dist=abs(u-min(1,max(0,u.real)))*abs(b-a)
                assert dist+1e-6>=h['radius_mm']
    assert 0<=s['saved_percent']<100
try:
    assert request('initialize',dict(protocolVersion='2025-06-18'))['serverInfo']['version']==VERSION
    p.stdin.write('{"jsonrpc":"2.0","method":"notifications/initialized"}\n')
    assert len(request('tools/list',{})['tools'])==33
    for name,kw in cases.items():
        plan=call('envelope_plan',**kw)
        s=plan['parameters'];check(s)
        print(name,len(s['arcs']),len(s['windows']),round(s['saved_percent'],2),flush=True)
    for bad in [[],[H(0,0,5,7)],[H(0,0,8,5),H(10,0,8,5)],[H(0,0,8,5),H(25,0,8,False)],[{}]*2,[H(0,0,5,5)]*13]:
        call('envelope_plan',True,holes_mm=bad)
    call('build',True,token=plan['token'])
    for bad in (dict(pocket_depth_mm=6),dict(windows='none',pocket_depth_mm=2),dict(web_mm=1),dict(windows='bad')):
        call('envelope_plan',True,**cases['arm'],**bad)
    if args.stress:
        rng=random.Random(22)
        for n in range(2,13):
            for rep in range(12):
                phase=rng.random()
                holes=[H(116*math.cos(i*math.tau/n+phase),116*math.sin(i*math.tau/n+phase),rng.uniform(5,12),rng.uniform(6,9)) for i in range(n)]
                rng.shuffle(holes)
                check(call('envelope_plan',holes_mm=holes)['parameters'])
        print('132 randomized layout checks PASS')
    if args.build:
        plan=call('envelope_plan',**cases[args.build])
        r=call('build',token=plan['token'])
        call('build',True,token=plan['token'])
        root=Path(r['primary']).parent
        assert root.parent==args.root.resolve() and all(Path(f).stat().st_size>1000 for f in r['files'])
        info=json.loads((root/'inspection.json').read_text())
        assert info['spec']==plan['parameters']
        assert info['states']==['reopened','thickness','pad_and_bore','restored']
        rows=info['tests']
        assert abs(rows[0]['volume_mm3']-rows[-1]['volume_mm3'])<1e-4
        assert rows[0]['volume_mm3']!=rows[2]['volume_mm3']
        for t in rows:assert abs(t['volume_mm3']-t['independent_volume_mm3'])<.001
        print(root,'native checks PASS')
finally:
    p.stdin.close()
    assert p.wait(timeout=45)==0
