"""Independent vehicle sweep checks. Requires cadquery-ocp-novtk. No CAD session."""
import math,hashlib,json,sys
from pathlib import Path
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
from OCP.TopExp import TopExp_Explorer
from OCP.TopAbs import TopAbs_SOLID
from OCP.TopAbs import TopAbs_FACE
from OCP.BRepAdaptor import BRepAdaptor_Surface
from OCP.GeomAbs import GeomAbs_Cylinder
from OCP.TopoDS import TopoDS
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.BRepBndLib import BRepBndLib
from OCP.Bnd import Bnd_Box
from OCP.GProp import GProp_GProps
from OCP.BRepGProp import BRepGProp
from OCP.BRepAlgoAPI import BRepAlgoAPI_Common
from OCP.BRepExtrema import BRepExtrema_DistShapeShape
from OCP.BRepBuilderAPI import BRepBuilderAPI_Transform
from OCP.gp import gp_Pnt,gp_Vec,gp_Ax1,gp_Dir,gp_Trsf

def need(ok,msg):
    if not ok:raise ValueError(msg)

def volume(obj):
    v=GProp_GProps()
    BRepGProp.VolumeProperties_s(obj,v)
    return abs(v.Mass())

def bounds(obj):
    b=Bnd_Box()
    BRepBndLib.AddOptimal_s(obj,b,False,False)
    return b.CornerMin().Coord()+b.CornerMax().Coord()

def identify(path,data):
    reader=STEPControl_Reader()
    need(reader.ReadFile(str(path.resolve()))==IFSelect_RetDone and reader.TransferRoots()==1,'STEP read')
    scene=reader.OneShape()
    it=TopExp_Explorer(scene,TopAbs_SOLID)
    parts={}
    for i in data['poses']:
        t=i['pose']
        src=data['parts'][i['key']]
        a=src['mesh']
        b=[op(a[k]*t[j]+a[k+1]*t[j+3]+a[k+2]*t[j+6] for k in range(0,len(a),3))+1000*t[j+9] for op in (min,max) for j in range(3)]
        parts[i['instance']]=(src['volume_mm3'],b,i['key'])
    need(len(parts)==(60 if 'D_Belt' in data['parts'] else 53 if 'G_Hood' in data['parts'] else 50)==len(data['poses']),'Unexpected instance count')
    matched={}
    worst=[0,0]
    while it.More():
        solid=TopoDS.Solid(it.Current())
        need(BRepCheck_Analyzer(solid).IsValid(),'Invalid STEP body')
        v,b=volume(solid),bounds(solid)
        def diff(name):
            ev,eb,_=parts[name]
            return abs(v-ev),max(abs(x-y) for x,y in zip(b,eb))
        name=min(parts,key=lambda n:sum(diff(n)))
        delta=diff(name)
        need(delta[0]<.01 and delta[1]<.2,'Mismatched '+name+' '+str(delta))
        worst=list(map(max,delta,worst))
        matched[name]=(parts.pop(name)[2],solid,b)
        it.Next()
    need(not parts,'Missing solids')
    return matched,worst

def move(s,tr):
    return BRepBuilderAPI_Transform(s,tr,False).Shape()

def tip(s,yaw,tilt):
    a,b=gp_Trsf(),gp_Trsf()
    a.SetRotation(gp_Ax1(gp_Pnt(0,0,116),gp_Dir(1,0,0)),math.radians(tilt))
    b.SetRotation(gp_Ax1(gp_Pnt(0,0,0),gp_Dir(0,0,1)),math.radians(yaw))
    return move(move(s,a),b)

def pad_check(s):
    lo=bounds(s)
    need(max(abs(a-b) for a,b in zip(lo,[-80,-80,-6.35,80,80,0]))<.0001,'Pad bounds')
    it=TopExp_Explorer(s,TopAbs_FACE)
    arcs={}
    while it.More():
        face=TopoDS.Face(it.Current())
        adaptor=BRepAdaptor_Surface(face)
        if adaptor.GetType()==GeomAbs_Cylinder:
            cyl=adaptor.Cylinder()
            need(abs(abs(cyl.Axis().Direction().Z())-1)<1e-7,'Inclined surface')
            bb=bounds(face)
            need(abs(bb[2]+6.35)+abs(bb[5])<.0001,'Non-through face')
            key=tuple(round(t,5) for t in (cyl.Location().X(),cyl.Location().Y(),cyl.Radius()))
            arcs[key]=arcs.get(key,0)+adaptor.LastUParameter()-adaptor.FirstUParameter()
        it.Next()
    holes=[(x,y,3.3) for x in (-60,60) for y in (-60,60)]
    corners=[(x,y,10) for x in (-70,70) for y in (-70,70)]
    need(set(arcs)==set(holes+corners),'Pad profile changed')
    for h,angle in arcs.items():need(abs(angle-(2*math.pi if h in holes else math.pi/2))<1e-6,'Unexpected arc')
    need(abs(volume(s)-(160**2-(4-math.pi)*100-4*math.pi*3.3**2)*6.35)<.001,'Pad volume')
    return dict(width_mm=160,depth_mm=160,thickness_mm=6.35,radius_mm=10,
        holes_mm=[[x+80,y+80,2*r] for x,y,r in holes],volume_mm3=volume(s))

def check(root):
    read=lambda k:json.loads((root/k).read_text(encoding='utf8'))
    r=read('inspection.json')
    spec=r['spec']
    need(spec['profile']=='vehicle_sweep' and (root/'build.log').read_text().strip().endswith('Verified'),'Incomplete build')
    step=root/'FRC_VehicleSweep.STEP'
    parts,worst=identify(step,read('geometry.json'))
    def subset(key):
        return [(n,s,b) for n,(k,s,b) in parts.items() if k==key]
    (_,post,box),=subset('V_Mast')
    (_,pad,_),=subset('V_Pad')
    pad_info=pad_check(pad)
    (_,_,battery),=subset('BatteryEnvelope')
    # Independent conservative envelopes from actual STEP bounds in the neutral position.
    moving={n:v for n,v in parts.items() if 'P_Pitch-' in n}
    frame={n:v for n,v in parts.items() if 'V_Chassis-' in n}
    need(len(moving)==4 and len(frame)==(37 if spec.get('transmission') else 30 if spec.get('guard') else 27),'Unexpected groups')
    def maxabs(b,i,origin=0):
        return max(abs(b[i]-origin),abs(b[i+3]-origin))
    reach=max(math.hypot(maxabs(b,0),maxabs(b,1),maxabs(b,2,116)) for _,_,b in moving.values())
    # For y>=0 the most negative sine is sin(-15); for y<0 use sin(30).
    floor=min(116+min(0,b[1]*.5,-b[4]*math.sin(math.pi/12))-maxabs(b,2,116) for _,_,b in moving.values())
    mast_min=math.hypot((box[0]+box[3])/2,(box[1]+box[4])/2)-(box[3]-box[0])/2-reach
    frame_max=max(b[5] for _,_,b in frame.values())
    need(abs(frame_max-battery[5])<.001,'Unexpected high chassis feature')
    need(mast_min>0 and floor>frame_max,'Insufficient clearance')
    need(abs(mast_min-spec['mast_radial_bound_mm'])<.0001 and abs(floor-frame_max-spec['arm_to_battery_vertical_bound_mm'])<.0001,'Motion envelope changed')
    # Test the same displaced physical STEP mast at both endpoints and midpoint.
    tr=gp_Trsf()
    tr.SetTranslation(gp_Vec(0,58-spec['mast_y_mm'],0))
    test=move(post,tr)
    def measure(t,mast):
        out=[]
        for name,(_,s,_) in moving.items():
            obj=tip(s,30+30*t,15*t)
            distance=BRepExtrema_DistShapeShape(obj,mast)
            need(distance.IsDone(),'Distance failed')
            d=distance.Value()
            shared=0
            if d<1e-5:
                op=BRepAlgoAPI_Common(obj,mast)
                need(op.IsDone(),'Intersection failed')
                shared=volume(op.Shape())
            out.append(dict(component=name,clearance_mm=d,overlap_mm3=shared))
        return dict(t=t,closest=min(out,key=lambda p:p['clearance_mm']),hits=[p for p in out if p['overlap_mm3']>1e-5])
    before=[measure(t,test) for t in (0,.5,1)]
    after=[measure(t,post) for t in (0,.5,1)]
    need([len(q['hits']) for q in before]==[0,1,0] and all(not q['hits'] for q in after),'Unexpected control')
    hit=before[1]['hits'][0]
    ref=r['samples'][1]['interferences'][0]
    need(hit['component'] in ref['components'] and abs(hit['overlap_mm3']-ref['volume_mm3'])<.01,'Solver disagreement')
    # Bracket both boundaries of the identified central collision, without claiming uniqueness.
    def boundary(a,b):
        for _ in range(10):
            mid=(a+b)/2
            if measure(mid,test)['hits']:b=mid
            else:a=mid
        return sorted([a,b])
    return dict(step_sha256=hashlib.sha256(step.read_bytes()).hexdigest(),valid_solids=len(parts),pad=pad_info,
        native_pad_sha256=hashlib.sha256((root/'V_Pad.SLDPRT').read_bytes()).hexdigest(),
        native_assembly_sha256=hashlib.sha256((root/'FRC_VehicleSweep.SLDASM').read_bytes()).hexdigest(),
        geometry_sha256=hashlib.sha256((root/'geometry.json').read_bytes()).hexdigest(),
        worst_volume_delta_mm3=worst[0],worst_mesh_bbox_delta_mm=worst[1],
        tested_pitch_members=len(moving),chassis_members=len(frame),pitch_to_chassis_vertical_bound_mm=floor-frame_max,
        pitch_to_mast_radial_bound_mm=mast_min,control=before,relocated=after,
        central_contact_t_brackets=[boundary(0,.5),boundary(1,.5)],volume_threshold_mm3=1e-5)
if __name__=='__main__':
    root=Path(sys.argv[1])
    txt=json.dumps(check(root),indent=2)
    print(txt)
    if '--write' in sys.argv:
        with (root/'sweep-check.json').open('x',encoding='utf8') as f:f.write(txt)
