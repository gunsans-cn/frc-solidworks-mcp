"""Reopen profile files, verify closed outlines, holes and revision links. Requires ezdxf."""
import argparse, hashlib, json, math
from xml.etree import ElementTree as ET
from pathlib import Path
import ezdxf

def verify(folder):
    info=json.loads((folder/'lift.json').read_text(encoding="utf-8-sig"))
    stamp=info["assembly_sha256"]
    span=info["spec"]["rail_spacing_mm"]
    d=folder/("review-"+stamp[:12])
    record=json.loads((d/"manifest.json").read_text())
    digest=lambda p: hashlib.sha256(p.read_bytes()).hexdigest().upper()
    assert digest(folder/'FRC_CascadeLift.SLDASM')==stamp==record["assembly_sha256"]
    assert digest(folder/'FRC_CascadeLift.STEP')==record["step_sha256"].upper()
    expected={"L_Foot":(span+64,64,3.3,[(x,y) for x in (82,span-18) for y in (12,52)]),
              "L_Cross":(span-24,24,2.75,[(x,12) for x in (30,60,span-84,span-54)])}
    for key,(l,w,r,points) in expected.items():
        label=key+'-'+stamp[:12]
        for ext in ('.dxf','.svg'):
            assert digest(d/(label+ext))==record["files"][label+ext]
        svg=ET.parse(d/(label+'.svg')).getroot()
        assert svg.get('width')=='420mm' and svg.get('viewBox')=='0 0 840 594'
        assert stamp[:12] in ''.join(svg.itertext())
        doc=ezdxf.readfile(d/(label+'.dxf'))
        audit=doc.audit()
        assert not audit.errors and not audit.fixes and doc.units==4
        space=doc.modelspace()
        assert len(space)==5
        poly,=space.query('LWPOLYLINE')
        assert poly.closed and poly.dxf.layer=='OUTLINE'
        assert all(math.dist(a,b)<1e-6 for a,b in zip(poly.get_points('xy'),[(0,0),(l,0),(l,w),(0,w)],strict=True))
        circles=sorted(space.query('CIRCLE'),key=lambda c: tuple(c.dxf.center))
        for c,pt in zip(circles,sorted(points),strict=True):
            assert c.dxf.layer=='DRILL' and abs(c.dxf.radius-r)<1e-6
            assert math.dist(tuple(c.dxf.center),(*pt,0))<1e-6
        print('Verified',label)
if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('folders',type=Path,nargs='+')
    for folder in p.parse_args().folders:verify(folder)
