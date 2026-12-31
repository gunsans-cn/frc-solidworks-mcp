"""Substitute the vendor solid at all bearing seats in memory. Export reviewed geometry only."""
import csv,hashlib,json,math,runpy,sys
from pathlib import Path
from OCP.gp import gp_Trsf
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
from OCP.TopExp import TopExp_Explorer
from OCP.TopAbs import TopAbs_SOLID,TopAbs_FACE,TopAbs_WIRE,TopAbs_REVERSED
from OCP.TopoDS import TopoDS
from OCP.BRepAdaptor import BRepAdaptor_Surface,BRepAdaptor_Curve
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.BRepTools import BRepTools_WireExplorer
from OCP.BRepExtrema import BRepExtrema_DistShapeShape
from OCP.BRepAlgoAPI import BRepAlgoAPI_Common
from OCP.GeomAbs import GeomAbs_Plane,GeomAbs_Circle,GeomAbs_Line
import ezdxf
lib=runpy.run_path(str(Path(__file__).with_name('check-vehicle.py')))
need,volume,bounds,move,identify=[lib[k] for k in ('need','volume','bounds','move','identify')]

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def read(path):return json.loads(path.read_text(encoding='utf8'))

def walk(body,kind,cast):
    it=TopExp_Explorer(body,kind)
    while it.More():
        yield cast(it.Current())
        it.Next()

def pose(t,z=0):
    tr=gp_Trsf()
    tr.SetValues(*(a for j in range(3) for a in (t[j],t[3+j],t[6+j],1000*t[9+j]+z*t[j+6])))
    return tr

def dist(a,b):
    op=BRepExtrema_DistShapeShape(a,b)
    need(op.IsDone(),'Distance failed')
    return op.Value()

def overlap(a,b):
    op=BRepAlgoAPI_Common(a,b)
    need(op.IsDone(),'Intersection failed')
    return volume(op.Shape())

def supplier(path):
    sku,=[r for r in read(Path(__file__).with_name('bearings.json')) if r['sku']=='REV-21-1916-PK4']
    need(sha(path)==sku['sha256'] and sku['pack']==4 and sku['shaft_profiles']==['rounded_hex'],'Unverified supplier revision')
    reader=STEPControl_Reader()
    need(reader.ReadFile(str(path.resolve()))==IFSelect_RetDone and reader.TransferRoots()==1,'Supplier model read')
    body,=walk(reader.OneShape(),TopAbs_SOLID,TopoDS.Solid)
    need(BRepCheck_Analyzer(body).IsValid(),'Invalid vendor solid')
    half=[sku['outer_envelope_mm']/2]*2+[sku['width_mm']/2]
    need(max(abs(a-b) for a,b in zip(bounds(body),[-v for v in half]+half))<.0001,'Supplier origin')
    return sku,body

def sub(parts,poses,sku,body):
    placed={n:move(body,pose(poses[n],sku['width_mm']/2)) for n,(k,_,_) in parts.items() if k=='G_REV1916'}
    need(len(placed)==4,'Bearing quantity')
    rows=[]
    for n,a in placed.items():
        box=bounds(a)
        need(max(abs(x-y) for x,y in zip(box,parts[n][2]))<.0001,'Flange alignment')
        checks=[]
        for m,(k,b,q) in parts.items():
            if n==m or any(box[j]>q[j+3]+1 or q[j]>box[j+3]+1 for j in range(3)):continue
            b=placed.get(m,b)
            gap=dist(a,b)
            v=overlap(a,b) if gap<.00001 else 0
            need(v<.00001,'Vendor clash '+n+' '+m)
            checks.append(dict(instance=m,key=k,gap_mm=gap,overlap_mm3=v))
        for k,d in [('Shaft',.025),('G_Panel',0)]:
            c,=[e for e in checks if e['key']==k or (k=='Shaft' and e['key']=='D_Shaft')]
            need(abs(c['gap_mm']-d)<.0001,'Seat or shaft clearance '+n)
        rows.append(dict(instance=n,nearby=checks))
    return rows

def profile(panel):
    # Extract from the grooved face, in native local coordinates. Keep arcs analytic.
    face,=[f for f in walk(panel,TopAbs_FACE,TopoDS.Face)
           if BRepAdaptor_Surface(f).GetType()==GeomAbs_Plane and max(abs(bounds(f)[j]) for j in (2,5))<1e-5]
    contours=[]
    for w in walk(face,TopAbs_WIRE,TopoDS.Wire):
        e=BRepTools_WireExplorer(w,face)
        pts=[]
        while e.More():
            edge=e.Current()
            c=BRepAdaptor_Curve(edge)
            a,b=c.FirstParameter(),c.LastParameter()
            if edge.Orientation()==TopAbs_REVERSED:a,b=b,a
            arc=c.GetType()==GeomAbs_Circle
            need(arc or c.GetType()==GeomAbs_Line,'Non-analytic edge')
            sign=1
            steps=1
            if arc:
                sign=c.Circle().Axis().Direction().Z()
                need(abs(abs(sign)-1)<.00001,'Tilted circle')
                steps=max(1,math.ceil(abs(b-a)/math.pi-1e-8))
            for j in range(steps):
                q=c.Value(a+(b-a)*j/steps)
                if pts:need(math.hypot(last.X()-q.X(),last.Y()-q.Y())<1e-5,'Wire gap')
                pts.append((round(q.X()+91.5,8),round(q.Y(),8),round(math.tan((b-a)/(4*steps))*sign,12) if arc else 0))
                last=c.Value(a+(b-a)*(j+1)/steps)
            e.Next()
        need(math.hypot(last.X()+91.5-pts[0][0],last.Y()-pts[0][1])<1e-5,'Open wire')
        x,y,_,u,v,_=bounds(w)
        width=u-x
        if width>180:layer='OUTER'
        elif width>145:layer='POCKET_2MM'
        elif abs(width-28.575)<.0001 or abs(width-5.5)<.0001:layer='BORES'
        else:layer='WINDOWS'
        contours.append((layer,pts))
    return contours

def area(points):
    s=0
    for (x,y,b),(u,v,_) in zip(points,points[1:]+points[:1]):
        s+=x*v-y*u
        if b:
            angle=4*math.atan(b)
            r=math.hypot(x-u,y-v)/(2*math.sin(angle/2))
            s+=r*r*(angle-math.sin(angle))
    return abs(s)/2

def write_panel(path,contours,report):
    cad=ezdxf.new('R2010',units=4)
    layers={'OUTER':7,'POCKET_2MM':1,'BORES':5,'WINDOWS':3}
    for k,c in layers.items():cad.layers.add(k,color=c)
    for layer,p in contours:
        cad.modelspace().add_lwpolyline(p,format='xyb',close=True,dxfattribs={'layer':layer})
    cad.saveas(path)
    doc=ezdxf.readfile(path)
    audit=doc.audit()
    need(doc.units==4 and not audit.errors and not audit.fixes,'DXF invalid')
    areas={k:[] for k in layers}
    need(len(doc.modelspace())==len(contours)==9,'Loop count')
    for ent,(layer,pts) in zip(doc.modelspace(),contours):
        need(ent.closed and ent.dxf.layer==layer,'Layer or closure')
        p=ent.get_points('xyb')
        need(len(p)==len(pts) and all(abs(a-b)<1e-9 for u,v in zip(p,pts) for a,b in zip(u,v)),'DXF geometry')
        areas[layer].append(float(area(p)))
    need([len(v) for v in areas.values()]==[1,1,4,3],'Loop classification')
    before=6.35*(sum(areas['OUTER'])-sum(areas['BORES']))-2*sum(areas['POCKET_2MM'])
    after=before-6.35*sum(areas['WINDOWS'])
    need(abs(before-report['before_mm3'])+abs(after-report['after_mm3'])<.001,'Volume mismatch')
    return dict(area_mm2=areas,before_mm3=before,after_mm3=after)

def check(root,source,out):
    meta=read(root/'sweep-check.json')
    g=read(root/'geometry.json')
    report=read(root/'guard.json')
    step=root/'FRC_VehicleSweep.STEP'
    need(sha(step)==meta['step_sha256'] and sha(root/'geometry.json')==meta['geometry_sha256'] and
         sha(root/'FRC_VehicleSweep.SLDASM')==meta['native_assembly_sha256'],'Changed assembly')
    need(read(root/'inspection.json')['spec']['guard']==report['spec'],'Changed guide')
    sku,body=supplier(source)
    parts,worst=identify(step,g)
    poses={p['instance']:p['pose'] for p in g['poses']}
    subs=sub(parts,poses,sku,body)
    def group(key):return [(n,a) for n,(k,a,_) in parts.items() if k==key]
    (_,hood),=group('G_Hood')
    panels=group('G_Panel')
    gaps={n:dist(hood,a) for k in ['G_Panel','G_Tie','Roller'] for n,a in group(k)}
    need(len(panels)==2 and len(gaps)==6,'Guard group')
    for n,d in gaps.items():
        key=parts[n][0]
        if key=='G_Panel':need(abs(d-.25)<.0001,'Seat clearance')
        else:need(d>=report['spec']['tie_clearance_lower_mm' if key=='G_Tie' else 'roller_radial_clearance_lower_mm']-.0001,'Guard clearance')
    profiles=[]
    for n,a in panels:
        need(abs(volume(a)-report['after_mm3'])<.001,'Panel volume')
        profiles.append(profile(move(a,pose(poses[n]).Inverted())))
    for k in ('OUTER','POCKET_2MM','WINDOWS','BORES'):
        a,b=[sorted(area(pts) for layer,pts in p if layer==k) for p in profiles]
        need(len(a)==len(b) and all(abs(x-y)<.0001 for x,y in zip(a,b)),'Panels differ')
    rev=sha(step)[:12].upper()
    out.mkdir(exist_ok=False)
    panel=out/('G_Panel-'+rev+'.dxf')
    measures=write_panel(panel,profiles[0],report)
    drawing=panel.with_suffix('.pdf')
    runpy.run_path(str(Path(__file__).with_name('guard-sheet.py')))['draw'](panel,drawing,rev,report['spec'])
    purchase=out/'Purchase-review.csv'
    with purchase.open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f)
        w.writerow(['版本','供应商','料号','实例数','件每包','包数','安装位','资料','CAD SHA256','状态'])
        w.writerow([rev,sku['vendor'],sku['sku'],len(subs),sku['pack'],math.ceil(len(subs)/sku['pack']),
            ' | '.join(sorted(r['instance'] for r in subs)),sku['source'],sku['sha256'],'仅安装几何通过，需核实公差、载荷和固定方式，禁止自动下单'])
    inputs=[p for p in root.iterdir() if p.suffix.upper() in ('.SLDASM','.SLDPRT','.STEP') or p.name in ('geometry.json','inspection.json','guard.json','sweep-check.json')]
    result=dict(revision=rev,source_hashes={p.name:sha(p) for p in inputs},files={p.name:sha(p) for p in (panel,purchase,drawing)},
        order_ready=False,sku=sku,static_substitution=subs,hood_gaps_mm=gaps,panel=measures)
    (out/'guard-check.json').write_text(json.dumps(result,indent=2),encoding='utf8')
    print(rev,len(subs),'bearing locations',gaps,measures)
if __name__=='__main__':check(*map(Path,sys.argv[1:]))
