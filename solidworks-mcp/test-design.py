import subprocess,json,os,sys,pathlib
exe=sys.argv[1]
p=subprocess.Popen([exe],stdin=subprocess.PIPE,stdout=subprocess.PIPE,encoding='utf-8',env=dict(os.environ,FRC_SW_OUTPUT_DIR=str(pathlib.Path("outputs").resolve())))
def request(method,params):
    p.stdin.write(json.dumps(dict(jsonrpc="2.0",method=method,params=params,id=1))+"\n")
    p.stdin.flush()
    return json.loads(p.stdout.readline())['result']
def call(name,err=False,**kw):
    r=request('tools/call',dict(name='sw_frc_'+name,arguments=kw))
    content=json.loads(r['content'][0]['text'])
    assert bool(r.get('isError'))==err,content
    return content
print(request('initialize',dict(protocolVersion='2025-06-18')))
assert len(request('tools/list',{})['tools'])==20
for bad in [dict(profile='unknown'),dict(profile="hex_hub",pitch_mm=115),dict(profile="rib_plate",bore_mm=-1),dict(profile="rib_plate",thickness_mm=6,seat_depth_mm=5),dict(profile="rib_plate",pocket_depth_mm=5.5),dict(profile="hex_hub",hex_af_mm=True)]:
    call('detail_plan',True,**bad)
plate=call('detail_plan',profile="rib_plate")
assert plate['parameters']['width_mm']==165 and plate['parameters']['floor_mm']==0
hub=call('detail_plan',profile="hex_hub")
assert hub['parameters']['bolt_circle_mm']==47.625
call('build',True,token=plate['token'])
assert call('detail_plan',profile="rib_plate",pitch_mm=120,pocket_depth_mm=3)['parameters']['floor_mm']==6.35-3
inputs=dict(belt_pitch_mm=5,pulley_teeth=24,belt_teeth=[74,70,68,72,70],roller_od_mm=50,gap_min_mm=65,gap_max_mm=70)
comparison=call('compare',**inputs)
assert comparison['recommended']['pitch_mm']==115 and [x['eligible'] for x in comparison['rows']]==[False,True,True,False]
assert call('compare',**{**inputs,'belt_teeth':[20,68,74]})['recommended'] is None
for bad in [dict(belt_teeth=[]),dict(gap_min_mm=80),dict(belt_teeth=[True]),dict(pulley_teeth="24")]:
    call('compare',True,**{**inputs,**bad})
args=dict(model="twin_roller",pitch_mm=120,span_mm=300,roller_od_mm=50)
if 'robot' in sys.argv:args.update(model="robot",span_mm=400)
for bad in [dict(model='x'),dict(pitch_mm=50),dict(roller_od_mm=120),dict(pitch_mm=0),dict(span_mm=True),dict(span_mm='3'),dict(roller_od_mm=-5),dict(path='/'),dict(span_mm=1e10)]:
    call('plan',True,**{**args,**bad})
old=call("plan",**{**args,'model':'plate'})
assert old["module_mm"] is None
plan=call('plan',**args)
assert plan['module_mm']['gap']==70 and plan['plate_mm']['width']==170
call('build',True,token=old['token'])
print('Plan and negative tests PASS',flush=True)
if '--generate' in sys.argv:
    if '--optimized' in sys.argv:
        args.update(pitch_mm=comparison['recommended']['pitch_mm'])
        plan=call('plan',**args)
    out=call('build',token=plan['token'])
    print(out,flush=True)
    assert len(out['files'])==(13 if 'robot' in sys.argv else 5) and all(pathlib.Path(k).exists() for k in out['files'])
    call('build',True,token=plan['token'])
p.stdin.close()
assert p.wait()==0
