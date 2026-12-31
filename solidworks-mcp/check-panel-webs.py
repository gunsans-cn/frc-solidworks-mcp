"""Measure clear material between distinct panel loops in the STEP. No active CAD session."""
import csv,json,math,sys,itertools,runpy
from pathlib import Path
from OCP.BRepExtrema import BRepExtrema_DistShapeShape
lib=runpy.run_path(str(Path(__file__).with_name('check-guard.py')))
globals().update({n:lib[n] for n in ('sha','need','read','pose','move','walk','bounds','identify','TopoDS','TopAbs_FACE',
    'TopAbs_WIRE','GeomAbs_Plane','BRepAdaptor_Surface','BRepAdaptor_Curve','BRepTools_WireExplorer','GeomAbs_Circle')})

def inspect(solid):
    face,=[f for f in walk(solid,TopAbs_FACE,TopoDS.Face) if BRepAdaptor_Surface(f).GetType()==GeomAbs_Plane
           and max(abs(bounds(f)[j]) for j in (2,5))<1e-5]
    loops={}
    radii={}
    for wire in walk(face,TopAbs_WIRE,TopoDS.Wire):
        l,b,_,r,t,_=bounds(wire)
        span=r-l
        side='L' if r<0 else 'R' if l>0 else 'C'
        if abs(span-183)<1e-5:name='outline'
        elif span>145:name='blind_groove'
        elif abs(span-28.575)<1e-5:name='bearing_'+side
        elif abs(span-5.5)<1e-5:name='tie_'+side
        else:name='window_'+side
        need(name not in loops,'Duplicate loop')
        loops[name]=wire
        radii[name]=[]
        it=BRepTools_WireExplorer(wire,face)
        circles=set()
        while it.More():
            curve=BRepAdaptor_Curve(it.Current())
            if curve.GetType()==GeomAbs_Circle:
                c=curve.Circle()
                # A STEP seam can divide one corner into two circular edges.
                circles.add(tuple(round(v,6) for v in (c.Location().X(),c.Location().Y(),c.Radius())))
            it.Next()
        radii[name]=sorted(c[-1] for c in circles)
    expected={'outline','blind_groove','bearing_L','bearing_R','tie_L','tie_R','window_L','window_C','window_R'}
    need(set(loops)==expected,'Unexpected panel')
    need(all(radii[n] and min(radii[n])>0 for n in expected),'Missing arcs')
    need(all(radii['window_'+s]==[5]*n for s,n in zip('LCR',[5,3,5])),'Window blends')
    need(radii['blind_groove'].count(1.5)==4,'Groove corners')
    pairs=[]
    def xy(p):return [round(p.X()+91.5,6),round(p.Y(),6)]
    for a,b in itertools.combinations(sorted(loops),2):
        d=BRepExtrema_DistShapeShape(loops[a],loops[b])
        need(d.IsDone() and d.NbSolution()>0 and d.Value()>1e-5,'Unresolved or touching loops '+a+' '+b)
        p,q=xy(d.PointOnShape1(1)),xy(d.PointOnShape2(1))
        need(abs(math.dist(p,q)-d.Value())<.00001,'Distance witness mismatch')
        pairs.append(dict(a=a,b=b,mm=round(d.Value(),6),start=p,end=q,
            depth='groove' if 'blind_groove' in (a,b) else 'through'))
    return sorted(pairs,key=lambda row:(row['mm'],row['a'],row['b'])),radii

def view(source,rev,pairs,out):
    import ezdxf
    paths={}
    for entity in ezdxf.readfile(source).modelspace():
        pts=entity.get_points('xyb')
        xs=[p[0] for p in pts]
        mid=(min(xs)+max(xs))/2
        side='L' if mid<75 else 'R' if mid>108 else 'C'
        if entity.dxf.layer=='OUTER':name='outline'
        elif entity.dxf.layer=='POCKET_2MM':name='blind_groove'
        elif entity.dxf.layer=='WINDOWS':name='window_'+side
        else:name=('bearing_' if min(p[1] for p in pts)<60 else 'tie_')+side
        need(name not in paths,'Repeated DXF contour')
        path=['M%.7f %.7f'%pts[0][:2]]
        for (x,y,b),(u,v,_) in zip(pts,pts[1:]+pts[:1]):
            if b:
                r=math.hypot(x-u,y-v)*(1+b*b)/abs(4*b)
                path.append('A%.7f %.7f 0 %d %d %.7f %.7f'%(r,r,abs(b)>1,b>0,u,v))
            else:path.append('L%.7f %.7f'%(u,v))
        paths[name]='<path id="'+name+'" d="'+' '.join(path)+' Z"/>'
    need(set(paths)=={p[k] for p in pairs for k in ('a','b')},'Unexpected contour ids')
    svg=paths.pop('outline')+''.join(paths.values())
    html=Path(__file__).with_name('web-review.html').read_text(encoding='utf8')
    (out/'Webs.html').write_text(html.replace('@SHAPES@',svg).replace('@DATA@',json.dumps(pairs)).replace('@REV@',rev),encoding='utf8')

def check(root,out):
    audit=read(root/'GuideReview/guard-check.json')
    step=root/'FRC_VehicleSweep.STEP'
    rev=sha(step)[:12].upper()
    need(audit['revision']==rev,'Stale panel')
    for k in ['geometry.json','FRC_VehicleSweep.STEP','G_Panel.SLDPRT','guard.json']:
        need(sha(root/k)==audit['source_hashes'][k],'Changed '+k)
    panel='G_Panel-'+rev+'.dxf'
    need(sha(root/'GuideReview'/panel)==audit['files'][panel],'Changed profile')
    data=read(root/'geometry.json')
    parts,_=identify(step,data)
    rows=[]
    for obj in data['poses']:
        if obj['key']=='G_Panel':
            body=move(parts[obj['instance']][1],pose(obj['pose']).Inverted())
            rows.append(inspect(body))
    need(len(rows)==2 and all(len(p)==36 for p,_ in rows),'Missing panel checks')
    def indexed(pairs):return {(p['a'],p['b']):p['mm'] for p in pairs}
    pairs,radii=rows[0]
    compare=indexed(rows[1][0])
    need(all(abs(v-compare[k])<.00001 for k,v in indexed(pairs).items()),'Panels differ')
    minima={key:next(row for row in pairs if row['depth']==key) for key in ['groove','through']}
    report=dict(revision=rev,step_sha256=sha(step),dxf_sha256=sha(root/'GuideReview'/panel),checked_panels=2,
        datum='DXF stock lower left, grooved face, mm',minimum=minima,arc_radii_mm=radii,pairs=pairs,
        scope='Minimum separation of distinct face wires only. Excludes local necks in one contour, tool paths, stiffness, fits and tolerances.')
    out.mkdir(exist_ok=False)
    (out/'webs.json').write_text(json.dumps(report,indent=2),encoding='utf8')
    with (out/'webs.csv').open('w',encoding='utf-8-sig',newline='') as dest:
        writer=csv.writer(dest)
        writer.writerow(['模型版本','边界 A','边界 B','最短距离 mm','A X','A Y','B X','B Y','比较范围'])
        for row in pairs:writer.writerow([rev,row['a'],row['b'],row['mm'],*row['start'],*row['end'],'含盲槽' if row['depth']=='groove' else '贯穿轮廓'])
    view(root/'GuideReview'/panel,rev,pairs,out)
    print(rev,minima)
if __name__=='__main__':check(*map(Path,sys.argv[1:]))
