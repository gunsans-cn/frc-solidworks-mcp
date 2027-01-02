"""Exercise the swerve frame plan, optionally build a new assembly or verify an existing report."""
from mcp_version import VERSION
from pathlib import Path
import csv,hashlib,os,sys,json,subprocess,argparse,math

def audit(root):
    report=json.loads((root/'frame.json').read_text(encoding='utf-8-sig'))
    digest=lambda file:hashlib.sha256((root/file).read_bytes()).hexdigest().upper()
    assert digest('FRC_SwerveFrame.SLDASM')==report['assembly_sha256']
    assert digest('FRC_SwerveFrame.STEP')==report['step_sha256']
    assert report['fixed_instances']==43 and report['clashes']==0 and len(report['bom'])==6
    assert sum(b['quantity'] for b in report['bom'])==43
    for b in report['bom']:assert digest(b['part']+'.SLDPRT')==b['sha256']
    print('Perimeter native record PASS',root)
    return report['spec']

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('exe',type=Path)
parser.add_argument('--build',action='store_true')
parser.add_argument('--root',type=Path,default=Path('outputs/FRC-Frame'))
parser.add_argument('--audit',type=Path)
parser.add_argument('--length',type=float,default=736.6)
parser.add_argument('--width',type=float,default=685.8)
args=parser.parse_args()
if args.audit:audit(args.audit)
proc=subprocess.Popen([str(args.exe.resolve())],stdin=-1,stdout=-1,encoding='utf8',env=dict(os.environ,FRC_SW_OUTPUT_DIR=str(args.root.resolve())))
def req(method,**params):
    proc.stdin.write(json.dumps(dict(jsonrpc='2.0',id=1,method=method,params=params))+'\n')
    proc.stdin.flush()
    return json.loads(proc.stdout.readline())['result']
def call(bad=False,name='perimeter_plan',**kw):
    r=req('tools/call',name='sw_frc_'+name,arguments=kw)
    d=json.loads(r['content'][0]['text'])
    assert r['isError']==bad,d
    return d
try:
    assert req('initialize',protocolVersion='2025-06-18')['serverInfo']['version']==VERSION
    assert len(req('tools/list')['tools'])==33
    for l in (560,736.6,840):
        for w in (560,685.8,840):
            plan=call(length_mm=l,width_mm=w)
            s=plan['parameters']
            assert len(s['axes_mm'])==4 and [round(x,5) for x in s['mounting_stations_mm']]==[66.675,92.075,117.475,142.875]
            assert abs(s['axis_span_mm'][0]-l+171.45)<1e-6
    for n in [True,559,841,'bad']:
        call(True,length_mm=n)
        call(True,width_mm=n)
    call(True,'build',token=plan['token'])
    print('Perimeter plan PASS',flush=True)
    if args.build:
        plan=call(length_mm=args.length,width_mm=args.width)
        result=call(name='build',token=plan['token'])
        root=Path(result['primary']).parent
        assert root.parent==args.root.resolve() and Path(result['primary']).is_file()
        assert audit(root)==plan['parameters']
        call(True,'build',token=plan['token'])
finally:
    proc.stdin.close()
    assert proc.wait(timeout=45)==0
