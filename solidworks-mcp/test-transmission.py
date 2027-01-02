"""Offline except --build, which uses a new native test assembly."""
from mcp_version import VERSION
import json,subprocess,sys,os,hashlib,math
from pathlib import Path
env=dict(os.environ)
if '--build' in sys.argv:
    env['FRC_SW_OUTPUT_DIR']=str(Path(sys.argv[-1]).resolve())
proc=subprocess.Popen([sys.argv[1]],stdin=-1,stdout=-1,encoding='utf8',env=env)
def req(method,**params):
    proc.stdin.write(json.dumps(dict(jsonrpc='2.0',id=1,method=method,params=params))+'\n')
    proc.stdin.flush()
    return json.loads(proc.stdout.readline())['result']
def call(bad=False,name='sw_frc_transmission_plan',**values):
    r=req('tools/call',name=name,arguments=values)
    d=json.loads(r['content'][0]['text'])
    assert r['isError']==bad,d
    return d
try:
    assert req('initialize',protocolVersion='2025-06-18')['serverInfo']['version']==VERSION
    assert len(req('tools/list')['tools'])==33
    for length in (10,12,20):
        p=call(extension_mm=length)
        assert p['parameters']['margin_mm']>0 and p['parameters']['shaft_length_mm']==480+length
    for bad in (0,9.99,21,'12',True):call(True,extension_mm=bad)
    call(True,'sw_frc_build',token=p['token'])
    print('Drive plan PASS',flush=True)
    if '--build' in sys.argv:
        p=call()
        result=call(name='sw_frc_build',token=p['token'])
        root=Path(result['primary']).parent
        assert root.parent==Path(sys.argv[-1]).resolve()
        assert result['parameters']==p['parameters'] and result['mates']==29 and result['parts']==20
        assert len(list(root.glob('*.SLDPRT')))==9 and len(result['samples'])==5
        assert hashlib.sha256((root/'FRC_RollerDrive.STEP').read_bytes()).hexdigest()==result['step_sha256']
        for pose in result['samples']:
            assert len(pose['members'])==10 and not pose['clashes']
            assert all(abs(i['angle_rad']-pose['angle_rad'])<1e-5 for i in pose['members'])
        call(True,'sw_frc_build',token=p['token'])
        print(root)
finally:
    proc.stdin.close()
    assert proc.wait(timeout=45)==0
