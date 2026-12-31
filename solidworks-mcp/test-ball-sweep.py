"""Regression checks for continuous sphere/triangle clearance, using MCP stdio."""
import json, math, subprocess, sys
from pathlib import Path

p = subprocess.Popen([str(Path(sys.argv[1]).resolve())], stdin=subprocess.PIPE,
                     stdout=subprocess.PIPE, encoding="utf8")

def check(path, tris, radius=1, bad=False):
    args = dict(centers_mm=path, triangles_mm=tris, diameter_mm=radius*2)
    request = dict(jsonrpc="2.0", id=1, method="tools/call",
                   params=dict(name="sw_frc_ball_surface_check",arguments=args))
    p.stdin.write(json.dumps(request)+"\n")
    p.stdin.flush()
    response = json.loads(p.stdout.readline())["result"]
    assert response["isError"] == bad, response
    if bad:
        return
    hit = json.loads(response["content"][0]["text"])
    a,b,t = hit["frame_from"],hit["frame_to"],hit["fraction"]
    assert 0 <= t <= 1 and 0 <= hit["triangle_index"] < len(tris)
    point = [x+t*(y-x) for x,y in zip(path[a],path[b])]
    assert math.dist(point,hit["center_mm"]) < 1e-8
    assert abs(math.dist(point,hit["surface_point_mm"])-radius-hit["surface_gap_mm"])<1e-8
    return hit

try:
    tri = [0,0,0,10,0,0,0,10,0]
    for face in (tri,tri[3:]+tri[:3],tri[6:]+tri[3:6]+tri[:3]):
        for point,d in [([3,3,1],1),([6,-3,4],5),([-3,-4,0],5),([7,7,0],math.sqrt(8))]:
            h=check([point],[face])
            assert abs(h["surface_gap_mm"]+1-d)<1e-8 and not h["overlap"]
        h=check([[2,2,10],[2,2,-30]],[face])
        assert h["fraction"]==0.25 and h["overlap"] and h["surface_gap_mm"]==-1
        h=check([[5,-3,-5],[5,-3,15]],[face])
        assert h["surface_point_mm"]==[5,0,0] and h["surface_gap_mm"]==2
        h=check([[-20,2,3],[20,2,3]],[face])
        assert h["surface_gap_mm"]==2
    h=check([[20,20,20],[5,2,6],[5,2,-6]],[[0]*9,tri])
    assert h["triangle_index"]==1 and h["frame_from"]==1 and h["degenerate_triangles"]==1
    h=check([[4,1,2],[4,1,-2]],[[0,0,0,0,0,0,10,0,0]])
    assert h["surface_gap_mm"]==0
    for path,faces,r in [([], [tri],1),([[0]*3],[],1),([[0]*2],[tri],1),([[0]*3],[tri[:-1]],1),
                         ([[0]*3],[tri],0),([[0]*3],[tri+[1]],1),([[True]*3],[tri],1),
                         ([[0]*3]*256,[tri]*2000,1)]:
        check(path,faces,r,True)
    print("Continuous ball-to-surface checks passed")
finally:
    p.stdin.close()
    p.wait(timeout=10)
