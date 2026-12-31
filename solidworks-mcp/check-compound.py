"""Audit a generated gearbox from STEP solids. Requires cadquery-ocp-novtk and shapely 2.x."""
import argparse, csv, hashlib, json, math
from pathlib import Path
import shapely as sh
from shapely.affinity import rotate
from OCP.STEPControl import STEPControl_Reader
from OCP.IFSelect import IFSelect_RetDone
from OCP.TopExp import TopExp_Explorer
from OCP.TopAbs import TopAbs_SOLID, TopAbs_EDGE
from OCP.TopoDS import TopoDS
from OCP.GeomAbs import GeomAbs_Line, GeomAbs_Circle
from OCP.BRepAdaptor import BRepAdaptor_Curve
from OCP.BRepAlgoAPI import BRepAlgoAPI_Section
from OCP.gp import gp_Pln, gp_Pnt, gp_Dir
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.GProp import GProp_GProps
from OCP.BRepGProp import BRepGProp
from OCP.BRepBndLib import BRepBndLib
from OCP.Bnd import Bnd_Box

from OCP.BRepAdaptor import BRepAdaptor_Surface
from OCP.GeomAbs import GeomAbs_Cylinder
from OCP.TopAbs import TopAbs_FACE

def validate_plate(solid,items,bounds,L,z,holes):
    box=bounds(solid)
    assert math.dist(box,(-28,-46,z,L-28,46,z+6.35))<.001
    found=set()
    for f in items(solid,TopAbs_FACE,TopoDS.Face):
        surf=BRepAdaptor_Surface(f)
        if surf.GetType()!=GeomAbs_Cylinder:continue
        cyl=surf.Cylinder()
        assert abs(abs(cyl.Axis().Direction().Z())-1)<1e-6
        found.add(tuple(round(v,4) for v in (cyl.Location().X()+28,cyl.Location().Y()+46,cyl.Radius())))
    expected=holes+[(x,y,8) for x in (8,L-8) for y in (8,84)]
    assert found=={tuple(round(v,4) for v in row) for row in expected}

SAG=.0001  # mm, maximum tip-arc chord sagitta
TAU=math.tau

def items(shape,kind,cast):
    it=TopExp_Explorer(shape,kind)
    while it.More():
        yield cast(it.Current())
        it.Next()

def bounds(s):
    box=Bnd_Box()
    BRepBndLib.AddOptimal_s(s,box,False,False)
    return (*box.CornerMin().Coord(),*box.CornerMax().Coord())

def section(solid,x,z,teeth):
    # Recover the actual exported polygon, including roots and hex bore.
    cut=BRepAlgoAPI_Section(solid,gp_Pln(gp_Pnt(0,0,z),gp_Dir(0,0,1)),True)
    assert cut.IsDone()
    lines=[]
    pitch=.635*teeth
    for edge in items(cut.Shape(),TopAbs_EDGE,TopoDS.Edge):
        c=BRepAdaptor_Curve(edge)
        u,v=c.FirstParameter(),c.LastParameter()
        count=1
        if c.GetType()==GeomAbs_Circle:
            radius=c.Circle().Radius()
            assert abs(radius-pitch-1.27)<.00001
            count=math.ceil((v-u)*math.sqrt(radius/(8*SAG)))
        else:
            assert c.GetType()==GeomAbs_Line
        points=[tuple(round(w,6) for w in c.Value(u+i*(v-u)/count).Coord()[:2]) for i in range(count+1)]
        lines.append(sh.LineString(points))
    faces,cuts,dangles,invalid=sh.polygonize_full(lines)
    assert cuts.is_empty and dangles.is_empty and invalid.is_empty
    assert len(faces.geoms)==2
    body=max(faces.geoms,key=lambda g:g.area)
    assert body.is_valid and len(body.interiors)==1
    center=sh.Point(x,0)
    bore=body.interiors[0]
    assert len(bore.coords)==7 and abs(2*bore.distance(center)-12.78)<.001
    pts=list(body.exterior.coords)
    angles=[]
    for (a,b),(c,d) in zip(pts,pts[1:]):
        a-=x
        c-=x
        if (math.hypot(a,b)<pitch)==(math.hypot(c,d)<pitch):continue
        dx,dy=c-a,d-b
        A=dx*dx+dy*dy
        B=a*dx+b*dy
        D=math.sqrt(B*B-A*(a*a+b*b-pitch*pitch))
        t,=[v for v in ((-B+D)/A,(-B-D)/A) if -1e-8<=v<=1+1e-8]
        angles.append(math.atan2(b+t*dy,a+t*dx)%TAU)
    angles.sort()
    assert len(angles)==2*teeth
    widths=[(v-u)*pitch for u,v in zip(angles,angles[1:]+[angles[0]+TAU])]
    assert max(abs(widths[i]+widths[i-1]-math.pi*1.27) for i in range(len(widths)))<.0001
    return body,min(widths)

def sweep(pin,wheel,x,y,n,direction):
    steps=384
    def turn(g,a,c):return rotate(g,a,origin=(c,0),use_radians=True)
    # One pinion pitch advances its wheel exactly one tooth.
    def gap(a):
        u=turn(pin,a,x)
        v=turn(wheel,-a/2,y)
        return u.distance(v)
    samples=[gap(direction*TAU*i/(steps*n)) for i in range(steps+1)]
    lowest=min(samples)
    # Every time point is within half a sample of a test. Distance is
    # 1-Lipschitz under displacement of each profile. Include both arc errors.
    rate=.635*(n+2)+.635*(2*n+2)/2
    bound=lowest-rate*math.pi/(steps*n)-2*(SAG+.000002)
    wrong=turn(pin,math.pi/n,x).intersection(wheel).area
    assert bound>0 and wrong>.01,(lowest,bound,wrong)
    return dict(intervals=steps,span_deg=direction*360/n,min_sample_gap_mm=lowest,
                min_sample_at_deg=direction*360*samples.index(lowest)/(n*steps),
                lower_bound_mm=bound,half_tooth_error_overlap_mm2=wrong)

def audit(folder):
    if not __debug__:raise RuntimeError("Assertions must be enabled")
    step=folder/'FRC_CompoundDrive.STEP'
    r=json.loads((folder/'compound.json').read_text(encoding='utf-8-sig'))
    assert hashlib.sha256(step.read_bytes()).hexdigest().upper()==r['step_sha256']
    spec=r['spec']
    n=spec['pinion_teeth']
    center=1.905*n
    with (folder/'compound-bom.csv').open(encoding='utf-8-sig') as f:
        bom={b['part']:b for b in csv.DictReader(f)}
    reader=STEPControl_Reader()
    assert reader.ReadFile(str(step.resolve()))==IFSelect_RetDone and reader.TransferRoots()==1
    solids=list(items(reader.OneShape(),TopAbs_SOLID,TopoDS.Solid))
    assert len(solids)==19
    groups={k:[] for k in bom}
    for solid in solids:
        assert BRepCheck_Analyzer(solid).IsValid()
        props=GProp_GProps()
        BRepGProp.VolumeProperties_s(solid,props)
        volume=props.Mass()
        k,=[k for k,b in bom.items() if abs(float(b['unit_volume_mm3'])-volume)<.02]
        groups[k].append(solid)
    for k,v in groups.items():
        assert len(v)==int(bom[k]['quantity'])
    stamp=r['assembly_sha256']
    digest=lambda p:hashlib.sha256(p.read_bytes()).hexdigest().upper()
    assert digest(folder/'FRC_CompoundDrive.SLDASM')==stamp
    assert set(bom)=={'G_Shaft','G_Plate','G_Tie','G_Support','G_Pin','G_Wheel'}
    for key,b in bom.items():
        assert b['assembly_sha256']==stamp and digest(folder/(key+'.SLDPRT'))==b['part_sha256']
    length=2*center+56
    holes=[(28+i*center,46,14.2875) for i in range(3)]
    holes+=[(x,y,2.75) for x in (10,length-10) for y in (10,82)]
    plates=sorted(groups['G_Plate'],key=lambda g:bounds(g)[2])
    for plate,z in zip(plates,(0,41.65),strict=True):
        validate_plate(plate,items,bounds,length,z,holes)
    vol=(92*length-64*(4-math.pi)-math.pi*sum(h[2]**2 for h in holes))*6.35
    assert abs(float(bom['G_Plate']['unit_volume_mm3'])-vol)<.01
    result=[]
    drawings=[]
    for i,z in enumerate([11,27.475]):
        gears=[]
        widths=[]
        for j,k in enumerate(['G_Pin','G_Wheel']):
            g=sorted(groups[k],key=lambda s:bounds(s)[2])[i]
            x=(i+j)*center
            t=n*(1+j)
            a,b,c,d,e,f=bounds(g)
            assert abs(c-z)+abs(f-z-9.525)+abs(a+d-2*x)+abs(b+e)<.001
            shape,width=section(g,x,z+9.525/2,t)
            gears.append(shape)
            widths.append(width)
        measured=math.pi*1.27-sum(widths)
        assert abs(measured-spec['pitch_backlash_target_mm'])<.02,measured
        data=sweep(*gears,i*center,(i+1)*center,n,1-2*i)
        result.append(dict(stage=i+1,midplane_mm=z+9.525/2,pitch_backlash_mm=measured,**data))
        drawings.append(gears)
    return dict(solids=19,plate_length_mm=length,plate_holes_xyr_mm=holes,assembly_sha256=stamp,step_sha256=r['step_sha256'],spec=spec,stages=result),drawings

def write_preview(path,report,drawings):
    """Generate a standalone review using only sections from the audited STEP."""
    n=report['spec']['pinion_teeth']
    C=n*1.905
    limit=720/n
    def outline(g):
        rings=[g.exterior,*g.interiors]
        return ''.join('M'+' '.join(f'{x:.5f},{-y:.5f}' for x,y in r.coords)+'Z' for r in rings)
    def pair(i):
        x=i*C
        v=f'{x-.44*C} {-.82*C} {2.2*C} {1.64*C}'
        z=f'{x+C/3-4} -5 8 10'
        labels=['一级 · 输入轴 → 中间轴','二级 · 中间轴 → 输出轴']
        glyphs=''
        for j,shape in enumerate(drawings[i]):
            cx=x+j*C
            k=i+j
            R=.635*n*(j+1)
            color=['#f7aa43','#3ac5bb','#98adff'][k]
            glyphs+=f'''<g data-axis="{k}" data-cx="{cx}" data-pinion="{1-j}">
<path fill="{color}" fill-rule="evenodd" fill-opacity=".88" d="{outline(shape)}"/>
<circle cx="{cx}" r="{R}" stroke="#0e202b" fill="none" stroke-width=".13" stroke-dasharray=".7 .4"/>
<path d="M{cx} -8 v-{R-10}" stroke="#102231" stroke-linecap="round" stroke-width="1.3"/></g>'''
        data=report['stages'][i]
        return f'''<section><h2>{labels[i]}</h2>
<svg viewBox="{v}" role="img" aria-label="{labels[i]}齿面截面"><g id="mesh{i}">{glyphs}</g></svg>
<div class="sub"><svg viewBox="{z}" role="img" aria-label="节圆附近放大"><use href="#mesh{i}"/></svg>
<div><b>节圆附近放大</b><br>节圆侧隙　{data['pitch_backlash_mm']:.4f} mm<br>最小采样间隙　{data['min_sample_gap_mm']:.4f} mm<br>区间保守下界　{data['lower_bound_mm']:.4f} mm<br>半齿错位重叠　{data['half_tooth_error_overlap_mm2']:.2f} mm²</div></div></section>'''
    page=f'''<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>FRC 传动检查 · {n}T / {2*n}T</title>
<style>
*{{box-sizing:border-box}}body{{margin:24px auto;padding:0 20px;max-width:1020px;background:#08141f;color:#ecf4ff;font:15px/1.75 "Microsoft YaHei",sans-serif}}
h1,h2,p{{margin:4px 0 10px}}h1{{font-size:clamp(22px,3vw,32px)}}h2{{font-size:17px}}small,p{{color:#acc1d1}}
.grid{{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(330px,100%),1fr));gap:16px}}section,header{{background:#102331;border:1px solid #2b4253;padding:15px 20px;border-radius:14px}}
header{{margin:16px 0}}svg{{display:block;width:100%}}.sub{{display:flex;align-items:center;gap:18px;color:#c1d3dd;font-size:14px}}
.sub svg{{width:29%;border-radius:9px;background:#07121c}}b{{color:white}}label,button{{cursor:pointer}}input[type=range]{{width:100%;accent-color:#39cec1}}button{{color:white;background:#214354;border:0;border-radius:6px;padding:6px 12px;margin-right:12px}}
output{{font-weight:bold;font-variant-numeric:tabular-nums}}#state{{color:#ffbf62}}footer{{margin-top:15px;overflow-wrap:anywhere}}
</style><body>
<small>FRC　/　传动机构　/　STEP 截面复核</small>
<h1>两级减速　{n} → {2*n} 齿 × 2　·　4∶1</h1>
<p>轴距 {C:.2f} mm　·　20 DP　·　齿宽 9.525 mm　·　同色为同一根轴。黑线标出转角，虚线为节圆。</p>
<header><label for="angle">输入轴转角　</label><output id="angles"></output>
<input type="range" id="angle" min="{-limit/4}" max="{limit}" value="0" step="any">
<button id="reset">回零</button><label><input id="fault" type="checkbox"> 模拟两只小轮各错半齿</label>　<span id="state"></span></header>
<main class="grid">{pair(0)}{pair(1)}</main>
<footer><p>拖动查看两级联动。错位只改变示意图中的小轮相位，轴角读数保持原指令。数据为整齿距扫描结果，半齿错位面积取输入角为零时。间隙下界只适用于正确相位的刚性二维截面，未计载荷、偏心及制造公差。</p>
<small>STEP SHA-256　{report['step_sha256']}</small></footer>
<script>
const el=id=>document.getElementById(id);
function draw(){{
  const a=Number(el('angle').value), turns=[a,-a/2,a/4], fault=el('fault').checked;
  el('angles').textContent=['输入','中间','输出'].map((s,i)=>s+' '+turns[i].toFixed(2)+'°').join('　');
  el('state').textContent=fault?'错位演示 · 请在零位观察重叠':'正常相位';
  for(const g of document.querySelectorAll('[data-axis]')){{
    const d=turns[+g.dataset.axis]+(fault?+g.dataset.pinion*180/{n}:0);
    g.setAttribute('transform','rotate('+(-d)+' '+g.dataset.cx+' 0)');
  }}
}}
el('angle').oninput=el('fault').onchange=draw;
el('reset').onclick=()=>{{el('angle').value=0;el('fault').checked=false;draw()}};
draw();
</script></body></html>'''
    path.write_text(page,encoding='utf8')

if __name__=='__main__':
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('folder',type=Path)
    ap.add_argument('--write',action='store_true')
    args=ap.parse_args()
    report,drawings=audit(args.folder)
    print(json.dumps(report['stages'],indent=2))
    if args.write:
        (args.folder/'step-check.json').write_text(json.dumps(report,indent=2),encoding='utf8')
        write_preview(args.folder/'preview.html',report,drawings)
