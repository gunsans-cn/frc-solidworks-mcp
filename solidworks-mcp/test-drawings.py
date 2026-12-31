import runpy,sys,json,tempfile,shutil
from pathlib import Path
from pypdf import PdfReader
root=Path(sys.argv[1])
verify=runpy.run_path(str(Path(__file__).with_name('check-drawings.py')))['check']
verify(root)
with tempfile.TemporaryDirectory() as t:
    r=Path(t)
    for f in root.iterdir():
        if f.is_file():shutil.copy(f,r/f.name)
    info=r/'drawings.json'
    original=json.loads(info.read_text())
    for test in ('dimension','stale','scale','missing','override','angle','source','drawing'):
        m=json.loads(json.dumps(original))
        if test=='dimension':m['sheets'][0]['stages'][1]['dimensions_mm']=m['sheets'][0]['stages'][0]['dimensions_mm']
        if test=='stale':m['inputs']['G_Hood.SLDPRT']='wrong'
        if test=='scale':m['sheets'][1]['stages'][2]['views'][0]['scale']=.5
        if test=='missing':m['sheets'].pop()
        if test=='override':m['fabrication_ready']=True
        if test=='angle':m['sheets'][2]['stages'][1]['angles_deg']=[87]
        if test=='source':m['step_sha256']='outdated'
        if test=='drawing':m['files'][next(k for k in m['files'] if k.endswith('.SLDDRW'))]='outdated'
        info.write_text(json.dumps(m))
        try:verify(r)
        except ValueError as e:print('Rejected',test,e)
        else:raise AssertionError('Accepted '+test)
for f in root.glob('*.pdf'):
    p,=PdfReader(f).pages
    w,h=[float(x)*25.4/72 for x in (p.mediabox.width,p.mediabox.height)]
    print(f.name,w,h,len(p.get_contents().get_data()))
    assert abs(w-420)<.5 and abs(h-297)<.5


