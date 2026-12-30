"""Export 1:1 mm contours from one inspected envelope_plate. Python 3.10+, no CAD needed."""
import argparse, json, math, cmath
from pathlib import Path

def pt(a):
    return complex(a['x'],a['y'])

def rounded(poly,r):
    points=list(map(pt,poly))
    result=[]
    for j,v in enumerate(points):
        u=v-points[j-1]
        w=points[(j+1)%len(points)]-v
        angle=cmath.phase(w/u)
        if not 0<angle<math.pi:
            raise ValueError('Expected a convex window')
        length=r*math.tan(angle/2)
        result.extend([(v-length*u/abs(u),math.tan(angle/4)),(v+length*w/abs(w),0)])
    return result

def area(path):
    total=0.
    for (a,b),(c,_) in zip(path,path[1:]+path[:1]):
        total+=(a.conjugate()*c).imag/2
        if b:
            theta=4*math.atan(b)
            radius=abs(c-a)/(2*math.sin(theta/2))
            total+=radius**2*(theta-math.sin(theta))/2
        if abs(c-a)<1e-5:
            raise ValueError('Degenerate span')
    return total

def export(info):
    s=info['spec']
    if s['profile']!='envelope_plate' or info['units']!='mm' or info['states'][-1]!='restored':
        raise ValueError('Requires inspected envelope plate in millimetres')
    return export_contours(s,[info['tests'][0]['volume_mm3'],info['tests'][-1]['volume_mm3']])

def export_contours(s,volumes):
    """Write specified contours after reproducing the independent reference volumes."""
    if not volumes or not all(math.isfinite(v) and v>0 for v in volumes):
        raise ValueError('Missing reference volume')
    outer=[]
    for a in s['arcs']:
        outer.extend([(pt(a['start']),math.tan(a['sweep_rad']/4)),(pt(a['end']),0)])
    windows=[rounded(w['corners'],s['fillet_mm']) for w in s['windows']]
    removed=sum(area(w) for w in windows)
    drills=sum(math.pi*(h['diameter_mm']/2)**2 for h in s['holes'])
    volume=(area(outer)-drills)*s['thickness_mm']-removed*(s['pocket_depth_mm'] or s['thickness_mm'])
    if not all(math.isclose(volume,v,rel_tol=1e-7) for v in volumes):
        raise ValueError('DXF geometry does not reproduce the saved solid volume')
    data=[]
    def emit(*pairs):
        for key,v in pairs:
            data.extend((str(key),format(v,'.12f').rstrip('0').rstrip('.') if isinstance(v,float) else str(v)))
    emit((0,'SECTION'),(2,'HEADER'),(9,'$ACADVER'),(1,'AC1015'),(9,'$INSUNITS'),(70,4),(9,'$MEASUREMENT'),(70,1),(0,'ENDSEC'))
    depth=s['pocket_depth_mm']
    relief='WINDOW_THRU' if not depth else 'POCKET_'+str(depth).replace('.','p')+'mm'
    layers=[('0',7),('OUTER',7),('DRILL_THRU',5)]+([(relief,3 if not depth else 1)] if windows else [])
    emit((0,'SECTION'),(2,'TABLES'),(0,'TABLE'),(2,'LAYER'),(5,'10'),(330,'0'),(100,'AcDbSymbolTable'),(70,len(layers)))
    for i,(layer,col) in enumerate(layers):
        emit((0,'LAYER'),(5,str(11+i)),(330,'10'),(100,'AcDbSymbolTableRecord'),(100,'AcDbLayerTableRecord'),(2,layer),(70,0),(62,col),(6,'CONTINUOUS'))
    emit((0,'ENDTAB'),(0,'ENDSEC'),(0,'SECTION'),(2,'ENTITIES'))
    for layer,path in [('OUTER',outer)]+[(relief,w) for w in windows]:
        emit((0,'LWPOLYLINE'),(100,'AcDbEntity'),(8,layer),(100,'AcDbPolyline'),(90,len(path)),(70,1))
        for a,b in path:
            emit((10,a.real),(20,a.imag),(42,b))
    for h in s['holes']:
        a=pt(h['center'])
        emit((0,'CIRCLE'),(100,'AcDbEntity'),(8,'DRILL_THRU'),(100,'AcDbCircle'),(10,a.real),(20,a.imag),(30,0),(40,h['diameter_mm']/2))
    emit((0,'ENDSEC'),(0,'EOF'))
    return '\r\n'.join(data)+'\r\n'

if __name__=='__main__':
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('inspection',type=Path)
    ap.add_argument('output',type=Path)
    args=ap.parse_args()
    dxf=export(json.loads(args.inspection.read_text(encoding='utf8')))
    with args.output.open('x',encoding='ascii',newline='') as f:
        f.write(dxf)
    print(args.output)
