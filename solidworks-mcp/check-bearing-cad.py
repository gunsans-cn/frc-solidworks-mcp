"""Check REV STEP evidence in a local folder. Requires cadquery-ocp-novtk."""
import sys, json, hashlib
from pathlib import Path
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
from OCP.TopExp import TopExp_Explorer
from OCP.TopAbs import TopAbs_SOLID, TopAbs_FACE
from OCP.TopoDS import TopoDS
from OCP.GeomAbs import GeomAbs_Cylinder
from OCP.BRepAdaptor import BRepAdaptor_Surface
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.BRepBndLib import BRepBndLib
from OCP.Bnd import Bnd_Box
def walk(shape,typ):
    e=TopExp_Explorer(shape,typ)
    while e.More():
        yield e.Current()
        e.Next()
def check(row):
    p=Path(sys.argv[1])/row['step'].split('/')[-1]
    if hashlib.sha256(p.read_bytes()).hexdigest()!=row['sha256']:raise ValueError('New vendor revision: '+p.name)
    r=STEPControl_Reader()
    if r.ReadFile(str(p.resolve()))!=IFSelect_RetDone or r.TransferRoots()<1:raise ValueError(p.name)
    shape=r.OneShape()
    if not BRepCheck_Analyzer(shape).IsValid() or len(list(walk(shape,TopAbs_SOLID)))!=row['solids']:raise ValueError('Topology: '+p.name)
    box=Bnd_Box()
    BRepBndLib.AddOptimal_s(shape,box,False,False)
    dims=[a-b for a,b in zip(box.CornerMax().Coord(),box.CornerMin().Coord())]
    ds=[]
    for face in walk(shape,TopAbs_FACE):
        a=BRepAdaptor_Surface(TopoDS.Face(face))
        if a.GetType()!=GeomAbs_Cylinder:continue
        c=a.Cylinder()
        if abs(c.Axis().Direction().Z())>.999999 and abs(c.Location().X())+abs(c.Location().Y())<.0001:
            ds.append(2*c.Radius())
    ref=[row['outer_envelope_mm']]*2+[row['width_mm']]
    if max(abs(a-b) for a,b in zip(dims,ref))>.0001 or not any(abs(x-row['seat_od_mm'])<.0001 for x in ds):
        raise ValueError('Envelope or seat: '+p.name)
    print(p.name,row['solids'],'solids',*[round(a,5) for a in dims],'seat',row['seat_od_mm'])
for row in json.loads(Path(__file__).with_name('bearings.json').read_text()):
    if row['step']:check(row)
