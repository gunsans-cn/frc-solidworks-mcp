"""Check the fixed perimeter frame STEP and report nominal module interface offsets."""
import argparse,csv,hashlib,json,math,runpy
from pathlib import Path
from OCP.BRepAdaptor import BRepAdaptor_Surface
from OCP.TopAbs import TopAbs_FACE, TopAbs_SOLID
from OCP.GeomAbs import GeomAbs_Cylinder
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
from OCP.TopoDS import TopoDS
from OCP.GProp import GProp_GProps
from OCP.BRepGProp import BRepGProp
from OCP.BRepCheck import BRepCheck_Analyzer

def audit(folder,write=False):
    if not __debug__:raise RuntimeError('Assertions required')
    helper=runpy.run_path(str(Path(__file__).with_name('check-lift.py')))
    items,bounds=helper['items'],helper['bounds']
    r=json.loads((folder/'frame.json').read_text(encoding='utf-8-sig'))
    s=r['spec']
    L,W=s['length_mm'],s['width_mm']
    digest=lambda f:hashlib.sha256((folder/f).read_bytes()).hexdigest().upper()
    assert digest('FRC_SwerveFrame.SLDASM')==r['assembly_sha256']
    assert digest('FRC_SwerveFrame.STEP')==r['step_sha256']
    assert r['fixed_instances']==43 and r['clashes']==0
    for b in r['bom']:assert digest(b['part']+'.SLDPRT')==b['sha256']
    reader=STEPControl_Reader()
    assert reader.ReadFile(str(folder/'FRC_SwerveFrame.STEP'))==IFSelect_RetDone and reader.TransferRoots()==1
    solids=list(items(reader.OneShape(),TopAbs_SOLID,TopoDS.Solid))
    assert len(solids)==43
    seats,inside,outside,corners,bridge,links=[set() for _ in range(6)]
    counts={}
    for solid in solids:
        assert BRepCheck_Analyzer(solid).IsValid()
        props=GProp_GProps()
        BRepGProp.VolumeProperties_s(solid,props)
        box=bounds(solid)
        # Distinguish tubes by both length and hole count, including square plans.
        key,=[b['part'] for b in r['bom'] if abs(props.Mass()-b['unit_volume_mm3'])<.01 and
              (not b['part'].startswith(('S_End','S_Side','S_Bridge')) or
               abs(max(box[3]-box[0],box[4]-box[1])-{'S_End':L,'S_Side':W-50.8,'S_Bridge':L-50.8}[b['part']])<.001)]
        counts[key]=counts.get(key,0)+1
        for face in items(solid,TopAbs_FACE,TopoDS.Face):
            surf=BRepAdaptor_Surface(face)
            if surf.GetType()!=GeomAbs_Cylinder:continue
            c=surf.Cylinder()
            assert abs(c.Axis().Direction().Z())>.999999
            xy=tuple(round(v,5) for v in c.Location().Coord()[:2])
            d=round(c.Radius()*2,4)
            z0,z1=[round(bounds(face)[i],4) for i in (2,5)]
            if key=='S_Sleeve':
                assert (z0,z1)==(0,50.8) and d in (8,5.4)
                (inside if d==5.4 else outside).add(xy)
            elif key=='S_Corner':
                if d==5.4:
                    assert (z0,z1)==(-3.175,0)
                    corners.add(xy)
            elif key=='S_Link':
                if d==5.4:
                    assert (z0,z1)==(50.8,53.975)
                    links.add(xy)
            else:
                assert d in (8,5.4) and (z0,z1) in ((0,2.032),(48.768,50.8))
                (seats if d==8 else bridge).add((*xy,z0))
    assert counts=={b['part']:b['quantity'] for b in r['bom']}
    assert inside==outside==corners and len(inside)==32
    def walls(holes):return {(*xy,z) for xy in holes for z in (0,48.768)}
    assert seats==walls(inside) and len(links)==8 and bridge==walls(links)
    rows=[]
    for i,(x,y) in enumerate(s['axes_mm']):
        signx=1 if x<L/2 else -1
        signy=1 if y<W/2 else -1
        for u in (-19.05,6.35,31.75,57.15):
            for a,b in [(u,-69.85),(-69.85,u)]:
                target=(x+signx*a,y+signy*b)
                actual=min(inside,key=lambda v:math.dist(target,v))
                error=math.dist(target,actual)
                assert error<.0001
                rows.append([i+1,*actual,round(error,6)])
    assert len({tuple(row[1:3]) for row in rows})==32
    if write:
        with (folder/'mount-check.csv').open('w',newline='',encoding='utf8') as stream:
            out=csv.writer(stream)
            out.writerow(['corner','x_mm','y_mm','nominal_error_mm','step_sha256'])
            for row in rows:out.writerow(row+[r['step_sha256']])
        with (folder/'frame-bom.csv').open('w',newline='',encoding='utf8') as stream:
            out=csv.writer(stream)
            out.writerow(['part','quantity','kind','unit_volume_mm3','part_sha256','assembly_sha256'])
            for b in r['bom']:out.writerow([b[k] for k in ('part','quantity','kind','unit_volume_mm3','sha256')]+[r['assembly_sha256']])
    print('43 solids, 32 sleeve stacks and 8 bridge holes PASS')

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('folder',type=Path)
    p.add_argument('--write',action='store_true')
    a=p.parse_args()
    audit(a.folder,a.write)
