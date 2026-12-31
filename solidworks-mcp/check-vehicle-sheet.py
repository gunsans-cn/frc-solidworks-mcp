"""Read back V_Pad DXF and compare against STEP measurements and native file hashes. Requires ezdxf."""
import math,csv,json,sys,hashlib
from pathlib import Path
from collections import Counter
import ezdxf

def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()

def require(ok,msg):
    if not ok:raise ValueError(msg)

def check(root,folder):
    read=lambda p:json.loads(p.read_text(encoding='utf8'))
    audit=read(root/'sweep-check.json')
    meta=read(folder/'revision.json')
    step=digest(root/'FRC_VehicleSweep.STEP')
    rev=step[:12].upper()
    require(step==meta['step_sha256']==audit['step_sha256'] and rev==meta['revision'],'STEP revision')
    require(digest(root/'geometry.json')==audit['geometry_sha256'] and digest(root/'FRC_VehicleSweep.SLDASM')==audit['native_assembly_sha256'],'Source revision')
    for name,h in meta['files'].items():
        require(Path(name).name==name and digest(folder/name)==h,'Revision mismatch '+name)
    rows=list(csv.reader((folder/'BOM.csv').open(encoding='utf-8-sig')))[1:]
    powered=audit['valid_solids']==60
    guarded=audit['valid_solids']==53
    require(len(rows)==(31 if powered else 28 if guarded else 26) and sum(int(row[2]) for row in rows)==(60 if powered else 53 if guarded else 50)==audit['valid_solids'],'BOM totals')
    actual=Counter(i['key'] for i in read(root/'geometry.json')['poses'])
    for row in rows:
        require(row[0]==rev and Path(row[1]).name==row[1] and digest(root/row[1])==row[-1],'BOM file mismatch')
        require(int(row[2])==actual.pop(Path(row[1]).stem),'BOM quantity')
    p=audit['pad']
    doc=ezdxf.readfile(folder/('V_Pad-'+rev+'.dxf'))
    test=doc.audit()
    require(not test.errors and not test.fixes and doc.units==4,'DXF audit or units')
    m=doc.modelspace()
    poly,=m.query('LWPOLYLINE')
    holes=m.query('CIRCLE')
    require(len(m)==5 and len(holes)==4 and poly.closed,'Expected 4 holes and closed profile')
    edges=list(poly.virtual_entities())
    require(len(edges)==8,'Edge count')
    area=0
    def pt(e,start):
        if e.dxftype()=='ARC':return e.start_point if start else e.end_point
        return e.dxf.start if start else e.dxf.end
    for i,e in enumerate(edges):
        a,b=pt(e,True),pt(e,False)
        require(b.distance(pt(edges[(i+1)%8],True))<1e-6,'Open span')
        area+=.5*(a.x*b.y-a.y*b.x)
        if e.dxftype()=='ARC':
            ang=math.radians((e.dxf.end_angle-e.dxf.start_angle)%360)
            require(abs(ang-math.pi/2)<1e-7 and abs(e.dxf.radius-p['radius_mm'])<1e-6,'Corner')
            area+=.5*e.dxf.radius**2*(ang-math.sin(ang))
            for point,line in ((a,edges[i-1]),(b,edges[(i+1)%8])):
                require(line.dxftype()=='LINE' and abs((point-e.dxf.center).normalize().dot((line.dxf.end-line.dxf.start).normalize()))<1e-7,'Corner tangent')
        else:require(abs(a.distance(b)-140)<1e-6,'Span')
    obs=sorted([e.dxf.center.x,e.dxf.center.y,e.dxf.radius*2] for e in holes)
    require(obs==sorted(p['holes_mm']),'Hole locations')
    v=(area-sum(math.pi*e.dxf.radius**2 for e in holes))*p['thickness_mm']
    require(abs(v-p['volume_mm3'])<.00001,'DXF volume')
    print('Verified',rev,len(rows),'rows /',audit['valid_solids'],'instances, closed 1:1 mm profile, four R10 corners, four holes. Volume',v)
if __name__=='__main__':check(Path(sys.argv[1]),Path(sys.argv[2]))
