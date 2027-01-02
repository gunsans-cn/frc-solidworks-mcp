"""Exercise the MK5n plan, optionally build a new assembly or verify an existing report."""
from mcp_version import VERSION
from pathlib import Path
import csv,hashlib,os,sys,json,subprocess,argparse,math

def audit(root):
    report=json.loads((root/'mk5n.json').read_text(encoding='utf-8-sig'))
    assert len(report['sha256'])==11
    for file,digest in report['sha256'].items():
        assert Path(file).name==file
        assert hashlib.sha256((root/file).read_bytes()).hexdigest().upper()==digest
    data=json.loads((root/'mk5n-poses.json').read_text(encoding='utf-8-sig'))
    assert len(data['rows'])==11 and data['clashes']==0 and data['mates']==8
    assert sum(row['solids'] for row in data['rows'])==47
    assert sorted(row['key'] for row in data['rows'] if row['state']==3 and row['key'].startswith('MK5n'))==['MK5n_A']*2+['MK5n_B']*2
    print('MK5n native record PASS',root)
    return report['spec']

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('exe',type=Path)
parser.add_argument('--build',action='store_true')
parser.add_argument('--root',type=Path,default=Path('outputs/FRC-MK5n'))
parser.add_argument('--audit',type=Path)
parser.add_argument('--length',type=float,default=736.6)
parser.add_argument('--width',type=float,default=685.8)
args=parser.parse_args()
if args.audit:audit(args.audit)
import tempfile
tmp=tempfile.TemporaryDirectory()
if not args.build:os.environ['FRC_CAD_LIBRARY']=tmp.name
proc=subprocess.Popen([str(args.exe.resolve())],stdin=-1,stdout=-1,encoding='utf8',env=dict(os.environ,FRC_SW_OUTPUT_DIR=str(args.root.resolve())))
def req(method,**params):
    proc.stdin.write(json.dumps(dict(jsonrpc='2.0',id=1,method=method,params=params))+'\n')
    proc.stdin.flush()
    return json.loads(proc.stdout.readline())['result']
def call(bad=False,name='mk5n_plan',**kw):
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
            assert s['module_layout']==list('ABAB')
            assert math.dist(s['rail_lengths_mm'],[l-215.9,w-215.9])<1e-6
            assert math.dist(s['shaft_spans_mm'],[l-133.35,w-133.35])<1e-6
    if not args.build:
        assert [x['status'] for x in s['required']]==['missing','missing']
        call(True,'build',token=plan['token'])
        folder=Path(tmp.name)/'SDS'
        folder.mkdir()
        (folder/'MK5n-A.x_t').write_text('wrong version')
        plan=call()
        assert plan['parameters']['required'][0]['status']=='revision_mismatch'
        call(True,'build',token=plan['token'])
    for n in [True,559,841,'bad']:
        call(True,length_mm=n)
        call(True,width_mm=n)
    call(True,'build',token=plan['token'])
    print('MK5n plan PASS',flush=True)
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
    tmp.cleanup()
