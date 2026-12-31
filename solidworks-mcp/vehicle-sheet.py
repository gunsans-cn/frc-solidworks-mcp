"""A3 review drawing, plate DXF and versioned component list. Requires reportlab."""
from pathlib import Path
import json,sys,hashlib,csv,math,runpy
from collections import Counter
from reportlab.pdfgen.canvas import Canvas
from reportlab.lib.units import mm
from reportlab.lib.colors import HexColor

def draw(path,p,revision):
    c=Canvas(str(path),pagesize=(420*mm,297*mm),invariant=True)
    c.setTitle('V_Pad / '+revision+' / dimensional review')
    c.scale(mm,mm)
    ink='#152f42';note='#146a79';accent='#ae4b13'
    def pen(color=ink,width=.28):
        c.setLineWidth(width);c.setStrokeColor(HexColor(color));c.setFillColor(HexColor(color))
    def text(x,y,s,h=3.6,bold=False,col=ink,center=False,angle=0):
        c.saveState();c.translate(x,y);c.rotate(angle)
        c.setFillColor(HexColor(col));c.setFont('Helvetica-Bold' if bold else 'Helvetica',h)
        (c.drawCentredString if center else c.drawString)(0,0,str(s));c.restoreState()
    def line(x,y,X,Y):c.line(x,y,X,Y)
    def arrow(x,y,a):
        c.saveState();c.translate(x,y);c.rotate(a);path=c.beginPath()
        path.moveTo(0,0);path.lineTo(3.6,.6);path.lineTo(3.6,-.6);path.close()
        c.drawPath(path,fill=1,stroke=0);c.restoreState()
    def horizontal(x,X,y,base,txt):
        pen(note,.18);line(x,base,x,y+2);line(X,base,X,y+2);line(x,y,X,y)
        arrow(x,y,0);arrow(X,y,180);text((x+X)/2,y+1.7,txt,4,col=note,center=True)
    def vertical(y,Y,x,base,txt):
        pen(note,.18);line(base,y,x-2,y);line(base,Y,x-2,Y);line(x,y,x,Y)
        arrow(x,y,90);arrow(x,Y,-90);text(x-1.8,(y+Y)/2,txt,4,col=note,center=True,angle=90)
    pen(ink,.4);c.rect(10,10,400,277);line(10,48,410,48)
    text(20,274,'FRC    /    MECHANICAL DESIGN',4.3,True,note)
    text(298,274,'CHECK PRINT    /    NOT FOR FABRICATION',4,True,accent)
    pen(ink,.5);c.roundRect(55,67,160,160,10)
    for x,y,d in p['holes_mm']:
        x+=55;y+=67
        pen(ink,.45);c.circle(x,y,d/2)
        pen(note,.18);line(x-6,y,x+6,y);line(x,y-6,x,y+6)
    horizontal(55,215,257,229,'160')
    horizontal(55,75,241,229,'20')
    horizontal(75,195,241,215,'120')
    vertical(67,227,23,54,'160')
    vertical(67,87,39,54,'20')
    vertical(87,207,39,69,'120')
    pen(note,.2);line(197.33,204.67,219,183);line(219,183,250,183);arrow(197.33,204.67,-45)
    text(220,185,'4x Ø6.6 THRU',3.9,True,note)
    line(212.071,69.929,223,59);line(223,59,246,59);arrow(212.071,69.929,-45);text(224,61,'4x R10',3.8,True,note)
    pen(ink,.48);c.rect(263,67,6.35,160)
    pen(ink,.18);c.setDash(2,1)
    for h in (83.7,90.3,203.7,210.3):line(263,h,269.35,h)
    c.setDash()
    pen(note,.18);line(263,229,263,245);line(269.35,229,269.35,245);line(250,242,282,242)
    arrow(263,242,180);arrow(269.35,242,0);text(271,244,'6.35',4,True,note)
    text(135,55,'FRONT',3.4,True,note,True);text(266,55,'RIGHT',3.4,True,note,True)
    pen(ink,.22);line(292,48,292,264)
    text(301,246,'HOLE COORDINATES',4.8,True)
    text(301,236,'Origin at lower-left theoretical corner',3.8)
    for i,row in enumerate([('ID','X','Y','SIZE'),('01','20','20','Ø6.6'),('02','20','140','Ø6.6'),('03','140','20','Ø6.6'),('04','140','140','Ø6.6')]):
        y=221-i*11
        for x,s in zip([301,328,354,382],row):text(x,y,s,4,i==0,note if i==0 else ink)
        pen('#a9bec5',.18);line(301,y-3,400,y-3)
    text(301,154,'REVIEW NOTES',4.8,True)
    for i,s in enumerate(['All dimensions in millimeters.','Holes through full thickness.','Matching pitch 120 x 120 mm.','Material and finish pending.','Hole fit and tolerances pending.','Confirm fastening and cable access.']):
        text(301,143-i*9,s,4)
    text(301,74,'NET VOLUME',3.5,True,note);text(301,63,format(p['volume_mm3'],',.2f')+' mm³',5.5,True)
    pen(ink,.25);line(195,10,195,48);line(292,10,292,48);line(353,10,353,48)
    text(18,36,'VEHICLE   /   SENSOR PLATFORM',3.8,True,note)
    text(18,20,'Pivot mounting plate',8.3,True)
    for x,h,v in [(202,'MODEL REVISION',revision),(299,'DRAWING','V-PAD-01'),(360,'A3   /   SHEET 1 OF 1','1 : 1')]:
        text(x,36,h,3.5,True,note);text(x,20,v,5.4,True)
    c.showPage();c.save()

def digest(f):return hashlib.sha256(f.read_bytes()).hexdigest()

def make(root,out):
    info=json.loads((root/'sweep-check.json').read_text(encoding='utf8'))
    for file,key in [('V_Pad.SLDPRT','native_pad_sha256'),('FRC_VehicleSweep.SLDASM','native_assembly_sha256'),('FRC_VehicleSweep.STEP','step_sha256'),('geometry.json','geometry_sha256')]:
        if digest(root/file)!=info[key]:raise ValueError('Recheck '+file)
    g=json.loads((root/'geometry.json').read_text(encoding='utf8'))
    count=Counter(m['key'] for m in g['poses'])
    p=info['pad']
    powered='D_Belt' in count
    guarded='G_Hood' in count
    if (len(count)!=(31 if powered else 28 if guarded else 26) or sum(count.values())!=(60 if powered else 53 if guarded else 50) or sum(count.values())!=info['valid_solids'] or count['V_Pad']!=1 or
        [p[k] for k in ['width_mm','depth_mm','radius_mm','thickness_mm']]!=[160,160,10,6.35] or
        p['holes_mm']!=[[x,y,6.6] for x in (20,140) for y in (20,140)] or
        abs(g['parts']['V_Pad']['volume_mm3']-p['volume_mm3'])>.001):raise ValueError('Unexpected pad or assembly revision')
    rev=info['step_sha256'][:12].upper()
    export=runpy.run_path(str(Path(__file__).resolve().parents[1]/'frc-solidworks/scripts/plate_dxf.py'))['export_contours']
    arcs=[dict(start=dict(x=x,y=y),end=dict(x=u,y=v),sweep_rad=math.pi/2)
          for x,y,u,v in [(150,0,160,10),(160,150,150,160),(10,160,0,150),(0,10,10,0)]]
    spec=dict(arcs=arcs,pocket_depth_mm=0,windows=[],thickness_mm=6.35,holes=[dict(center=dict(x=x,y=y),diameter_mm=d) for x,y,d in p['holes_mm']])
    dxf=export(spec,[p['volume_mm3'],g['parts']['V_Pad']['volume_mm3']])
    out.mkdir(exist_ok=False)
    prefix='V_Pad-'+rev
    (out/(prefix+'.dxf')).write_bytes(dxf.encode('ascii'))
    draw(out/(prefix+'.pdf'),p,rev)
    with (out/'BOM.csv').open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f)
        w.writerow(['模型版本','文件','几何实例数','类别','采购状态','零件 SHA256'])
        for k,n in sorted(count.items()):
            kind='外购候选（简化安装包络）' if k=='G_REV1916' else '自制候选' if k in {'G_Panel','G_Tie','G_Hood','V_Pad','V_Riser','P_Arm','P_Deck','P_Fork','P_Base','P_Bridge','P_Tongue','Sideplate','Deck'} else '测试件' if k=='V_Mast' else '简化占位' if k.endswith('Envelope') or k in {'Support','Wheel','Roller'} else '未核实'
            if k.startswith('D_'):
                kind={'D_Shaft':'自制候选（待核公差）','D_Flange':'外购带轮组成部分（不可重复计购）',
                      'D_Belt':'外购候选（带体包络）','D_Pulley':'外购候选（带轮包络）'}[k]
            w.writerow([rev,k+'.SLDPRT',n,kind,'待审核，不下单',digest(root/(k+'.SLDPRT'))])
    hashes={p.name:digest(p) for p in sorted(out.iterdir())}
    (out/'revision.json').write_text(json.dumps(dict(step_sha256=info['step_sha256'],revision=rev,files=hashes,order_ready=False),indent=2))
    print(prefix)
if __name__=='__main__':make(Path(sys.argv[1]),Path(sys.argv[2]))
