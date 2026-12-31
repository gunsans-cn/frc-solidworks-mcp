"""Independent checks on a single integrated native vehicle export. No CAD connection."""
from pathlib import Path
from math import pi,sqrt,ceil,hypot,acos
import json,csv,runpy,sys,itertools
from collections import Counter,defaultdict
from OCP.gp import gp_Trsf,gp_Vec
lib=runpy.run_path(str(Path(__file__).with_name('check-transmission.py')))
view,separation=lib['view'],lib['separation']
m=lib['m']
globals().update({k:m[k] for k in ('need','read','sha','volume','bounds','overlap','dist','move','identify','bore','capsule','save_step','query')})

def shaft_dxf(path,shafts):
    # Section in the shaft's local XY plane. Six original circular segments remain.
    from math import cos,sin,tan
    import ezdxf
    r=6.85;d=6.35
    alpha=acos(d/r)
    arc=pi/3-2*alpha
    pts=[]
    for i in range(6):
        a=pi/6+i*pi/3
        for t,b in ((a-alpha,0),(a+alpha,tan(arc/4))):
            pts.append((r*cos(t),r*sin(t),b))
    doc=ezdxf.new('R2010',units=4)
    layer='SHAFT_END_PROFILE'
    doc.layers.add(layer,color=7)
    doc.modelspace().add_lwpolyline(pts,format='xyb',close=True,dxfattribs={'layer':layer})
    doc.saveas(path)
    doc=ezdxf.readfile(path)
    audit=doc.audit()
    need(doc.units==4 and not audit.errors and not audit.fixes,'Shaft DXF invalid')
    poly,=doc.modelspace()
    need(poly.closed and poly.dxf.layer==layer and len(poly)==12,'Shaft profile')
    flat=0;rounds=0
    for e in poly.virtual_entities():
        if e.dxftype()=='ARC':
            need(abs(e.dxf.radius-r)<1e-7 and e.dxf.center.magnitude<1e-7,'Altered corner')
            rounds+=1
        else:
            need(e.dxftype()=='LINE' and abs((e.dxf.start+e.dxf.end).magnitude-2*d)<1e-7,'Altered flat')
            flat+=1
    area=m['guard']['area'](poly.get_points('xyb'))
    need(flat==rounds==6 and all(abs(area*(bb[4]-bb[1])-volume(s))<.001 for _,s,bb in shafts),'Section versus STEP')
    return dict(flats=flat,arcs=rounds,area_mm2=area,flat_to_flat_mm=12.7,blank_diameter_mm=13.7)

def static_checks(parts):
    near=[]
    for a,b in itertools.combinations(parts,2):
        _,s,p=parts[a]
        _,t,q=parts[b]
        if any(p[j]>q[j+3]+1e-5 or q[j]>p[j+3]+1e-5 for j in range(3)):continue
        shared=overlap(s,t)
        need(abs(shared)<.0001,'Interference '+a+' / '+b+' '+str(shared))
        near.append([a,b,shared])
    return dict(total_pairs=len(parts)*(len(parts)-1)//2,exact_pairs_mm3=near,
                excluded_by_bounds=len(parts)*(len(parts)-1)//2-len(near),threshold_mm3=.0001)

def withdrawal(parts,drive,axes,length,seat,outer):
    x,tip,z=axes[0]
    c=axes[1][0]-x
    travel=tip-seat+2
    sweep=capsule(x,seat,z,outer,c,length+travel)
    for n in drive:
        k,s,_=parts[n]
        if k!='D_Shaft':need(abs(overlap(s,sweep)-volume(s))<.01,'Removal envelope misses '+n)
    def screen(body):
        box=bounds(body)
        rows=[]
        for n,(k,s,q) in parts.items():
            if n in drive:continue
            lower=sqrt(sum(max(0,box[j]-q[j+3],q[j]-box[j+3])**2 for j in range(3)))
            if lower>10:
                rows.append(dict(component=n,aabb_lower_mm=lower));continue
            gap=dist(body,s)
            rows.append(dict(component=n,gap_mm=gap,common_mm3=overlap(body,s) if gap<1e-5 else 0))
        return rows
    checks=screen(sweep)
    need(len(checks)==51 and all(r.get('gap_mm',11)>0 and r.get('common_mm3',0)<1e-5 for r in checks),'Service path blocked')
    closest=min((r for r in checks if 'gap_mm' in r),key=lambda r:r['gap_mm'])
    need(abs(closest['gap_mm']-.5)<1e-5,'Service clearance mismatch')
    tr=gp_Trsf();tr.SetTranslation(gp_Vec(0,-1,0))
    hits=[r for r in screen(move(sweep,tr)) if r.get('common_mm3',0)>1e-5]
    need(len(hits)==2 and all('G_REV1916' in q['component'] for q in hits),'Missed bearing controls')
    return sweep,dict(checked_obstacles=checks,travel_y_mm=travel,travel_axis='+Y',closest=closest,negative_control_shift_mm=-1,
        negative_control_hits=hits,scope='Slide pulleys and belt together after removing retainers. Nominal bore, no tools or cables.')

def purchase(parts,sku,pulley,belt,drawing,rev,folder):
    # Only known hardware instances can enter the purchasing worksheet.
    stock={'G_REV1916':(sku['vendor'],sku['sku'],sku['pack'],sku['source'],'已核厂商 STEP 安装外形，待查负载、公差及锁紧'),
           'D_Pulley':(pulley['vendor'],pulley['sku'],None,pulley['source'],'按整轮计，挡边已含，待查轴孔、供货、锁紧与包装'),
           'D_Belt':('SWYFT',belt['sku'],None,drawing,'仅核节线，待查预紧、载荷与包装')}
    grouped=defaultdict(list)
    for name,(k,s,b) in parts.items():
        if k in stock:grouped[stock[k][:2]].append((k,name))
    need(len(grouped)==3,'Unexpected purchase groups')
    with (folder/'Purchase.csv').open('x',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f)
        w.writerow(['模型版本','供应商','料号','需求件数','件每包','需购包数','组件实例','资料','待复核（禁止直接下单）'])
        for (vendor,key),members in sorted(grouped.items()):
            _,_,pack,source,note=stock[members[0][0]]
            w.writerow([rev,vendor,key,len(members),pack or '待确认',ceil(len(members)/pack) if pack else '待确认',
                        ' | '.join(sorted(n for k,n in members)),source,note])

def check(root,exe,out):
    meta=read(root/'drawings.json')
    spec=read(root/'inspection.json')['spec']
    p=spec['transmission']
    guards=read(root/'GuideReview/guard-check.json')
    audit=read(root/'sweep-check.json')
    step=root/'FRC_VehicleSweep.STEP'
    need(sha(step)==meta['step_sha256']==audit['step_sha256'] and guards['revision']==meta['revision']
         and sha(root/'geometry.json')==audit['geometry_sha256'],'Model revision')
    parts,_=identify(step,read(root/'geometry.json'))
    drive={n:s for n,(k,s,b) in parts.items() if k.startswith('D_')}
    need(len(parts)==60 and Counter(parts[n][0] for n in drive)==dict(D_Belt=1,D_Shaft=2,D_Pulley=2,D_Flange=4),'Drive inventory')
    def group(key):return [(n,s,b) for n,(k,s,b) in parts.items() if k==key]
    mid=lambda b,i:(b[i]+b[i+3])/2
    shafts=sorted(group('D_Shaft'),key=lambda a:a[2][0])
    axes=[(mid(b,0),b[4],mid(b,2)) for n,s,b in shafts]
    c=axes[1][0]-axes[0][0]
    need(abs(c-115)<1e-5 and abs(axes[0][1]-axes[1][1])+abs(axes[0][2]-axes[1][2])<1e-5,'Roller datums')
    ends=[];seats=[];actual=[]
    for (x,tip,z),(n,s,b) in zip(axes,shafts):
        length=b[4]-b[1]
        r=6.85;d=6.35
        area=pi*r*r-6*(r*r*acos(d/r)-d*sqrt(r*r-d*d))
        need(abs(length-p['shaft_length_mm'])<1e-5 and abs(volume(s)-length*area)<.01,'Shaft length or profile')
        need(abs(overlap(s,bore(x,b[1],z,12.7,length))-volume(s))<.001,'Shaft does not fit nominal hex')
        seat=max(q[4] for _,_,q in group('G_REV1916') if abs(mid(q,0)-x)<1e-5)
        wheel,=[q for _,_,q in group('D_Pulley') if abs(mid(q,0)-x)<1e-5]
        rims=sorted([q for _,_,q in group('D_Flange') if abs(mid(q,0)-x)<1e-5],key=lambda q:q[1])
        need(len(rims)==2 and abs(wheel[1]-seat-.5)+abs(wheel[4]-wheel[1]-12.7)<1e-5 and
             abs(rims[0][1]-wheel[1])+abs(rims[1][4]-wheel[4])<1e-5 and
             all(abs(q[3]-q[0]-41.402)<1e-5 and abs(q[4]-q[1]-1)<1e-5 for q in rims),'Pulley stack')
        ends.append(tip-seat);seats.append(wheel[1])
        actual.append(dict(instance=n,length_mm=length,projection_mm=ends[-1],seat_y_mm=wheel[1],margin_mm=tip-wheel[4]-3))
    need(abs(seats[0]-seats[1])<1e-5 and all(abs(a['margin_mm']-p['margin_mm'])<1e-5 for a in actual),'Axial stack')
    _,band,b=group('D_Belt')[0]
    outer=60/pi+3
    need(abs(mid(b,1)-seats[0]-6.35)+abs(b[4]-b[1]-9)+abs(b[3]-b[0]-c-2*outer)<1e-5 and
         abs(volume(band)-(350*3+9*pi)*9)<.001,'Belt geometry')
    match=query(exe,dict(driver_teeth=24,driven_teeth=24,shaft_profile='rounded_hex',shaft_nominal_mm=12.7,
        belt_width_mm=9,center_mm=round(c,6),driver_end_mm=ends[0],driven_end_mm=ends[1],spacer_mm=.5,retainer_mm=3,flange_space_mm=42))
    belt,=match['belts']
    need(belt['sku']==p['belt_candidate'] and not match['order_ready'],'Unexpected belt')
    for key in ('driver','driven'):
        pick,=[q for q in match[key]['review'] if q['part']['sku']==p['pulley_candidate']]
        need(pick['missing']==['rounded_corner_fit'] and abs(pick['axial_margin_mm']-p['margin_mm'])<1e-5,'Pulley status')
    static=static_checks(parts)
    motion=separation({n:b for n,(k,s,b) in parts.items()},drive,axes)
    sweep,service=withdrawal(parts,drive,axes,12.7,seats[0],outer)
    out.mkdir(exist_ok=False)
    save_step(out/'Service-envelope.STEP',[sweep])
    service.update(candidate_margin_mm=p['margin_mm'],standoff_mm=spec['standoff_mm'])
    view(out,{n:(k,s) for n,(k,s,b) in parts.items()},service,motion)
    purchase(parts,guards['sku'],pick['part'],belt,match['drawing'],meta['revision'],out)
    with (out/'Shaft-cut.csv').open('x',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f)
        w.writerow(['版本','文件','实例','数量','成品长度 mm','圆坯直径 mm','六方对边 mm','状态'])
        w.writerow([meta['revision'],'D_Shaft.SLDPRT',' | '.join(sorted(a['instance'] for a in actual)),2,
                    round(p['shaft_length_mm'],5),13.7,12.7,'不含锯缝、端面与夹持余量，待查锁紧与配合'])
    section=shaft_dxf(out/('D_Shaft-'+meta['revision']+'.dxf'),shafts)
    sweep_audit=runpy.run_path(str(Path(__file__).with_name('motion-coverage.py')))['check'](parts,out,meta['revision'])
    info=dict(continuous=sweep_audit,shaft_section=section,revision=meta['revision'],step_sha256=sha(step),shafts=actual,static=static,motion=motion,service=service,
              belt=belt,pulley=pick,order_ready=False,fabrication_ready=False,files={f.name:sha(f) for f in out.iterdir()},
              inputs={n:sha(root/n) for n in ('geometry.json','inspection.json','guard.json','drawings.json','chassis.json',
                      'Review/BOM.csv','GuideReview/guard-check.json','sweep-check.json')})
    (out/'integrated.json').write_text(json.dumps(info,indent=2),encoding='utf8')
    print('Verified',meta['revision'],static['total_pairs'],'static pairs,',len(motion['lower_bounds']),'continuous vertical bounds, three purchase groups')

if __name__=='__main__':check(*map(Path,sys.argv[1:]))
