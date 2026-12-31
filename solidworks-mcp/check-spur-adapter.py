"""Check the long Falcon-to-hex adapter against the embedded catalog using cadquery-ocp-novtk."""
import hashlib,json,math,sys
from pathlib import Path
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
from OCP.TopExp import TopExp_Explorer
from OCP.TopAbs import TopAbs_SOLID,TopAbs_FACE
from OCP.TopoDS import TopoDS
from OCP.GeomAbs import GeomAbs_Plane
from OCP.BRepAdaptor import BRepAdaptor_Surface
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.BRepBndLib import BRepBndLib
from OCP.Bnd import Bnd_Box
from OCP.GProp import GProp_GProps
from OCP.BRepGProp import BRepGProp

def items(s,kind,cast):
    it=TopExp_Explorer(s,kind)
    while it.More():
        yield cast(it.Current())
        it.Next()

def check(path):
    if not __debug__:raise RuntimeError("Do not disable geometry checks")
    row=json.loads(Path(__file__).with_name("spur20.json").read_text())["adapter"]
    assert hashlib.sha256(path.read_bytes()).hexdigest()==row['sha256']
    entry,=[v for v in row['variants'] if v['verified_step']]
    assert entry['sku']=='am-4187'
    r=STEPControl_Reader()
    assert r.ReadFile(str(path.resolve()))==IFSelect_RetDone and r.TransferRoots()==1
    body,=items(r.OneShape(),TopAbs_SOLID,TopoDS.Solid)
    assert BRepCheck_Analyzer(body).IsValid()
    box=Bnd_Box()
    BRepBndLib.AddOptimal_s(body,box,False,False)
    assert abs(box.CornerMax().Z()-box.CornerMin().Z()-entry['length_mm'])<.001
    flats=[]
    for f in items(body,TopAbs_FACE,TopoDS.Face):
        surf=BRepAdaptor_Surface(f)
        if surf.GetType()!=GeomAbs_Plane:continue
        props=GProp_GProps()
        BRepGProp.SurfaceProperties_s(f,props)
        if props.Mass()<150:continue
        n=surf.Plane().Axis().Direction()
        assert abs(n.Z())<1e-6
        flats.append(props.CentreOfMass().Coord())
    assert len(flats)==6
    for a in flats:
        ds=sorted(math.dist(a,b) for b in flats)
        assert abs(ds[-1]-row['output_hex_mm'])<.001
        assert abs(ds[1]-ds[-1]/2)<.001 and abs(ds[2]-ds[-1]/2)<.001
    print(entry['sku'],entry['length_mm'],row['output_hex_mm'],'mm, external envelope only')
if __name__=='__main__':check(Path(sys.argv[1]))
