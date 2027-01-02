"""Offline selector regression and independent open-belt calculation."""
from mcp_version import VERSION
import json,sys,subprocess,runpy,math
from pathlib import Path
calc=runpy.run_path(str(Path(__file__).resolve().parents[1]/'frc-solidworks/scripts/belt.py'))['evaluate']
proc=subprocess.Popen([sys.argv[1]],stdin=-1,stdout=-1,encoding='utf8')
def req(method,**params):
    proc.stdin.write(json.dumps(dict(jsonrpc='2.0',id=1,method=method,params=params))+'\n')
    proc.stdin.flush()
    return json.loads(proc.stdout.readline())['result']
def run(bad=False,**kw):
    a=dict(shaft_profile='hex',shaft_nominal_mm=12.7,driver_teeth=24,driven_teeth=24,center_mm=115,
           belt_width_mm=9,driver_end_mm=16.2,driven_end_mm=16.2,spacer_mm=.5,retainer_mm=3,flange_space_mm=42)
    a.update(kw)
    r=req('tools/call',name='sw_frc_belt_select',arguments={k:v for k,v in a.items() if v!='skip'})
    d=json.loads(r['content'][0]['text'])
    assert r['isError']==bad,d
    if not bad:
        assert not d['order_ready']
        assert len({i['sku'] for i in d['belts']+d['rejected_belts']})==54
        for k in ['driver','driven']:
            assert len({i['part']['sku'] for status in d[k].values() for i in status})==13
    return d
try:
    assert req('initialize',protocolVersion='2025-06-18')['serverInfo']['version']==VERSION
    assert len(req('tools/list')['tools'])==33
    x=run()
    b,=x['belts']
    assert b['sku']=='350-5M-9' and abs(b['center_mm']-115)<1e-8 and b['small_contact_teeth']==12
    assert x['driver']['matches'][0]['part']['sku']=='am-4625' and len(x['driver']['review'])==1
    assert all(not run(**{k:v})['driver']['matches'] for k,v in
        [('flange_space_mm',41.4),('retainer_mm','skip'),('shaft_profile','rounded_hex'),('shaft_nominal_mm',13),('driver_end_mm',16.19)])
    assert not run(shaft_profile='round')['driver']['review']
    x=run(shaft_profile='rounded_hex',driver_end_mm=7.0625)
    assert not x['driver']['review'] and len(x['driven']['review'])==2
    a,=[q for q in x['driver']['rejected'] if q['part']['sku']=='am-4625']
    assert math.isclose(a['axial_margin_mm'],-9.1375) and 'shaft_end' in a['reasons']
    assert not run(center_mm=114.99)['belts']
    assert len(run(center_mm=114.99,center_travel_mm=.01)['belts'])==1
    assert run(belt_width_mm=15)['belts'][0]['sku']=='350-5M-15'
    assert not run(belt_width_mm=12)['belts']
    for d,f in [(14,36),(36,14),(16,20),(30,24),(24,24)]:
        y=run(driver_teeth=d,driven_teeth=f,center_travel_mm=40)
        assert y['belts']
        ref=calc(5,d,f,115,[i['teeth'] for i in y['belts']])['candidates']
        for row,test in zip(y['belts'],ref):
            assert abs(row['center_mm']-test['center_mm'])<1e-7
            assert abs(row['small_wrap_deg']-test['small_wrap_deg'])<1e-7
        assert math.isclose(y['ratio_output_per_input'],d/f)
    for k,v in [('driver_teeth',True),('driver_teeth',24.5),('driver_teeth',0),('center_mm',-2),
                ('center_travel_mm',116),('shaft_profile','spline'),('unknown',1),('driven_end_mm',False),('belt_width_mm','skip')]:
        run(True,**{k:v})
    print('PASS 54 HTD belts and 13 pulley variants, center limits, open ratio, missing data and mismatch')
finally:
    proc.stdin.close()
    assert proc.wait(timeout=15)==0
