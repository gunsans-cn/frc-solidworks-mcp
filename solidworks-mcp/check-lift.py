"""Independent STEP audit for a generated FRC lift. Requires cadquery-ocp-novtk."""
import argparse, csv, hashlib, json, math
from pathlib import Path
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
from OCP.TopExp import TopExp_Explorer
from OCP.TopAbs import TopAbs_SOLID, TopAbs_FACE
from OCP.TopoDS import TopoDS
from OCP.GeomAbs import GeomAbs_Cylinder
from OCP.BRepAdaptor import BRepAdaptor_Surface
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.GProp import GProp_GProps
from OCP.BRepGProp import BRepGProp
from OCP.BRepBndLib import BRepBndLib
from OCP.Bnd import Bnd_Box
from OCP.BRepExtrema import BRepExtrema_DistShapeShape

def items(shape,kind,cast):
    it=TopExp_Explorer(shape,kind)
    while it.More():
        yield cast(it.Current())
        it.Next()

def bounds(s):
    box=Bnd_Box()
    BRepBndLib.AddOptimal_s(s,box,False,False)
    return (*box.CornerMin().Coord(),*box.CornerMax().Coord())

def close(a,b,tol=.001):
    return all(abs(i-j)<tol for i,j in zip(a,b,strict=True))

def bores(s,radius):
    result=set()
    for face in items(s, TopAbs_FACE,TopoDS.Face):
        surf=BRepAdaptor_Surface(face)
        if surf.GetType()!=GeomAbs_Cylinder:continue
        cylinder=surf.Cylinder()
        if abs(cylinder.Radius()-radius)>.0001:continue
        assert abs(abs(cylinder.Axis().Direction().Z())-1)<.000001
        result.add(tuple(round(v,4) for v in cylinder.Location().Coord()[:2]))
    return result

def audit(folder):
    step=folder/'FRC_CascadeLift.STEP'
    info=json.loads((folder/'lift.json').read_text(encoding='utf-8-sig'))
    span=info['spec']['rail_spacing_mm']
    with (folder/'lift-bom.csv').open(encoding='utf-8-sig') as f:
        bom={r['part']:r for r in csv.DictReader(f)}
    reader=STEPControl_Reader()
    assert reader.ReadFile(str(step.resolve()))==IFSelect_RetDone and reader.TransferRoots()==1
    root=reader.OneShape()
    solids=list(items(root,TopAbs_SOLID,TopoDS.Solid))
    assert len(solids)==42
    groups={k:[] for k in bom}
    for solid in solids:
        assert BRepCheck_Analyzer(solid).IsValid()
        props=GProp_GProps()
        BRepGProp.VolumeProperties_s(solid,props)
        volume=props.Mass()
        k,=[k for k,v in bom.items() if abs(float(v['unit_volume_mm3'])-volume)<.01]
        groups[k].append(solid)
    for key,parts in groups.items():
        assert len(parts)==int(bom[key]['quantity'])
    foot,=groups['L_Foot']
    cross,=groups['L_Cross']
    probe,=groups['L_Probe']
    assert close(bounds(foot),[-32,-32,-10,span+32,32,0])
    assert close(bounds(cross),[12,-12,565,span-12,12,595])
    assert close(bounds(probe),[span/2-16,22,570+info['spec']['stage_travel_mm'],span/2+16,52,590+info['spec']['stage_travel_mm']])
    assert bores(foot,3.3)=={(round(x,4),y) for x in (50,span-50) for y in (-20,20)}
    assert bores(cross,2.75)=={(round(x,4),0) for x in (42,72,span-72,span-42)}
    for k,r,h in [('L_Outer',22,480),('L_Middle',17,540),('L_Inner',12,600)]:
        for rail,x in zip(sorted(groups[k],key=lambda s:bounds(s)[0]),(0,span)):
            assert close(bounds(rail),[x-r,-r,0,x+r,r,h])
    gaps=[]
    for roller in groups['L_Guide']:
        box=bounds(roller)
        stage='L_Middle' if box[2]<500 else 'L_Inner'
        tube=min(groups[stage],key=lambda s:abs(bounds(s)[0]+bounds(s)[3]-box[0]-box[3]))
        distance=BRepExtrema_DistShapeShape(roller,tube)
        assert distance.IsDone() and abs(distance.Value()-.15)<.0001
        gaps.append(distance.Value())
    return dict(assembly_sha256=info['assembly_sha256'],step_sha256=hashlib.sha256(step.read_bytes()).hexdigest(),
                solids=len(solids),mount_holes=8,guide_count=len(gaps),min_guide_gap_mm=min(gaps),
                max_guide_gap_mm=max(gaps),scope="STEP home geometry, not a load or travel test")

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('folder',type=Path)
    p.add_argument('--write',action='store_true')
    args=p.parse_args()
    result=json.dumps(audit(args.folder),indent=2)
    print(result)
    if args.write:(args.folder/'step-review.json').write_text(result,encoding='utf8')
