"""Run offline against the executable. No SOLIDWORKS process is started."""
from mcp_version import VERSION
import json,sys,subprocess
from pathlib import Path
proc=subprocess.Popen([sys.argv[1]],stdin=-1,stdout=-1,encoding='utf8')
def req(method,**params):
    proc.stdin.write(json.dumps(dict(jsonrpc='2.0',id=1,method=method,params=params))+'\n')
    proc.stdin.flush()
    return json.loads(proc.stdout.readline())['result']
default=dict(shaft_profile='hex',shaft_nominal_mm=12.7,seat_od_mm=28.575,outer_space_mm=32,axial_space_mm=8,quantity=9)
def run(bad=False,**kw):
    a=dict(default,**kw)
    r=req('tools/call',name='sw_frc_bearing_select',arguments={k:v for k,v in a.items() if v!='skip'})
    d=json.loads(r['content'][0]['text'])
    assert r['isError']==bad,d
    if not bad:
        assert not d['order_ready']
        assert len(set([i['sku'] for i in d['rejected']]+[i['part']['sku'] for i in d['matches']+d['review']]))==8
    return d
def ids(d):
    return [m['part']['sku'] for m in d['matches']]
try:
    assert req('initialize',protocolVersion='2025-06-18')['serverInfo']['version']==VERSION
    assert len(req('tools/list')['tools'])==33
    t=run()
    assert ids(t)==['REV-21-1915-PK4'] and t['matches'][0]['packs']==3 and t['matches'][0]['surplus']==3
    assert ids(run(shaft_profile='rounded_hex',axial_space_mm=7.94))==['REV-21-1916-PK4']
    assert ids(run(shaft_profile='rounded_hex',seat_od_mm=25.4))==['REV-21-3197-PK4']
    assert ids(run(shaft_profile='dead_axle_needle',seat_od_mm=25.4,shaft_nominal_mm=19.05,axial_space_mm=13))==['REV-21-2386']
    assert ids(run(shaft_profile='number10_clearance',seat_od_mm=22.225,shaft_nominal_mm=4.826))==['REV-21-3199-PK4']
    assert not ids(run(outer_space_mm=31)) and not ids(run(axial_space_mm=7.94))
    assert not ids(run(shaft_nominal_mm=13.75))
    assert not ids(run(outer_space_mm='skip')) and run(axial_space_mm='skip')['review']
    assert run(shaft_profile='round')['review'][0]['part']['sku']=='WCP-0781'
    case=run(shaft_profile='round',quantity=8,axial_space_mm=6.35,outer_space_mm='skip')
    assert not case['matches'] and not case['review']
    w=next(r for r in case['rejected'] if r['sku']=='WCP-0781')
    assert w['reasons']==['axial_space'] and abs(w['width_mm']-6.35-1.6002)<1e-6
    for bad in [dict(quantity=True),dict(quantity=-1),dict(quantity=2.2),dict(shaft_nominal_mm='skip'),dict(axial_space_mm=True),dict(shaft_profile='wrong'),dict(width_mm=2)]:
        run(True,**bad)
    print('PASS 8 bearings, packing, axial and radial limits, missing data, invalid requests, FUEL placeholder envelope')
finally:
    proc.stdin.close()
    assert proc.wait(timeout=10)==0
