"""Produce and read back the nominal G_Plate profile. Requires ezdxf plus check-compound.py dependencies."""
from pathlib import Path
import hashlib, json, argparse, runpy, math
from xml.etree import ElementTree
import ezdxf
def make(folder):
    if not __debug__:raise RuntimeError("Assertions required")
    audit=runpy.run_path(str(Path(__file__).with_name('check-compound.py')))['audit']
    data,_=audit(folder)
    L=data['plate_length_mm']
    holes=data['plate_holes_xyr_mm']
    stamp=data['assembly_sha256'][:12]
    name='G_Plate-'+stamp
    dxf=folder/(name+'.dxf')
    svg=folder/(name+'.svg')
    doc=ezdxf.new('R2010',units=4)
    space=doc.modelspace()
    for layer in ('OUTLINE','DRILL'):doc.layers.add(layer)
    arc=math.tan(math.pi/8)
    outline=[(8,0,0),(L-8,0,arc),(L,8,0),(L,84,arc),(L-8,92,0),(8,92,arc),(0,84,0),(0,8,arc)]
    space.add_lwpolyline(outline,format='xyb',close=True,dxfattribs={'layer':'OUTLINE'})
    for x,y,r in holes:space.add_circle((x,y),r,dxfattribs={'layer':'DRILL'})
    doc.saveas(dxf)
    reread=ezdxf.readfile(dxf)
    check=reread.audit()
    assert reread.units==4 and not check.errors and not check.fixes
    poly,=reread.modelspace().query('LWPOLYLINE')
    assert poly.closed and poly.dxf.layer=='OUTLINE'
    assert all(math.dist(a,b)<1e-6 for a,b in zip(poly.get_points('xyb'),outline,strict=True))
    for circle,(x,y,r) in zip(reread.modelspace().query('CIRCLE'),holes,strict=True):
        assert circle.dxf.layer=='DRILL' and math.dist(circle.dxf.center,(x,y,0))<1e-6
        assert abs(circle.dxf.radius-r)<1e-6
    marks=''.join(f'<circle cx="{x}" cy="{y}" r="{r}"/><path stroke-width=".23" d="M{x-4} {y}h8 M{x} {y-4}v8"/>' for x,y,r in holes)
    xs=' / '.join(f'{x:g}' for x,y,r in holes[:3])
    page=f"""<svg xmlns="http://www.w3.org/2000/svg" width="420mm" height="297mm" viewBox="0 0 840 594">
    <rect width="840" height="594" fill="white"/><g fill="#17364a" font-family="Microsoft YaHei, sans-serif" font-size="15">
    <rect x="24" y="24" width="792" height="546" fill="none" stroke="#17364a"/>
    <text x="55" y="70" font-size="24">两级减速器侧板　/　G_Plate</text>
    <text x="780" y="70" text-anchor="end" fill="#ae4516">审查件　·　未批准加工</text>
    <text x="55" y="110">A3 原尺寸打印 1∶1　　单位 mm　　板厚 6.35　　外轮廓 {L:g} × 92　　四角 R8</text>
    <g transform="translate({420-L} 344) scale(2 -2)" stroke="#17364a" stroke-width=".5" fill="none">
    <rect width="{L}" height="92" rx="8"/>{marks}
    <path d="M-4 0h10 M0 -4v10" stroke="#bf3215"/></g>
    <text x="55" y="394">左下理论尖角为原点。X 向右，Y 向上。下列孔均贯穿。</text>
    <text x="55" y="426">3 × Ø28.575　　 X = {xs}　　 Y = 46</text>
    <text x="55" y="458">4 × Ø5.5　　　 X = 10 / {L-10:g}　　 Y = 10 / 82　　取全部组合</text>
    <text x="55" y="490">材料、座孔配合、紧固件和公差待定。DXF 未加刀补。</text>
    <path d="M24 510H816" stroke="#17364a"/><text x="55" y="547">FRC　/　总装 {stamp}　　数量 2　　STEP {data['step_sha256'][:12]}</text></g></svg>"""
    svg.write_text(page,encoding='utf8')
    assert len(ElementTree.parse(svg).findall('.//{*}circle'))==7
    print('Verified DXF & SVG',name)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder',type=Path,nargs='+')
    for folder in parser.parse_args().folder:make(folder)
