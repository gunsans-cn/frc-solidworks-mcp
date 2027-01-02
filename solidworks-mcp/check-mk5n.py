"""Check MK5n frame cuts and interfaces against the actual STEP. Requires cadquery-ocp-novtk."""
from pathlib import Path
import argparse,csv,hashlib,json,math,runpy
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
from OCP.BRepAdaptor import BRepAdaptor_Surface
from OCP.GeomAbs import GeomAbs_Cylinder,GeomAbs_Plane
from OCP.TopAbs import TopAbs_SOLID,TopAbs_FACE
from OCP.TopoDS import TopoDS
from OCP.TopLoc import TopLoc_Location
from OCP.gp import gp_Pnt,gp_Trsf,gp_Ax1,gp_Dir
from OCP.BRepCheck import BRepCheck_Analyzer
util=runpy.run_path(str(Path(__file__).with_name('check-lift.py')))
bounds,items=util['bounds'],util['items']

def sweep(body,x,y):
    # Orthogonal support planes give an outer polygon around the yaw axis.
    peak=0.
    axis=gp_Ax1(gp_Pnt(x,y,0),gp_Dir(0,0,1))
    for j in range(12):
        t=gp_Trsf()
        t.SetRotation(axis,math.tau*j/48)
        a,b,_,d,e,_=bounds(body.Moved(TopLoc_Location(t)))
        peak=max(peak,x-a,d-x,y-b,e-y)
    return peak,(peak+.0001)/math.cos(math.pi/48)

EXPECTED = {
    "FRC_MK5n.SLDASM", "FRC_MK5n.STEP", "LayoutA.x_t", "LayoutB.x_t",
    "mk5n-poses.json", "MK5n_A.SLDPRT", "MK5n_B.SLDPRT", "N_End.SLDPRT",
    "N_Side.SLDPRT", "S_Bridge.SLDPRT", "S_Link.SLDPRT",
}


def verify_inputs(folder):
    rec = json.loads((folder / "mk5n.json").read_text(encoding="utf-8-sig"))
    recorded = rec["sha256"]
    if not isinstance(recorded, dict) or set(recorded) != EXPECTED:
        raise ValueError("Expected exactly the 11 MK5n build inputs and outputs")
    for name in sorted(EXPECTED):
        path = folder / name
        if path.resolve().parent != folder.resolve():
            raise ValueError(f"External reference: {name}")
        with path.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest().upper()
        if recorded[name] != digest:
            raise ValueError(f"Revision mismatch: {name}")
    poses = json.loads((folder / "mk5n-poses.json").read_text(encoding="utf-8-sig"))
    rows = poses["rows"]
    expected = sorted(["MK5n_A", "MK5n_B", "N_End", "N_Side", "S_Link"] * 2 + ["S_Bridge"])
    if sorted(row["key"] for row in rows) != expected or len({row["id"] for row in rows}) != 11:
        raise ValueError("Unexpected assembly instances")
    if poses["clashes"] != 0 or poses["mates"] != 8:
        raise ValueError("Native fit or mate check failed")
    for row in rows:
        module = row["key"].startswith("MK5n_")
        if row["solids"] != (10 if module else 1) or (module and row["state"] != 3):
            raise ValueError(f"Invalid body count or free module: {row['id']}")
    return rec


def audit(folder,write):
    if not __debug__:raise RuntimeError('Assertions required')
    rec=verify_inputs(folder)
    spec=rec['spec']
    L,W=spec['length_mm'],spec['width_mm']
    reader=STEPControl_Reader()
    assert reader.ReadFile(str(folder/'FRC_MK5n.STEP'))==IFSelect_RetDone and reader.TransferRoots()==1
    solids=list(items(reader.OneShape(),TopAbs_SOLID,TopoDS.Solid))
    assert len(solids)==47
    rail_centers=set()
    screws=set()
    plate_holes=set()
    chamfers=set()
    moving=[]
    for g in solids:
        a,b,z,d,e,h=bounds(g)
        w,t=d-a,e-b
        rail=abs(z-44.45)<.001 and abs(h-95.25)<.001 and max(w,t)>300
        if abs(z)<.001 or abs(z-24.60625)<.001:
            x=66.675 if a<L/2 else L-66.675
            y=66.675 if b<W/2 else W-66.675
            moving.append((x,y,'wheel' if abs(z)<.001 else 'fork',*sweep(g,x,y)))
        if rail:assert BRepCheck_Analyzer(g).IsValid()
        for f in items(g,TopAbs_FACE,TopoDS.Face):
            sf=BRepAdaptor_Surface(f)
            if sf.GetType()==GeomAbs_Plane and rail:
                u,v,n=sf.Plane().Axis().Direction().Coord()
                if abs(abs(u)-math.sqrt(.5))<1e-6 and abs(n)<1e-6:
                    cx,cy,_,dx,dy,_=bounds(f)
                    assert abs(dx-cx-4.7625)+abs(dy-cy-4.7625)<.001
                    chamfers.add(tuple(round(q,4) for q in (cx,cy)))
            if sf.GetType()!=GeomAbs_Cylinder:continue
            c=sf.Cylinder()
            if abs(c.Axis().Direction().Z())<.999999:continue
            xy=tuple(round(q,4) for q in c.Location().Coord()[:2])
            if abs(c.Radius()-2.4892)<.00001:
                c0,c1=[round(bounds(f)[i],4) for i in (2,5)]
                if rail:rail_centers.add((*xy,c0,c1))
                elif abs(h-44.45)<.001:plate_holes.add(xy)
            if abs(c.Radius()-2.413)<.00001 and z<37 and h>100:screws.add(xy)
    expected=set()
    cuts=set()
    for x in (0,L):
        for y in (0,W):
            sx,sy=(-1 if x else 1),(-1 if y else 1)
            for i,j in ((114.3,12.7),(152.4,12.7),(12.7,114.3),(12.7,152.4)):
                expected.add((round(x+sx*i,4),round(y+sy*j,4)))
            for i,j in ((107.95,20.6375),(20.6375,107.95)):
                cuts.add((round(x+sx*i-(4.7625 if x else 0),4),round(y+sy*j-(4.7625 if y else 0),4)))
    assert cuts==chamfers,(cuts-chamfers,chamfers-cuts)
    assert rail_centers=={(*p,u,v) for p in expected for u,v in ((44.45,46.482),(93.218,95.25))},rail_centers
    assert len(plate_holes)==20 and expected<=plate_holes
    assert expected<=screws,(screws,expected-screws)
    assert len(moving)==8 and len({row[:3] for row in moving})==8
    r=max(row[-1] for row in moving)
    dist=(2*(107.95-66.675)+4.7625)/math.sqrt(2)
    assert dist>r
    report=dict(assembly_sha256=rec['sha256']['FRC_MK5n.SLDASM'],step_sha256=rec['sha256']['FRC_MK5n.STEP'],
                mounting_locations_mm=sorted(expected),inside_chamfers=8,solids=len(solids),
                radius_samples=moving,clearance_lower_mm=dist-r,sharp_corner_distance_mm=math.sqrt(2)*41.275,
                limit='Only wheel and fork against the four outer tubes for a full steering turn at the exported wheel roll. No loads, cabling, motors or fastener access.')
    if write:
        (folder/'mk5n-check.json').write_text(json.dumps(report,indent=2),encoding='utf8')
        with (folder/'mk5n-holes.csv').open('w',newline='',encoding='utf-8-sig') as hfile:
            writer=csv.writer(hfile)
            writer.writerow(['x_mm','y_mm','through_mm','assembly_sha256'])
            for x,y in sorted(expected):writer.writerow([x,y,4.9784,report['assembly_sha256']])
    print('47 solids, 16 stacks, 8 chamfers, yaw bound mm',dist-r)
    return report

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('folder',type=Path)
    p.add_argument('--write',action='store_true')
    a=p.parse_args()
    audit(a.folder,a.write)

