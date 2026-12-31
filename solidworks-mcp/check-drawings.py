"""Verify native drawing output and BOM linkage against the supplied vehicle. No SOLIDWORKS session."""
from pathlib import Path
import csv,hashlib,json,sys
from collections import Counter

def need(condition,message):
    if not condition:raise ValueError(message)

def check(root):
    def read(name):return json.loads((root/name).read_text(encoding='utf8'))
    def digest(name):return hashlib.sha256((root/name).read_bytes()).hexdigest()
    manifest=read('drawings.json')
    model=read('inspection.json')
    step=digest('FRC_VehicleSweep.STEP')
    rev=step[:12].upper()
    names=['G_Panel','V_Pad','G_Hood']
    need(manifest['step_sha256']==step and manifest['revision']==rev and not manifest['fabrication_ready'],'Revision')
    need(model['spec']['native_sheets']==names and model['part_count']==53 and model['types']==28,'Wrong vehicle')
    need((root/'build.log').read_text().strip().endswith('Verified'),'Incomplete vehicle')
    inputs={p.name for p in root.iterdir() if p.suffix.upper() in ('.SLDPRT','.SLDASM','.STEP')}
    outputs={n+'-'+rev+ext for n in names for ext in ('.SLDDRW','.pdf')}
    need(len(inputs)==33 and set(manifest['inputs'])==inputs and set(manifest['files'])==outputs,'Inventory')
    for files in ('inputs','files'):
        for key,h in manifest[files].items():
            need(digest(key)==h,'Changed '+key)
    for n in names:
        native=(root/(n+'-'+rev+'.SLDDRW')).read_bytes()
        pdf=(root/(n+'-'+rev+'.pdf')).read_bytes()
        need(len(native)>8192 and not native.startswith(b'%PDF-') and pdf.startswith(b'%PDF-') and b'%%EOF' in pdf[-1024:],'File type '+n)
    r=model['spec']['guard']['inner_radius_mm']
    need([item['name'] for item in manifest['sheets']]==names,'Sheet inventory')
    for item in manifest['sheets']:
        name=item['name']
        need([stage['state'] for stage in item['stages']]==['reopened','changed','restored'],'Missing edit test')
        for stage in item['stages']:
            edit=stage['state']=='changed'
            dr=(-1 if r>=113 else 1) if edit else 0
            expected={'G_Panel':[183,132,6.35,115,100,30,117,28.575,5.5,r-.25+dr],
                      'V_Pad':[160,160,6.35+(.5 if edit else 0),120,120,20,20,6.6,10],
                      'G_Hood':[r+dr,r+dr+3.175,453.5]}[name]
            values=stage['dimensions_mm']
            need(len(values)==len(expected) and all(abs(a-b)<1e-5 for a,b in zip(sorted(values),sorted(expected))),'Dimension mismatch '+name)
            angles=stage['angles_deg']
            need((len(angles)==1 and abs(angles[0]-86)<1e-6) if name=='G_Hood' else not angles,'Opening angle')
            views=stage['views']
            scales=sorted([1,.5] if name=='G_Hood' else [1,1,.32])
            need(len(views)==len(scales) and all(abs(a-b)<1e-6 for a,b in zip(sorted(v['scale'] for v in views),scales)),'View scales '+name)
            for v in views:
                x,y,u,w=v['extent_m']
                need(0<x<u<.42 and 0<y<w<.297 and v['orientation'],'View bounds')
    for folder,f in [('Review','revision.json'),('GuideReview','guard-check.json')]:
        if not (root/folder).exists():continue
        audit=read(folder+'/'+f)
        need(audit['revision']==rev,'Stale output '+f)
        for k,h in audit['files'].items():
            need(Path(k).name==k and digest(folder+'/'+k)==h,'Stale '+k)
        if folder=='Review':
            need(audit['step_sha256']==step,'Review STEP changed')
            with (root/folder/'BOM.csv').open(encoding='utf-8-sig',newline='') as data:
                rows=list(csv.reader(data))[1:]
            count=Counter(i['key'] for i in read('geometry.json')['poses'])
            need(len(rows)==len(count)==28 and sum(count.values())==53,'BOM totals')
            need({n:count[n] for n in names}=={'G_Panel':2,'G_Hood':1,'V_Pad':1},'Sheet quantity')
            for row in rows:
                need(row[0]==rev and manifest['inputs'].get(row[1])==row[-1] and
                     count.pop(Path(row[1]).stem,0)==int(row[2])>0,'Incorrect BOM row '+row[1])
        else:
            need(all(audit['source_hashes'][k]==v for k,v in manifest['inputs'].items()),'Supplier check from a different build')
            with (root/folder/'Purchase-review.csv').open(encoding='utf-8-sig',newline='') as data:
                head,row=list(csv.reader(data))
            seats=sorted(i['instance'] for i in read('geometry.json')['poses'] if i['key']=='G_REV1916')
            need(row[:6]==[rev,'REV','REV-21-1916-PK4','4','4','1'] and row[6].split(' | ')==seats and
                 row[8]==audit['sku']['sha256'] and not audit['order_ready'],'Unexpected purchasing data')
    if (root/'PanelReview').exists():
        webs=read('PanelReview/webs.json')
        need(webs['revision']==rev and webs['step_sha256']==step and
             webs['dxf_sha256']==digest('GuideReview/G_Panel-'+rev+'.dxf') and
             webs['checked_panels']==2 and len(webs['pairs'])==36,'Stale panel review')
    print('Verified',rev,'three associated drawings, eight views, 22 lengths and one opening angle in each of three states.')
if __name__=='__main__':check(Path(sys.argv[1]))
