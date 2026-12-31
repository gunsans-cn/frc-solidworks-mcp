"""Check the two-roller retrofit using a verified vehicle STEP, without changing native files."""
from pathlib import Path
from math import pi,sqrt,cos,sin,dist as distance
import json,csv,sys,runpy,subprocess,hashlib
from OCP.gp import gp_Pnt,gp_Dir,gp_Ax2,gp_Vec,gp_Trsf
from OCP.BRepPrimAPI import BRepPrimAPI_MakeCylinder,BRepPrimAPI_MakeBox,BRepPrimAPI_MakePrism
from OCP.BRepBuilderAPI import BRepBuilderAPI_MakePolygon,BRepBuilderAPI_MakeFace
from OCP.BRepAlgoAPI import BRepAlgoAPI_Fuse,BRepAlgoAPI_Cut
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.STEPControl import STEPControl_Writer,STEPControl_AsIs,STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
guard=runpy.run_path(str(Path(__file__).with_name('check-guard.py')))
globals().update({name:guard[name] for name in ('read','sha','bounds','dist','overlap','volume','walk','move','need','identify',
    'TopAbs_FACE','TopAbs_SOLID','TopoDS','BRepAdaptor_Surface','GeomAbs_Plane')})

def combine(a,b,cut=False):
    op=(BRepAlgoAPI_Cut if cut else BRepAlgoAPI_Fuse)(a,b)
    need(op.IsDone(),'Boolean failure')
    result=op.Shape()
    need(BRepCheck_Analyzer(result).IsValid(),'Invalid solid')
    return result

def cylinder(x,y,z,r,length):
    return BRepPrimAPI_MakeCylinder(gp_Ax2(gp_Pnt(x,y,z),gp_Dir(0,1,0)),r,length).Shape()

def capsule(x,y,z,r,center,span):
    s=BRepPrimAPI_MakeBox(gp_Pnt(x,y,z-r),center,span,2*r).Shape()
    for t in [x,x+center]:s=combine(s,cylinder(t,y,z,r,span))
    return s

def bore(x,y,z,af,span):
    line=BRepBuilderAPI_MakePolygon()
    for i in range(6):line.Add(gp_Pnt(x+af*cos(i*pi/3)/sqrt(3),y-1,z+af*sin(i*pi/3)/sqrt(3)))
    line.Close()
    return BRepPrimAPI_MakePrism(BRepBuilderAPI_MakeFace(line.Wire()).Face(),gp_Vec(0,span+2,0)).Shape()

def longer(shaft,length):
    bb=bounds(shaft)
    face,=[f for f in walk(shaft,TopAbs_FACE,TopoDS.Face) if abs(bounds(f)[1]-bb[4])+abs(bounds(f)[4]-bb[4])<1e-5]
    extra=BRepPrimAPI_MakePrism(face,gp_Vec(0,length,0)).Shape()
    result=combine(shaft,extra)
    need(abs(volume(result)-volume(shaft)*(1+length/(bb[4]-bb[1])))<.001,'Shaft extension volume')
    return result

def save_step(path,items):
    writer=STEPControl_Writer()
    for a in items:need(writer.Transfer(a,STEPControl_AsIs)==IFSelect_RetDone,'STEP transfer')
    need(writer.Write(str(path.resolve()))==IFSelect_RetDone,'STEP write')
    reader=STEPControl_Reader()
    need(reader.ReadFile(str(path.resolve()))==IFSelect_RetDone and reader.TransferRoots()>0,'STEP readback')
    solids=list(walk(reader.OneShape(),TopAbs_SOLID,TopoDS.Solid))
    need(len(solids)==len(items) and all(BRepCheck_Analyzer(s).IsValid() for s in solids),'Readback solid count')
    pool=list(items)
    for s in solids:
        ref=min(pool,key=lambda a:distance(bounds(s),bounds(a)))
        need(distance(bounds(s),bounds(ref))<.0001 and abs(volume(s)-volume(ref))<.01,'Readback delta')
        pool.remove(ref)

def query(exe,args):
    payload=dict(jsonrpc='2.0',id=1,method='tools/call',params=dict(name='sw_frc_belt_select',arguments=args))
    result=subprocess.run([str(exe.resolve())],input=json.dumps(payload)+'\n',text=True,encoding='utf8',
        capture_output=True,timeout=20,check=True)
    reply=json.loads(result.stdout)['result']
    need(not reply['isError'],'Belt selection failed')
    return json.loads(reply['content'][0]['text'])

def check(folder,exe,out):
    runpy.run_path(str(Path(__file__).with_name('check-drawings.py')))['check'](folder)
    meta=read(folder/'drawings.json')
    geometry=read(folder/'geometry.json')
    need(sha(folder/'geometry.json')==read(folder/'sweep-check.json')['geometry_sha256'],'Geometry changed')
    parts,_=identify(folder/'FRC_VehicleSweep.STEP',geometry)
    shafts=sorted([(n,s,b) for n,(k,s,b) in parts.items() if k=='Shaft'],key=lambda q:q[2][0])
    bearings=[(n,s,b) for n,(k,s,b) in parts.items() if k=='G_REV1916']
    need(len(bearings)==4 and len(shafts)==2,'Expected roller layout')
    def mid(box,i):return (box[i]+box[i+3])/2
    axes=[(mid(b,0),mid(b,2)) for _,_,b in shafts]
    x,z=axes[0]
    c=axes[1][0]-x
    need(abs(axes[1][1]-z)<1e-6 and abs(c-115)<1e-5,'Unknown axis layout')
    tip=shafts[0][2][4]
    y=max(b[4] for _,_,b in bearings)
    for (u,v),(_,s,b) in zip(axes,shafts):
        need(abs(b[4]-tip)<1e-6 and abs(b[4]-b[1]-480)<1e-6,'Shaft layout')
        seat,=[a for _,a,q in bearings if abs(mid(q,0)-u)+abs(mid(q,2)-v)+abs(q[4]-y)<1e-6]
        need(abs(dist(s,seat)-.025)<1e-5,'Seat changed')
        # Check that clocking matches the nominal across-flats datum.
        need(abs(overlap(s,bore(u,b[1],v,12.7,480))-volume(s))<.001,'Hex profile exceeds nominal bore')
    gap=.5;reserve=3.;extra=10.;back=3.
    old=tip-y
    args=dict(driver_teeth=24,driven_teeth=24,shaft_profile='rounded_hex',shaft_nominal_mm=12.7,belt_width_mm=9,
        center_mm=round(c,6),driver_end_mm=old,driven_end_mm=old,spacer_mm=gap,retainer_mm=reserve,flange_space_mm=42)
    baseline=query(exe,args)
    candidate=query(exe,dict(args,driver_end_mm=old+extra,driven_end_mm=old+extra))
    belt,=candidate['belts']
    need(belt['sku']=='350-5M-9' and abs(belt['center_mm']-c)<1e-6,'Belt mismatch')
    for side in ('driver','driven'):
        rejected,=[r for r in baseline[side]['rejected'] if r['part']['sku']=='am-4625']
        pick,=[r for r in candidate[side]['review'] if r['part']['sku']=='am-4625']
        need('shaft_end' in rejected['reasons'] and pick['missing']==['rounded_corner_fit'],'Unexpected selector result')
    pulley=pick['part']
    width=pulley['overall_mm'];flange=pulley['flange_od_mm']/2
    pitch=24*5/(2*pi);outer=max(flange,pitch+back)
    seat_y=y+gap
    travel=tip+extra-seat_y+2
    # Exact set swept by a translating conservative capsule. Matching shafts are
    # checked separately against the bore, and are not forbidden space.
    sweep=capsule(x,seat_y,z,outer,c,width+travel)
    def screen(s):
        bb=bounds(s)
        rows=[]
        for n,(k,body,b) in parts.items():
            if k=='Shaft':continue
            lower=sqrt(sum(max(0,bb[j]-b[j+3],b[j]-bb[j+3])**2 for j in range(3)))
            if lower>10:
                rows.append(dict(component=n,aabb_lower_mm=lower));continue
            g=dist(s,body)
            rows.append(dict(component=n,gap_mm=g,common_mm3=overlap(s,body) if g<.00001 else 0))
        need(len(rows)==51,'Coverage mismatch')
        return rows
    checks=screen(sweep)
    need(all(r.get('common_mm3',0)<.00001 and r.get('gap_mm',11)>0 for r in checks),'Service obstruction')
    closest=min((r for r in checks if 'gap_mm' in r),key=lambda r:r['gap_mm'])
    need(abs(closest['gap_mm']-gap)<.00001,'Unexpected separation')
    tr=gp_Trsf();tr.SetTranslation(gp_Vec(0,-1,0))
    hits=[r for r in screen(move(sweep,tr)) if r.get('common_mm3',0)>.00001]
    need(len(hits)==2 and all('G_REV1916' in r['component'] for r in hits),'Missing overlap control')
    extended=[longer(s,extra) for _,s,_ in shafts]
    # Illustrative flanges and smooth belt. No tooth or vendor CAD representation.
    flanget=1
    layout=[]
    for u,v in axes:
        disk=cylinder(u,seat_y,v,37.084/2,width)
        for station in (0,width-flanget):disk=combine(disk,cylinder(u,seat_y+station,v,flange,flanget))
        layout.append(combine(disk,bore(u,seat_y,v,12.7,width),True))
    by=seat_y+(width-9)/2
    band=combine(capsule(x,by,z,pitch+back,c,9),capsule(x,by-1,z,pitch,c,11),True)
    for disk,shaft in zip(layout,extended):
        need(overlap(disk,shaft)<.0001 and overlap(disk,band)<.0001,'Nominal fit failed')
    out.mkdir(exist_ok=False)
    save_step(out/'Drive-review.STEP',extended+layout+[band])
    save_step(out/'Service-envelope.STEP',[sweep])
    report=dict(revision=meta['revision'],step_sha256=meta['step_sha256'],pulley=pulley,belt=belt,
        belt_source=candidate['drawing'],shaft_projection_mm=old,shaft_candidate_projection_mm=old+extra,
        shaft_length_mm=480,candidate_length_mm=480+extra,axial_margin_mm=rejected['axial_margin_mm'],
        candidate_margin_mm=pick['axial_margin_mm'],spacer_mm=gap,reserve_mm=reserve,
        belt_outward_allowance_mm=back,flange_visual_thickness_mm=flanget,
        travel_y_mm=travel,travel_axis='+Y',closest=closest,negative_control_shift_mm=-1,
        negative_control_hits=hits,checked_obstacles=checks,
        files={p.name:sha(p) for p in out.glob('*.STEP')},order_ready=False,
        scope='Neutral vehicle only. Service envelope assumes pulleys and belt slide together, external fasteners removed. Bore fit, retention, tooth phase, belt thickness, tension and loads unresolved.')
    (out/'drive.json').write_text(json.dumps(report,indent=2),encoding='utf8')
    with (out/'Candidates.csv').open('w',encoding='utf-8-sig',newline='') as f:
        writer=csv.writer(f)
        writer.writerow(['来源模型','厂商','候选料号','件数','状态','来源'])
        writer.writerow([meta['revision'],'AndyMark',pulley['sku'],2,'原轴太短，改长方案仍需核实轴孔配合、库存和锁紧',pulley['source']])
        writer.writerow([meta['revision'],'SWYFT',belt['sku'],1,'只验证节线，未确定安装预紧和载荷',candidate['drawing']])
    print(meta['revision'],'old projection',old,'change',extra,'new margin',pick['axial_margin_mm'],'sweep',travel,'closest',closest)

if __name__=='__main__':check(*map(Path,sys.argv[1:]))
