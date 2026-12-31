"""Create review drawings and 1:1 profiles only after matching native and STEP records."""
from pathlib import Path
import argparse, csv, hashlib, json, math, runpy

def write_part(folder,key,length,width,thickness,d,holes,stamp):
    # DXF in part coordinates. Origin at lower left in plan view.
    outline=[(0,0),(length,0),(length,width),(0,width)]
    data=['0','SECTION','2','HEADER','9','$ACADVER','1','AC1015','9','$INSUNITS','70','4','0','ENDSEC',
          '0','SECTION','2','ENTITIES','0','LWPOLYLINE','100','AcDbEntity','8','OUTLINE','100','AcDbPolyline','90','4','70','1']
    for x,y in outline:data+=['10',str(x),'20',str(y)]
    for x,y in holes:
        data+=['0','CIRCLE','100','AcDbEntity','8','DRILL','100','AcDbCircle','10',str(x),'20',str(y),'30','0','40',str(d/2)]
    data+=['0','ENDSEC','0','EOF']
    label=key+'-'+stamp[:12]
    file=folder/(label+'.dxf')
    file.write_text('\n'.join(data)+'\n',encoding='ascii')
    xs=' / '.join(f'{x:g}' for x in sorted(set(x for x,y in holes)))
    ys=' / '.join(f'{y:g}' for y in sorted(set(y for x,y in holes)))
    title='底板' if key=='L_Foot' else '滑架横梁'
    body=[f'''<svg xmlns="http://www.w3.org/2000/svg" width="420mm" height="297mm" viewBox="0 0 840 594">
    <rect width="840" height="594" fill="white"/><g font-family="Microsoft YaHei, sans-serif" fill="#102b4d">
    <rect x="25" y="25" width="790" height="544" stroke="#335477" fill="none"/>
    <text x="60" y="75" font-size="25" font-weight="bold">{title}　/　{key}</text>
    <text x="780" y="72" font-size="16" text-anchor="end" fill="#ab3518">审查图　·　未批准加工</text>
    <text x="60" y="117" font-size="16">俯视　1∶2 @ A3　　单位 mm　　厚度 {thickness:g}　　4 × Ø{d:g} 贯穿</text>
    <g transform="translate({420-length/2},285) scale(1,-1)" stroke="#183552" fill="none" stroke-width="1.2">
    <rect width="{length}" height="{width}"/>''']
    for x,y in holes:
        body.append(f'<circle cx="{x}" cy="{y}" r="{d/2}"/><path stroke-width=".6" stroke="#1c86a0" d="M{x-7} {y}h14 M{x} {y-7}v14"/>')
    body.append(f'''<path stroke="#347089" stroke-width=".7" d="M0 -6v-36 M{length} -6v-36 M0 -34h{length} M-6 0h-36 M-6 {width}h-36 M-34 0v{width}"/>
    <circle cx="0" cy="0" r="2" fill="#183552"/></g>
    <g font-size="15"><text x="420" y="341" text-anchor="middle">{length:g}</text>
    <text x="{420-length/2-42}" y="{290-width/2}" text-anchor="end">{width:g}</text>
    <text x="60" y="393">左下角为 (0, 0)，X 向右，Y 向上。孔中心取以下 X 与 Y 的全部组合。</text>
    <text x="60" y="426">X　{xs}　　　 Y　{ys}</text>
    <text x="60" y="468">材料、孔公差、表面处理与装配连接待复核。DXF 为 1∶1，未加刀补。</text></g>
    <path d="M25 502H815" stroke="#335477"/>
    <text x="60" y="541" font-size="14">FRC　/　双立柱升降　　总装 {stamp[:12]}　　零件 {key}　　数量 1</text>
    </g></svg>''')
    (folder/(label+'.svg')).write_text(''.join(body),encoding='utf8')

def run(folder):
    if not __debug__:raise RuntimeError("Run without -O to keep CAD checks enabled")
    check=runpy.run_path(str(Path(__file__).with_name('check-lift.py')))['audit']
    result=check(folder)
    stamp=result['assembly_sha256']
    digest=lambda f:hashlib.sha256(f.read_bytes()).hexdigest().upper()
    assert digest(folder/'FRC_CascadeLift.SLDASM')==stamp
    spec=json.loads((folder/'lift.json').read_text(encoding='utf-8-sig'))['spec']
    span=spec['rail_spacing_mm']
    with (folder/'lift-bom.csv').open(encoding='utf-8-sig') as f:
        rows={r['part']:r for r in csv.DictReader(f)}
    drawings=[('L_Foot',span+64,64,10,6.6,[(x,y) for x in (82,span-18) for y in (12,52)]),
              ('L_Cross',span-24,24,30,5.5,[(x,12) for x in (30,60,span-84,span-54)])]
    for key,l,w,t,d,holes in drawings:
        r=rows[key]
        assert r['assembly_sha256']==stamp and r['part_sha256']==digest(folder/(key+'.SLDPRT'))
        assert abs((l*w-len(holes)*math.pi*(d/2)**2)*t-float(r['unit_volume_mm3']))<.01
    dest=folder/('review-'+stamp[:12])
    dest.mkdir(exist_ok=True)
    for item in drawings:write_part(dest,*item,stamp)
    result['files']={p.name:digest(p) for p in sorted(dest.iterdir()) if p.suffix in ('.svg','.dxf')}
    (dest/'manifest.json').write_text(json.dumps(result,indent=2),encoding='utf8')
    print(dest)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder',type=Path)
    run(parser.parse_args().folder)
