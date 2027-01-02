"""Protocol checks by default. --build rib|hub|pocket also starts a private CAD session and saves new files."""
from mcp_version import VERSION
import argparse
import json
import os
from pathlib import Path
import subprocess

ap=argparse.ArgumentParser(description=__doc__)
ap.add_argument('exe',type=Path)
ap.add_argument('--build',choices=('rib','hub','pocket'))
ap.add_argument('--root',type=Path,default=Path('outputs/FRC-Detail'))
args=ap.parse_args()
p=subprocess.Popen([str(args.exe.resolve())],stdin=subprocess.PIPE,stdout=subprocess.PIPE,encoding="utf8",
                   env=dict(os.environ,FRC_SW_OUTPUT_DIR=str(args.root.resolve())))
def request(method,params):
    p.stdin.write(json.dumps(dict(jsonrpc="2.0",method=method,params=params,id=1))+"\n")
    p.stdin.flush()
    r=json.loads(p.stdout.readline())
    assert r.get('id')==1 and 'result' in r,r
    return r["result"]
def call(name,error=False,**kw):
    r=request("tools/call",dict(name="sw_frc_"+name,arguments=kw))
    value=json.loads(r["content"][0]["text"])
    assert r["isError"]==error,value
    return value
try:
    assert request("initialize",dict(protocolVersion="2025-06-18"))['serverInfo']['version']==VERSION
    p.stdin.write('{"jsonrpc":"2.0","method":"notifications/initialized"}\n')
    assert len(request("tools/list",{})['tools'])==33
    examples=dict(rib=dict(profile="rib_plate",pitch_mm=115),hub=dict(profile="hex_hub",hex_af_mm=12.7762,bolt_circle_mm=47.625),
        pocket=dict(profile="rib_plate",pitch_mm=120,pocket_depth_mm=3.175,window_radius_mm=4,web_mm=12))
    for k,v in examples.items():
        plan=call("detail_plan",**v)
        assert plan["model"]==v["profile"]
        print(k,plan["parameters"],flush=True)
    for bad in ({"web_mm":0},{"pitch_mm":99},{"pocket_depth_mm":6.35},{"pitch_mm":100,"window_radius_mm":6,"web_mm":14},{"bore_mm":True},{"bolt_circle_mm":40}):
        call("detail_plan",True,profile="rib_plate",**bad)
    for bad in ({"bolt_circle_mm":49,"flange_od_mm":62},{"pilot_mm":29.1},{"rise_mm":23},
                {"hex_af_mm":16.1},{"seat_depth_mm":4,"thickness_mm":5},{"web_mm":8}):
        call("detail_plan",True,profile="hex_hub",**bad)
    call("build",True,token=plan['token'])
    assert call("detail_plan",profile="hex_hub")["parameters"]["minimum_outer_ligament_mm"]==2.9375
    assert call("detail_plan",profile="rib_plate",pocket_depth_mm=3.175)["parameters"]["floor_mm"]==3.175
    print("Detail plan checks passed",flush=True)
    if args.build:
        spec=examples[args.build]
        plan=call("detail_plan",**spec)
        r=call("build",token=plan['token'])
        print(r["primary"],flush=True)
        call("build",True,token=plan['token'])
        root=Path(r['primary']).parent
        assert root.parent==args.root.resolve() and len(r['files'])==4
        for f in r["files"]:
            assert Path(f).parent==root and Path(f).stat().st_size>1000
        data=json.loads((root/"inspection.json").read_text(encoding="utf8"))
        a,b,c=data["tests"]
        assert data["states"]==["reopened","modified","restored"]
        assert data["spec"]==plan["parameters"]
        assert a['driver_mm']==spec.get("pitch_mm",spec.get("bolt_circle_mm"))
        assert a["driver_mm"]!=b["driver_mm"] and a["driver_mm"]==c["driver_mm"]
        for t in (a,b,c):
            assert len(t["fully_defined_sketches"])==5 and len(t["features"])>=7
            assert abs(t["volume_mm3"]-t["independent_volume_mm3"])<0.01
        assert abs(a['volume_mm3']-c['volume_mm3'])<1e-4
        assert len(json.loads((root/"mesh-mm.json").read_text()))%9==0
        step=Path(r["primary"]).with_suffix(".STEP").read_bytes()
        assert step.count(b"MANIFOLD_SOLID_BREP")==1 and step.rstrip().endswith(b"END-ISO-10303-21;")
        print("Reopen, geometry, step and restore checks passed",flush=True)
finally:
    p.stdin.close()
    assert p.wait(timeout=45)==0
