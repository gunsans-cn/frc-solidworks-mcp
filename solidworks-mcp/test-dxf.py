"""Verify envelope DXF folders with Python 3.12 and ezdxf. No CAD is launched."""
import json,math,sys
from pathlib import Path
import ezdxf
def area(entities):
    a=0
    for e in entities:
        if e.dxftype()=='ARC':
            u,v=e.start_point,e.end_point
            t=math.radians((e.dxf.end_angle-e.dxf.start_angle)%360)
            a+=e.dxf.radius**2*(t-math.sin(t))
        else:
            u,v=e.dxf.start,e.dxf.end
        a+=u.x*v.y-u.y*v.x
    return a/2
if not sys.argv[1:]:raise SystemExit('Pass folders with inspection.json and one DXF each.')
for path in map(Path,sys.argv[1:]):
    folder=path.name
    info=json.loads((path/'inspection.json').read_text())
    s=info['spec']
    stage,=path.glob('*.dxf')
    d=ezdxf.readfile(stage)
    audit=d.audit()
    print(folder, d.units, [x.message for x in audit.errors+audit.fixes])
    assert not audit.errors and not audit.fixes and d.units==4
    holes=list(d.modelspace().query('CIRCLE'))
    assert len(holes)==len(s['holes'])
    for circle,h in zip(holes,s['holes']):
        c=circle.dxf.center
        assert math.hypot(c.x-h['center']['x'],c.y-h['center']['y'])<1e-7
        assert abs(circle.dxf.radius*2-h['diameter_mm'])<1e-7
    outlines=list(d.modelspace().query('LWPOLYLINE'))
    assert len(outlines)==1+len(s['windows'])
    volume=-sum(math.pi*h.dxf.radius**2*s['thickness_mm'] for h in holes)
    for i,poly in enumerate(outlines):
        assert poly.closed
        ents=list(poly.virtual_entities())
        for p,q in zip(ents,ents[1:]+ents[:1]):
            end=p.end_point if p.dxftype()=='ARC' else p.dxf.end
            start=q.start_point if q.dxftype()=='ARC' else q.dxf.start
            assert end.distance(start)<1e-6
            arc,line=(p,q) if p.dxftype()=='ARC' else (q,p)
            assert abs((end-arc.dxf.center).normalize().dot((line.dxf.end-line.dxf.start).normalize()))<1e-7
        if i==0:
            assert poly.dxf.layer=='OUTER'
            volume+=area(ents)*s['thickness_mm']
        else:
            assert poly.dxf.layer.startswith('POCKET_' if s['pocket_depth_mm'] else 'WINDOW_THRU')
            volume-=area(ents)*(s['pocket_depth_mm'] or s['thickness_mm'])
    print(folder,'DXF analytic volume',volume)
    assert abs(volume-info['tests'][0]['volume_mm3'])<.00001
