"""Reconcile native roller station with the reference vehicle and service path."""
import sys,json,runpy,math,itertools
from pathlib import Path
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
from OCP.gp import gp_Trsf
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.BRepMesh import BRepMesh_IncrementalMesh
from OCP.BRep import BRep_Tool
from OCP.TopLoc import TopLoc_Location
from OCP.TopAbs import TopAbs_REVERSED
m=runpy.run_path(str(Path(__file__).with_name('check-drive.py')))
globals().update({k:m[k] for k in ('read','sha','need','walk','TopoDS','TopAbs_SOLID','TopAbs_FACE','move','identify',
                                      'bounds','volume','overlap','dist','save_step')})

def solids(p):
    r=STEPControl_Reader()
    need(r.ReadFile(str(p.resolve()))==IFSelect_RetDone and r.TransferRoots()>0,'STEP read')
    ss=list(walk(r.OneShape(),TopAbs_SOLID,TopoDS.Solid))
    need(all(BRepCheck_Analyzer(s).IsValid() for s in ss),'Solid validity')
    return ss

def mesh(s):
    BRepMesh_IncrementalMesh(s,.12,False,.22,True)
    coords=[]
    for f in walk(s,TopAbs_FACE,TopoDS.Face):
        loc=TopLoc_Location()
        tri=BRep_Tool.Triangulation_s(f,loc)
        need(tri is not None,'Triangulate')
        pts=[tuple(round(x,4) for x in tri.Node(i).Transformed(loc.Transformation()).Coord()) for i in range(1,tri.NbNodes()+1)]
        for i in range(1,tri.NbTriangles()+1):
            ids=tri.Triangle(i).Get()
            for j in (ids[::-1] if f.Orientation()==TopAbs_REVERSED else ids):coords.extend(pts[j-1])
    return coords

def separation(boxes,replacement,center):
    # All distances in vehicle coordinates, mm. Rotation about global Z preserves height.
    floor={}
    for n,b in boxes.items():
        if 'P_Yaw-' in n:floor[n]=b[2]
        if 'P_Pitch-' in n:
            # z' = 116 + y*sin(theta) + (z-116)*cos(theta)
            floor[n]=116+min(0,b[1]*.5,-b[4]*math.sin(math.pi/12))-max(abs(b[2]-116),abs(b[5]-116))
    need(len(floor)==13,'Unexpected yaw and pitch inventory')
    tops={}
    for n in replacement:
        b=boxes[n]
        if n.split('/')[-1].startswith('D_Belt'):
            tops[n]=b[5]
        else:
            x,_,z=min(center,key=lambda v:abs(v[0]-(b[0]+b[3])/2))
            need(abs(b[0]+b[3]-2*x)+abs(b[2]+b[5]-2*z)<1e-4,'Shaft registration')
            tops[n]=z+max(math.hypot(u-x,v-z) for u in (b[0],b[3]) for v in (b[2],b[5]))
    pairs=[dict(drive=k,moving=n,vertical_lower_mm=h-t) for k,t in tops.items() for n,h in floor.items()]
    closest=min(pairs,key=lambda q:q['vertical_lower_mm'])
    need(len(pairs)==117 and closest['vertical_lower_mm']>0,'No guaranteed separation')
    return dict(closest=closest,lower_bounds=pairs,drive_top_mm=tops,moving_floor_mm=floor,
        pitch_deg=[-15,30],pitch_axis_z_mm=116,yaw='about world Z, height invariant',
        rollers='arbitrary shaft phase, fixed belt envelope',scope='Only nine drive changes against thirteen moving parts. Rigid geometry.')

def verify(root,module,review,out):
    meta=read(module/'transmission.json')
    base=read(review/'drive.json')
    native=sorted(list(module.glob('*.SLDPRT'))+[module/'FRC_RollerDrive.SLDASM'])
    need(len(native)==10 and (module/'build.log').read_text().strip().endswith('Verified'),'Incomplete module')
    need(base['revision']==read(root/'drawings.json')['revision'] and base['order_ready'] is False
         and abs(base['travel_y_mm']-18.5625)<1e-6 and abs(base['candidate_margin_mm']-.8625)<1e-6
         and abs(base['closest']['gap_mm']-.5)<1e-6 and len(base['negative_control_hits'])==2
         and len(base['checked_obstacles'])==51 and set(base['files'])=={'Service-envelope.STEP','Drive-review.STEP'},
         'Expected verified ten mm retrofit')
    need(sha(root/'FRC_VehicleSweep.STEP')==base['step_sha256'] and
         sha(module/'FRC_RollerDrive.STEP')==meta['step_sha256'],'Step fingerprint')
    need(all(sha(review/n)==h for n,h in base['files'].items()),'Altered candidate')
    need(meta['parameters']['shaft_length_mm']==base['candidate_length_mm'] and meta['mates']==29 and meta['parts']==20,'Wrong drive variant')
    need(len(meta['samples'])==5,'Motion coverage')
    for row,angle in zip(meta['samples'],(.35,1.1,.25,-.65,0)):
        need(row['angle_rad']==angle and row['clashes']==0 and len(row['members'])==10 and
            len(set(i['name'] for i in row['members']))==10 and all(abs(i['angle_rad']-angle)<1e-5 for i in row['members']),'Drive motion')
    need(sha(root/'geometry.json')==read(root/'sweep-check.json')['geometry_sha256'],'Changed poses')
    parts,_=identify(root/'FRC_VehicleSweep.STEP',read(root/'geometry.json'))
    station=solids(module/'FRC_RollerDrive.STEP')
    need(len(station)==20,'Station inventory')
    src=solids(review/'Drive-review.STEP')
    sweep,=solids(review/'Service-envelope.STEP')
    center=sorted([((b[0]+b[3])/2,b[4],(b[2]+b[5])/2) for k,s,b in parts.values() if k=='Shaft'])
    x,y,z=center[0]
    tr=gp_Trsf()
    tr.SetValues(1,0,0,x,0,0,-1,y-8.65,0,1,0,z)
    pool=[move(a,tr) for a in station]
    fixed={};replacement={}
    same={'G_Panel','G_Hood','G_Tie','G_REV1916','Roller'}
    def pop(target):
        b=bounds(target)
        best=min(pool,key=lambda a:math.dist(bounds(a),b))
        need(math.dist(bounds(best),b)<.0001 and abs(volume(best)-volume(target))<.01,'Position or volume mismatch')
        pool.remove(best)
        return best
    for n,(k,a,b) in parts.items():
        if k in same:fixed[n]=pop(a)
        elif k!='Shaft':fixed[n]=a
    for i,a in enumerate(sorted(src,key=lambda a:bounds(a)[0])):
        b=bounds(a)
        k='D_Shaft' if b[4]-b[1]>400 else 'D_Belt' if b[3]-b[0]>100 else 'unit'
        if k!='unit':replacement[k+'-'+str(i)]=pop(a)
        else:
            items=[s for s in pool if abs(bounds(s)[0]+bounds(s)[3]-b[0]-b[3])<1e-6 and bounds(s)[4]-bounds(s)[1]<13]
            need(len(items)==3 and abs(sum(volume(s) for s in items)-volume(a))<.01,'Pulley stack volume')
            for j,s in enumerate(items):
                need(abs(overlap(s,a)-volume(s))<.001,'Stack envelope')
                prefix='D_Flange' if bounds(s)[4]-bounds(s)[1]<2 else 'D_Pulley'
                replacement[prefix+'-'+str(i)+'-'+str(j)]=s
                pool.remove(s)
    need(not pool and len(replacement)==9 and len(fixed)==51,'Vehicle inventory')
    for n,s in replacement.items():
        if not n.startswith('D_Shaft'):need(abs(overlap(s,sweep)-volume(s))<.01,'Outside removal sweep')
    pairs=[];collisions=[];detailed=0;checks=0
    allparts={**fixed,**replacement}
    boxes={n:bounds(a) for n,a in allparts.items()}
    for n,t in itertools.combinations(allparts,2):
        if n not in replacement and t not in replacement:continue
        checks+=1
        b,q=boxes[n],boxes[t]
        if any(b[j]>q[j+3]+1e-5 or q[j]>b[j+3]+1e-5 for j in range(3)):continue
        detailed+=1
        shared=overlap(allparts[n],allparts[t])
        pairs.append([n,t,shared])
        if shared>.0001:collisions.append([n,t,shared])
    need(checks==495 and not collisions,'Interference '+str(collisions))
    motion=separation(boxes,replacement,center)
    out.mkdir(exist_ok=False)
    step=out/'Vehicle-drive-review.STEP'
    save_step(step,list(allparts.values()))
    info=dict(native_sha256={f.name:sha(f) for f in native},review_sha256=sha(review/'drive.json'),
        transmission_sha256=sha(module/'transmission.json'),revision=base['revision'],vehicle_sha256=base['step_sha256'],module_sha256=meta['step_sha256'],
        integrated_sha256=sha(step),valid_solids=len(allparts),total_pairs_changed=checks,exact_boolean_pairs=detailed,
        excluded_by_bounds=checks-detailed,clash_threshold_mm3=.0001,hits=collisions,exact_pairs_mm3=pairs,
        motion=motion,scope='495 solid checks at neutral only. Independent composite STEP, no native assembly links, simplified pulley and belt geometry.')
    keys={n:k for n,(k,_,_) in parts.items()}
    view(out,{n:(keys[n] if n in keys else n.split('-')[0],a) for n,a in allparts.items()},base,motion)
    info['view_sha256']=sha(out/'Drive.html')
    (out/'integration.json').write_text(json.dumps(info,indent=2),encoding='utf8')
    print('Verified',info['revision'],checks,'changed pairs, detailed',detailed,flush=True)
    return allparts,info


def view(out,parts,base,motion):
    poses=[]
    for name,(key,solid) in parts.items():
        poses.append(dict(instance=name,key=key,mesh=mesh(solid),pose=[1,0,0,0,1,0,0,0,1,0,0,0]))
    need(sum(p['key'].startswith('D_') for p in poses)==9,'Drive display')
    text=Path(__file__).with_name('vehicle-template.html').read_text(encoding='utf-8-sig')
    renderer=text[text.index('function render('):text.index('const $=id=>')]
    renderer=renderer.replace("['G_Panel','G_Hood'","['D_Belt','D_Pulley','D_Flange','D_Shaft','G_Panel','G_Hood'")
    renderer=renderer.replace('v=g.parts[k].mesh','v=item.mesh').replace('const col={','const col={D_Belt:[26,38,52],D_Pulley:[245,148,48],D_Flange:[223,108,14],D_Shaft:[180,196,208],')
    renderer=renderer.replace('scale=guide?', 'scale=zoom*(guide?').replace('h/745);','h/745));')
    renderer=renderer.replace('guide?-6.35','guide&&zoom>1?232:guide?-6.35')
    page=Path(__file__).with_name('drive-template.html').read_text(encoding='utf-8-sig')
    page=page.replace('standoff_mm:105','standoff_mm:'+str(float(base.get('standoff_mm',105))))
    page=page.replace('>10 mm</strong>', '>'+format(base['candidate_margin_mm']+9.1375,'.6g')+' mm</strong>')
    data=dict(poses=poses,gap=math.floor(motion['closest']['vertical_lower_mm']*100)/100,travel=round(base['travel_y_mm'],5),margin=round(base['candidate_margin_mm'],5))
    (out/'Drive.html').write_text(page.replace('__RENDER__',renderer).replace('__DATA__',json.dumps(data,separators=(',',':')).replace('<',r'\u003c')),encoding='utf8')

if __name__=='__main__':verify(*map(Path,sys.argv[1:]))

