"""Independent FUEL assembly verification. Requires cadquery-ocp-novtk."""
import json,sys,math,hashlib
from collections import Counter
from pathlib import Path
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
from OCP.TopExp import TopExp_Explorer
from OCP.TopAbs import TopAbs_SOLID
from OCP.TopoDS import TopoDS
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.GProp import GProp_GProps
from OCP.BRepGProp import BRepGProp
from OCP.BRepBndLib import BRepBndLib
from OCP.Bnd import Bnd_Box

def check(path):
    g=json.loads((path/'geometry.json').read_text(encoding='utf8'))
    report=json.loads((path/'inspection.json').read_text(encoding='utf8'))
    step=path/'FRC_FUEL_Module.STEP'
    reader=STEPControl_Reader()
    if reader.ReadFile(str(step.resolve()))!=IFSelect_RetDone or reader.TransferRoots()!=1:
        raise ValueError('STEP load failed')
    shape=reader.OneShape()
    solids=TopExp_Explorer(shape,TopAbs_SOLID)
    expected=[]
    if Counter(i['key'] for i in g['poses'])!=report['counts'] or len(g['poses'])!=106:
        raise ValueError('BOM mismatch')
    for i in g['poses']:
        part=g['parts'][i['key']]
        a=part['mesh']
        t=i['pose']
        if t[:9]!=[1,0,0,0,1,0,0,0,1]:
            raise ValueError('Expected neutral pose')
        bounds=[op(a[j::3])+1000*t[9+j] for op in (min,max) for j in range(3)]
        expected.append((part['volume_mm3'],bounds,i['instance']))
    n=0
    worstV=worstB=0
    while solids.More():
        solid=TopoDS.Solid(solids.Current())
        if not BRepCheck_Analyzer(solid).IsValid(): raise ValueError('Invalid STEP solid')
        props=GProp_GProps()
        BRepGProp.VolumeProperties_s(solid,props)
        box=Bnd_Box()
        BRepBndLib.AddOptimal_s(solid,box,False,False)
        b=[*box.CornerMin().Coord(),*box.CornerMax().Coord()]
        v=props.Mass()
        def errors(item):
            return abs(v-item[0]),max(abs(x-y) for x,y in zip(b,item[1]))
        match=min(expected,key=lambda x:sum(errors(x)))
        dv,db=errors(match)
        if not (dv<.01 and db<.2): raise ValueError((match[2],dv,db,b,match[1]))
        worstV=max(worstV,dv)
        worstB=max(worstB,db)
        expected.remove(match)
        n+=1
        solids.Next()
    if expected: raise ValueError('Missing solids')
    return dict(step_sha256=hashlib.sha256(step.read_bytes()).hexdigest(),valid_solids=n,
                max_volume_error_mm3=worstV,max_bbox_delta_vs_mesh_mm=worstB)

if __name__=='__main__':
    path=Path(sys.argv[1])
    s=json.dumps(check(path),indent=2)
    print(s)
    if '--write' in sys.argv:
        (path/'step-check.json').write_text(s,encoding='utf8')
