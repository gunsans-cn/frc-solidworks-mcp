"""Read FRC detail STEP files with Open CASCADE and compare with SOLIDWORKS measurements.
Usage: python check-step.py /path/to/part-folder [more-folders ...] [--write]
Requires cadquery-ocp-novtk. No CAD application or network connection is used.
"""
import argparse, hashlib, json, math
from pathlib import Path
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
from OCP.TopExp import TopExp_Explorer
from OCP.TopAbs import TopAbs_SOLID, TopAbs_FACE, TopAbs_VERTEX
from OCP.TopoDS import TopoDS
from OCP.GeomAbs import GeomAbs_Cylinder, GeomAbs_Plane, GeomAbs_Cone
from OCP.BRep import BRep_Tool
from OCP.BRepAdaptor import BRepAdaptor_Surface
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.GProp import GProp_GProps
from OCP.BRepGProp import BRepGProp
from OCP.BRepBndLib import BRepBndLib
from OCP.Bnd import Bnd_Box

TOL = 0.0001  # mm, nominal file comparison only
def require(ok,msg):
    if not ok:
        raise ValueError(msg)

def items(shape,kind,cast):
    it=TopExp_Explorer(shape,kind)
    while it.More():
        yield cast(it.Current())
        it.Next()

def delta(a,b):
    return max(abs(x-y) for x,y in zip(a,b,strict=True))

def check(path):
    spec_file=path/'inspection.json'
    report=json.loads(spec_file.read_text(encoding='utf8'))
    ref=report['tests'][0]
    spec=report['spec']
    step,=path.glob('*.STEP')
    reader=STEPControl_Reader()
    require(reader.ReadFile(str(step.resolve()))==IFSelect_RetDone,'Cannot load STEP')
    require(reader.TransferRoots()==1,'Unexpected root count')
    part=reader.OneShape()
    require(not part.IsNull() and BRepCheck_Analyzer(part).IsValid(),'Invalid STEP geometry')
    solid,=items(part,TopAbs_SOLID,TopoDS.Solid)
    props=GProp_GProps()
    BRepGProp.VolumeProperties_s(solid,props)
    vol=props.Mass()
    err=abs(vol-ref['volume_mm3'])
    require(err<0.01,'Volume mismatch')
    box=Bnd_Box()
    BRepBndLib.AddOptimal_s(solid,box,False,False)
    bounds=(*box.CornerMin().Coord(),*box.CornerMax().Coord())
    size=[bounds[i+3]-bounds[i] for i in range(3)]
    require(delta(size,[ref['width_mm'],ref['height_mm'],ref['total_depth_mm']])<TOL,'Envelope mismatch')
    rows=ref['cylinders']
    coords=[(r['x_mm'],r['y_mm'],r['diameter_mm'],r['z_min_mm'],r['z_max_mm']) for r in rows]
    coverage=[0.0]*len(rows)
    max_delta=0
    cones={}
    flats=[]
    faces=list(items(solid,TopAbs_FACE,TopoDS.Face))
    cylinder_patches=0
    for face in faces:
        surf=BRepAdaptor_Surface(face)
        kind=surf.GetType()
        if kind==GeomAbs_Plane:
            plane=surf.Plane()
            n=plane.Axis().Direction()
            p=plane.Location()
            if spec['profile']=='hex_hub' and abs(n.Z())<1e-6:
                flats.append(2*abs(p.X()*n.X()+p.Y()*n.Y()))
            continue
        zs=[BRep_Tool.Pnt_s(v).Z() for v in items(face,TopAbs_VERTEX,TopoDS.Vertex)]
        z0,z1=min(zs),max(zs)
        angle=surf.LastUParameter()-surf.FirstUParameter()
        if kind==GeomAbs_Cylinder:
            cylinder_patches+=1
            c=surf.Cylinder()
            require(abs(abs(c.Axis().Direction().Z())-1)<1e-8,'Non-axial cylinder')
            meas=(c.Location().X(),c.Location().Y(),c.Radius()*2,z0,z1)
            candidates=[i for i,r in enumerate(coords) if delta(r,meas)<TOL]
            if len(candidates)>1 and spec['profile']=='corner_plate':
                # Four disconnected relief arcs lie on the same cylinder.
                require(len(candidates)==4 and all(rows[i]['feature']=='Relief' for i in candidates),'Ambiguous surfaces')
                mid=surf.Value((surf.FirstUParameter()+surf.LastUParameter())/2,(surf.FirstVParameter()+surf.LastVParameter())/2)
                x,y=mid.X(),mid.Y()
                idx=candidates[2*int(y>x)+int(max(x,y)>spec['axis_mm'][0])]
                error=delta(coords[idx],meas)
            elif len(candidates)>1 and spec['profile']=='envelope_plate':
                require(all(rows[i]['feature']=='TangentBlank' for i in candidates),'Ambiguous outer arc')
                mid=surf.Value((surf.FirstUParameter()+surf.LastUParameter())/2,(surf.FirstVParameter()+surf.LastVParameter())/2)
                angle_point=math.atan2(mid.Y()-meas[1],mid.X()-meas[0])
                arcs=[a for a in spec['arcs'] if math.hypot(spec['holes'][a['hole']]['center']['x']-meas[0],spec['holes'][a['hole']]['center']['y']-meas[1])<TOL]
                idx,=[k for k,a in zip(candidates,arcs,strict=True) if (angle_point-a['angle_rad'])%math.tau < a['sweep_rad']]
                error=delta(coords[idx],meas)
            else:
                error,idx=min((delta(r,meas),i) for i,r in enumerate(coords))
            require(error<TOL,'Unexpected cylindrical surface '+str(meas))
            max_delta=max(max_delta,error)
            coverage[idx]+=angle
        elif kind==GeomAbs_Cone:
            c=surf.Cone()
            require(abs(abs(c.SemiAngle())-math.pi/4)<1e-6,'Chamfer angle')
            require(abs(abs(c.Axis().Direction().Z())-1)<1e-8,'Non-axial chamfer')
            key=tuple(round(x,5) for x in (c.Location().X(),c.Location().Y(),z0,z1))
            cones[key]=cones.get(key,0)+angle
        else:
            raise ValueError('Unexpected STEP surface '+str(kind))
    ext={}
    if spec['profile']=='envelope_plate':
        for arc in spec['arcs']:
            pt=spec['holes'][arc['hole']]['center']
            ext.setdefault((round(pt['x'],5),round(pt['y'],5)),[]).append(arc['sweep_rad'])
    for r,a in zip(rows,coverage):
        if r['feature']=='TangentBlank':
            expected=ext[(round(r['x_mm'],5),round(r['y_mm'],5))].pop(0)
            require(abs(a-expected)<1e-5,'Exterior arc sweep')
        elif r['feature'] in ('WindowRadius','TangentBlend','Relief','PocketFillets','WindowBlends'):
            require(0<a<math.pi,'Window fillet missing or split incorrectly')
        elif r['feature']=='SwingClearance':
            c=spec['axis_mm'][0]
            dy=c-spec['leg_width_mm']+spec['blend_radius_mm']
            expected=math.pi/2+2*math.acos(dy/(spec['clearance_radius_mm']+spec['blend_radius_mm']))
            require(abs(a-expected)<1e-5,'Main arc angle')
        else:
            target=math.pi/2 if r['feature'] in ('OuterRadius','EndRounds','Heel') else 2*math.pi
            require(abs(a-target)<1e-5,'Incomplete cylinder '+str(r))
    require(len(cones)==ref['conical_faces'] and all(abs(a-2*math.pi)<1e-5 for a in cones.values()),'Chamfer count/coverage')
    if spec['profile']=='hex_hub':
        require(len(flats)==6 and all(abs(f-spec['hex_af_mm'])<TOL for f in flats),'Hex flats')
        target=[.4,.5,.5]
    elif spec['profile']=='envelope_plate':
        target=[]
    elif spec['profile']=='corner_plate':
        target=[.3]*5
    else:
        target=[.35]*4
    if target:
        require(delta(sorted(k[3]-k[2] for k in cones),target)<TOL,'Chamfer sizes')
    return dict(file=step.name,step_sha256=hashlib.sha256(step.read_bytes()).hexdigest(),
                check='Open CASCADE STEP vs SOLIDWORKS',valid_solid_count=1,
                envelope_mm=size,volume_mm3=vol,absolute_volume_difference_mm3=err,
                native_faces=ref['faces'],step_faces=len(faces),cylinder_patches=cylinder_patches,
                matched_cylinders=len(rows),max_cylinder_difference_mm=max_delta,
                chamfers_45deg=len(cones),hex_flat_checks_mm=flats,
                result='PASS')

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folders',nargs='+',type=Path)
    parser.add_argument('--write',action='store_true',help='Create step-check.json in each folder without overwriting')
    args=parser.parse_args()
    for path in args.folders:
        record=check(path)
        print(json.dumps(record))
        if args.write:
            with (path/'step-check.json').open('x',encoding='utf8') as out:
                json.dump(record,out,indent=2)
                out.write('\n')
