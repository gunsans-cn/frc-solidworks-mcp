"""Exercise the public MCP transport without starting CAD."""
import json, subprocess, sys
from pathlib import Path

p = subprocess.Popen([str(Path(sys.argv[1]).resolve())], stdin=subprocess.PIPE,
                     stdout=subprocess.PIPE, encoding='utf8')

def request(method, **params):
    msg = dict(jsonrpc='2.0', id=1, method=method, params=params)
    p.stdin.write(json.dumps(msg)+'\n')
    p.stdin.flush()
    return json.loads(p.stdout.readline())['result']

def check(frames, diameters=(100,100), gap=0, bad=False):
    r = request('tools/call', name='sw_frc_ball_path_check',
                arguments=dict(diameters_mm=diameters, frames_mm=frames, clearance_mm=gap))
    assert r['isError'] == bad, r
    return json.loads(r['content'][0]['text'])

try:
    request('initialize', protocolVersion='2025-06-18')
    t = next(t for t in request('tools/list')['tools'] if t['name']=='sw_frc_ball_path_check')
    assert t['annotations']['readOnlyHint']
    a = [0,0,0,100,0,0]
    assert check([a])['below_target_pairs']==0
    assert check([a],gap=1)['below_target_pairs']==1
    b = check([a],(120,90))
    assert b['pairs'][0]['surface_gap_mm']==-5 and b['overlapping_pairs']==1
    c = check([[0,0,0,220,30,40],[0,0,0,200,30,40],[100,0,0,0,30,40]])
    hit = c['pairs'][0]
    assert hit['frame_from']==1 and abs(hit['fraction']-2/3)<1e-10
    assert abs(hit['surface_gap_mm']+50)<1e-8 and c['overlapping_pairs']==1
    assert check([a,a])['pairs'][0]['fraction']==0
    assert check([a+[0,0,99]],(100,100,100))['overlapping_pairs']==1
    assert check([[0]*72]*256,[1]*24)['overlapping_pairs']==276
    for frames,d,g in [([], [1,2],0),([a],[True,1],0),([a],[0,1],0),
                       ([a],[1,2],-1),([a],[1],0),([a,a[:-1]],[1,2],0),
                       ([a]*257,[1,2],0),([['0']+a[1:]],[1,2],0)]:
        check(frames,d,g,True)
    print('Ball path checks passed')
finally:
    p.stdin.close()
    p.wait(timeout=10)
