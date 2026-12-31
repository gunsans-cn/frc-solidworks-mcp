"""Continuous rigid-motion coverage for the generated vehicle's nominal geometry only."""
import itertools,csv,math,runpy,json
from collections import Counter
from pathlib import Path
from OCP.gp import gp_Ax2,gp_Dir,gp_Pnt,gp_Ax1,gp_Trsf
from OCP.BRepPrimAPI import BRepPrimAPI_MakeCylinder
lib=runpy.run_path(str(Path(__file__).with_name('check-drive.py')))
globals().update({k:lib[k] for k in ('bounds','need','volume','overlap','move','combine')})
EPS=1e-5
VOL=.0001

def mid(b,j):return (b[j]+b[j+3])/2

def radial(b,i,j,origin=0):
    # Lower and upper radius about an axis, evaluated on a bounding rectangle.
    lo=max(0,b[i],-b[i+3]);hi=max(abs(b[i]),abs(b[i+3]))
    return (math.hypot(lo,max(0,b[j]-origin,origin-b[j+3])),
            math.hypot(hi,max(abs(b[j]-origin),abs(b[j+3]-origin))))

def ring(s,axis,r,inner=0,exact=True):
    b=bounds(s)
    p=[mid(b,j) for j in range(3)]
    p[axis]=b[axis]
    d=[0,0,0];d[axis]=1
    ax=gp_Ax2(gp_Pnt(*p),gp_Dir(*d))
    def cyl(radius):return BRepPrimAPI_MakeCylinder(ax,radius,b[axis+3]-b[axis]).Shape()
    t=cyl(r)
    if inner:t=combine(t,cyl(inner),True)
    need(abs(volume(s)-overlap(s,t))<VOL and (not exact or abs(volume(t)-volume(s))<VOL),'Revolution envelope mismatch')
    return t

def min_abs_sine(a,b):
    if math.ceil(a/math.pi)<=math.floor(b/math.pi):return 0
    return min(abs(math.sin(a)),abs(math.sin(b)))

def stop_gap(b,rect,yaw,low,high):
    # Express a round stop in the moving rectangle's local coordinates.
    if yaw:
        u,v=mid(b,1),mid(b,0)
        half=max(abs(rect[0]),abs(rect[3]))
        angle=math.atan2(v,u)
        a,beta=angle+math.radians(low),angle+math.radians(high)
    else:
        u,v=mid(b,1),mid(b,2)-116
        half=max(abs(rect[2]-116),abs(rect[5]-116))
        angle=math.atan2(v,u)
        a,beta=angle-math.radians(high),angle-math.radians(low)
    return math.hypot(u,v)*min_abs_sine(a,beta)-half-4

def pitch_floor(b):
    return 116+min(0,b[1]*.5,-b[4]*math.sin(math.pi/12))-max(abs(b[2]-116),abs(b[5]-116))

def check(parts,out,rev):
    group={};boxes={};env={};invariant=set()
    for n,(k,s,b) in parts.items():
        kind='stationary'
        if 'P_Pitch-' in n:kind='pitch'
        elif 'P_Yaw-' in n:kind='yaw'
        elif k in ('Roller','D_Pulley','D_Flange','D_Shaft'):
            x=mid(b,0)
            need(min(abs(x+310),abs(x+195))<EPS,'Shaft axis')
            kind='roller A' if x<-250 else 'roller B'
            # Circumscribed cylinders cover all shaft phases, including non-circular bores.
            env[n]=ring(s,1,{'Roller':25,'D_Pulley':18.542,'D_Flange':20.701,'D_Shaft':6.85}[k],exact=False)
        elif k=='Wheel':
            ring(s,1,50.8,6.35)
            kind='wheel'
        if k in ('P_Deck','P_Pilot'):
            need(abs(mid(b,0))+abs(mid(b,1))<EPS,'Yaw datum')
            ring(s,2,96 if k=='P_Deck' else 25,17)
            invariant.add(n)
        if k=='P_Axle':
            need(abs(mid(b,1))+abs(mid(b,2)-116)<EPS,'Pitch datum')
            ring(s,0,6.35)
            invariant.add(n)
        if k in ('P_Post','P_Limit'):ring(s,2 if k=='P_Post' else 0,4)
        group[n]=kind
        boxes[n]=bounds(env[n]) if n in env else b
    need(Counter(group.values())==dict(stationary=33,wheel=4,yaw=9,pitch=4,**{'roller A':5,'roller B':5}),'Motion inventory')
    for kind in ('roller A','roller B'):
        axes=[(mid(boxes[n],0),mid(boxes[n],2)) for n,g in group.items() if g==kind]
        need(max(math.dist(axes[0],p) for p in axes)<EPS,'Misaligned roller')
    ranks={'pitch':4,'yaw':3,'roller A':2,'roller B':2,'wheel':1,'stationary':0}
    def screen(a,b):
        if ranks[group[a]]<ranks[group[b]]:a,b=b,a
        u,v=group[a],group[b]
        ka,sa,_=parts[a];kb,sb,_=parts[b]
        p,q=boxes[a],boxes[b]
        if u==v and u!='wheel':return '同一刚体组',None
        if u=='wheel':return '车轮回转对称',None
        if u.startswith('roller'):
            lower=math.sqrt(sum(max(0,p[j]-q[j+3],q[j]-p[j+3])**2 for j in range(3)))
            if lower>EPS:return '滚筒全转包围盒',lower
            need(overlap(env[a],env.get(b,sb))<VOL,'Sweep overlap '+a+' / '+b)
            return '滚筒外包圆柱复核',None
        if u=='pitch' and v=='yaw':
            # Common yaw cancels. In the local frame only pitch can change.
            if a in invariant:return '俯仰轴回转对称',None
            xgap=max(p[0]-q[3],q[0]-p[3])
            if xgap>EPS:return '共转后轴向分离',xgap
            r0,r1=radial(p,1,2,116)
            s0,s1=radial(q,1,2,116)
            rgap=max(r0-s1,s0-r1)
            if rgap>EPS:return '共转后径向分离',rgap
            if ka=='P_Arm' and kb=='P_Limit':return '俯仰机械限位',stop_gap(q,p,False,-15,30)
        if u=='pitch':
            dz=pitch_floor(p)-q[5]
            if dz>EPS:return '俯仰最低点',dz
            need(v!='yaw','Unresolved moving pair '+a+' / '+b)
            reach=math.hypot(max(abs(p[0]),abs(p[3])),radial(p,1,2,116)[1])
            return '俯仰与回转联合半径',radial(q,0,1)[0]-reach
        if u=='yaw':
            if a in invariant and not v.startswith('roller'):return '转盘回转对称',None
            gap=max(p[2]-q[5],q[2]-p[5])
            if gap>EPS:return '回转高度分离',gap
            r0,r1=radial(p,0,1)
            s0,s1=radial(q,0,1)
            if max(r0-s1,s0-r1)>EPS:return '回转径向分离',max(r0-s1,s0-r1)
            if ka=='P_Tongue' and kb=='P_Post':return '回转机械限位',stop_gap(q,p,True,-60,60)
        raise ValueError('No continuous argument for '+a+' / '+b)
    rows=[];counts=Counter();controls=[]
    for a,b in itertools.combinations(sorted(parts),2):
        method,gap=screen(a,b)
        if gap is not None:
            need(gap>=-EPS and (gap>EPS or '机械限位' in method),'Unresolved '+a+' / '+b+' '+str(gap))
        if '机械限位' in method:
            yaw=method.startswith('回转')
            pin,mobile=(a,b) if parts[a][0] in ('P_Post','P_Limit') else (b,a)
            lo,hi=(-60,60) if yaw else (-15,30)
            s=parts[mobile][1];t=parts[pin][1]
            axis=gp_Ax1(gp_Pnt(0,0,0),gp_Dir(0,0,1)) if yaw else gp_Ax1(gp_Pnt(0,0,116),gp_Dir(1,0,0))
            def common(deg):
                tr=gp_Trsf();tr.SetRotation(axis,math.radians(deg))
                return overlap(move(s,tr),t)
            endpoint=min([lo,hi],key=lambda d:stop_gap(boxes[pin],boxes[mobile],yaw,d,d))
            outside=endpoint+(-1 if endpoint==lo else 1)
            inside_v=common(endpoint);outside_v=common(outside)
            need(abs(gap)<EPS and inside_v<VOL and outside_v>VOL,'Limit control '+pin)
            rect=boxes[mobile];cyl=boxes[pin]
            u=mid(cyl,1)
            v=mid(cyl,0) if yaw else mid(cyl,2)-116
            half=max(abs(rect[0]),abs(rect[3])) if yaw else max(abs(rect[2]-116),abs(rect[5]-116))
            controls.append(dict(moving=mobile,pin=pin,limit_deg=endpoint,limit_mm3=inside_v,
                                 yaw=yaw,radius_mm=math.hypot(u,v),phase_rad=math.atan2(v,u),half_mm=half,
                                 plane_end_mm=rect[4],
                                 probe_deg=outside,probe_mm3=outside_v))
        rows.append([rev,a,b,group[a],group[b],method,'' if gap is None else math.floor(max(0,gap)*1e5)/1e5])
        counts[method]+=1
    need(len(rows)==1770 and len(controls)==6,'Coverage incomplete')
    with (out/'Motion-pairs.csv').open('x',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f);w.writerow(['版本','实例 A','实例 B','运动组 A','运动组 B','复核方法','间距下界 mm（空白表示未量化）'])
        w.writerows(rows)
    page=Path(__file__).with_name('stops-template.html').read_text(encoding='utf-8-sig')
    payload=json.dumps(dict(rev=rev,items=controls),allow_nan=False).replace('<',r'\u003c')
    (out/'Stops.html').write_text(page.replace('__STOPS__',payload),encoding='utf8')
    return dict(methods=dict(counts),pairs=len(rows),stop_controls=controls,
        yaw_deg=[-60,60],pitch_deg=[-15,30],wheel_and_roller_phase='arbitrary, nominal rigid coaxial stacks',
        linear_epsilon_mm=EPS,common_volume_epsilon_mm3=VOL,
        scope='Generated nominal layout only, after mast relocation. Assumes rigid motion about specified axes, fixed belt volume and stationary chassis coordinates. No tolerances or deformation. Contact allowed.')

