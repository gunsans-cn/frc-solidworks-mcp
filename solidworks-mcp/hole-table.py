"""Export hole coordinates of one or more detail builds. Does not need CAD or OCP."""
import argparse, csv, json, math
from pathlib import Path

def table(folder):
    report=json.loads((folder/'inspection.json').read_text(encoding='utf8'))
    spec=report['spec']
    if spec['profile'] not in ('hex_hub','rib_plate'):
        raise ValueError('This export supports hex_hub and rib_plate only')
    ref=report['tests'][0]
    hub=spec['profile']=='hex_hub'
    name='内六角轮毂' if hub else ('盲腔侧板' if spec['floor_mm'] else '通窗侧板')
    datum='内六角中心' if hub else '左轴承孔中心'
    face='凸台侧法兰面' if hub else '侧板沉孔面'
    def of(kind):
        rows=[r for r in ref['cylinders'] if r['feature']==kind]
        if hub:
            return sorted(rows,key=lambda r:round(math.degrees(math.atan2(r['y_mm'],r['x_mm'])),6)%360)
        return sorted(rows,key=lambda r:(round(r['x_mm'],6),-r['y_mm']))
    def fmt(value):
        return round(value,6)+0. if value!='' else ''
    if hub:
        yield [name,datum,'H0','六角通孔',0,0,'',fmt(ref['hex_across_flats_mm']),'','','','', '尖角沿 X 轴']
    seats=of('BoltSeats' if hub else 'Spotface')
    groups=[('BoltCircle','B','法兰安装孔',6)] if hub else [
        ('Plate','A','轴承通孔',2),('Mount','M','安装通孔',4),('Retainers','R','辅助通孔',4)]
    for kind,code,label,count in groups:
        holes=of(kind)
        if len(holes)!=count:
            raise ValueError(kind+' count mismatch')
        for i,h in enumerate(holes,1):
            x,y=h['x_mm'],h['y_mm']
            d=depth=floor=start=''
            note='两面倒角 0.35 × 45°' if code=='A' else '无螺纹'
            if kind in ['Mount','BoltCircle']:
                match,=[s for s in seats if math.hypot(s['x_mm']-x,s['y_mm']-y)<.0001]
                seats.remove(match)
                if abs(match['z_max_mm']-h['z_min_mm'])>.0001:
                    raise ValueError('Counterbore shoulder mismatch')
                d=match['diameter_mm']
                depth=match['z_max_mm']-match['z_min_mm']
                floor=h['z_max_mm']-h['z_min_mm']
                start=face
                if hub:
                    note='分布圆角度 '+str((i-1)*60)+'°'
            yield [name,datum,code+str(i),label,fmt(x),fmt(y),fmt(h['diameter_mm']),'',fmt(d),fmt(depth),fmt(floor),start,note]
    if seats:
        raise ValueError('Unmatched seats')

if __name__=='__main__':
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('output',type=Path)
    ap.add_argument('folders',type=Path,nargs='+')
    args=ap.parse_args()
    rows=[r for folder in args.folders for r in table(folder)]
    with args.output.open('x',newline='',encoding='utf-8-sig') as f:
        w=csv.writer(f)
        w.writerow('零件,XY原点,孔号,类别,X_mm,Y_mm,通孔直径_mm,六角对边_mm,沉孔直径_mm,沉孔深度_mm,孔肩下厚度_mm,沉孔深度基准,备注'.split(','))
        w.writerows(rows)
    print('Wrote',len(rows),'holes')
