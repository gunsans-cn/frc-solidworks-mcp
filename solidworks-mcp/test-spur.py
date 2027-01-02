"""Exercise spur catalog, nominal matching and mismatch checks through MCP."""
from mcp_version import VERSION
import json,math,subprocess,sys
from pathlib import Path
p = subprocess.Popen([str(Path(sys.argv[1]).resolve())],stdin=-1,stdout=-1,encoding='utf8')

def request(method,**params):
    p.stdin.write(json.dumps(dict(id=1,jsonrpc='2.0',method=method,params=params))+'\n')
    p.stdin.flush()
    return json.loads(p.stdout.readline())['result']

def run(args,bad=False,name='spur_select'):
    result=request('tools/call',name='sw_frc_'+name,arguments=args)
    assert result['isError']==bad,result
    return json.loads(result['content'][0]['text'])

def audit(places,bad=False,**change):
    a=dict(input_u_mm=0,input_v_mm=0,placements=places,
           center_tolerance_mm=.02,coax_tolerance_mm=.01,min_overlap_mm=7)
    return run({**a,**change},bad,'spur_audit')

def gear(s,u,v=0,x=0):
    return dict(sku=s,u_mm=u,v_mm=v,axial_mm=x)

try:
    assert request('initialize',protocolVersion='2025-06-18')['serverInfo']['version']==VERSION
    assert len(request('tools/list')['tools'])==33
    c=json.loads(Path(__file__).with_name('spur20.json').read_text())
    assert len(set(g['sku'] for g in c['items']))==len(c['items'])==40
    for g in c['items']:
        assert abs(g['teeth']/20-g['pitch_in'])<1e-9
        assert abs((g['teeth']+2)/20-g['od_in'])<1e-9
        # Check embedded resource matches catalog and all SKUs can be retrieved.
        assert audit([gear(g['sku'],0),gear(g['sku'],g['pitch_in']*25.4)])['inventory'][0]['teeth']==g['teeth']
    a=dict(stage_count=2,target_ratio=4,ratio_error_pct=0,driver_material='steel',center_mm=45.72,
           center_tolerance_mm=.01,max_od_mm=64,min_overlap_mm=9,face_offset_mm=0,
           shaft_profile='hex',shaft_nominal_mm=12.7)
    r=run(a)
    assert r['passing']==1 and r['direction']=='same'
    row=r['top'][0]
    assert row['driver']['sku']=='217-5464' and row['driven']['sku']=='217-3218'
    assert row['driver']['quantity']==2 and abs(row['face_overlap_mm']-9.525)<1e-8
    for change in [dict(shaft_profile='round'),dict(shaft_nominal_mm=10),dict(face_offset_mm=4),
                   dict(max_od_mm=63),dict(center_mm=45.75),dict(center_mm=49,center_tolerance_mm=5)]:
        assert run({**a,**change})['passing']==0
    assert run({**a,'shaft_profile':'rounded_hex'})['screen']=='missing_interface_evidence'
    for change in [dict(stage_count=True),dict(stage_count=1.5),dict(target_ratio=0),
                   dict(ratio_error_pct='10'),dict(adapter_stack_mm=20),dict(driver_material='plastic')]:
        run({**a,**change},True)
    a.pop('shaft_nominal_mm')
    assert run(a)['shaft_screen']=='missing_nominal'
    a['shaft_profile']='falcon_spline'
    assert run(a)['shaft_screen']=='adapter_required'
    for w,s,status in [(26,20,['nominal_length_only','too_short']),(23,20,['too_long','too_short']),
                       (14,12.7,['too_long','verify_short_variant'])]:
        answer=run({**a,'adapter_window_mm':w,'adapter_stack_mm':s})
        assert [v['status'] for v in answer['adapter_review']['options']]==status
    d='217-5464'
    g='217-3218'
    q=[gear(d,0),gear(g,45.72),gear(d,45.72,x=15),gear(g,91.44,x=15)]
    assert audit(q)['failed_stages']==[] and audit(q)['nominal_ratio']==4
    assert audit(q,input_u_mm=2)['pairs'][0]['issues']==['input_axis']
    assert 'compound_axis' in audit(q[:2]+[gear(d,46,x=15),q[3]])['pairs'][1]['issues']
    assert 'no_radial_engagement' in audit([gear(d,0),gear(g,50)])['pairs'][0]['issues']
    assert 'face_overlap' in audit([gear(d,0),gear(g,45.72,x=13)])['pairs'][0]['issues']
    assert 'verify_actual_hub_width' in audit(q[:2]+[gear(d,45.72,x=10),gear(g,91.44,x=10)])['pairs'][1]['issues']
    narrow=[q[0],dict(q[1],body_width_mm=12.5),dict(q[2],body_width_mm=12.5,axial_mm=12.5),dict(q[3],axial_mm=12.5)]
    r=audit(narrow)
    assert r["failed_stages"]==[] and r['pairs'][1]["compound_body_gap_mm"]==0
    assert r['pairs'][1]["compound_width_source"]=="both_measured"
    assert "axial_body_overlap" in audit(narrow[:2]+[dict(narrow[2],body_width_mm=13),narrow[3]])["pairs"][1]["issues"]
    audit([dict(q[0],body_width_mm=2),q[1]],True)
    for wrong in [q[:3],q*3,[gear('unknown',0),q[1]],[gear(g,True),q[0]],[{},q[1]]]:
        audit(wrong,True)
    print('Spur catalog, selection, shaft adapter and stage checks PASS')
finally:
    p.stdin.close()
    p.wait(timeout=10)
