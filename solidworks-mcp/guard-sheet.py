"""A3 panel review sheet reconstructed from verified arc geometry. Requires ezdxf and reportlab."""
import math
import ezdxf
from reportlab.pdfgen.canvas import Canvas
from reportlab.lib.units import mm
from reportlab.lib.colors import HexColor

def draw(dxf,path,rev,g):
    c=Canvas(str(path),pagesize=(420*mm,297*mm),invariant=True)
    c.setTitle('G_Panel / '+rev+' / review')
    c.scale(mm,mm)
    ink='#173246';green='#076958';rust='#B84619';blue='#165C8C'
    def pen(color=ink,w=.25):
        c.setLineWidth(w);c.setStrokeColor(HexColor(color));c.setFillColor(HexColor(color))
    def label(x,y,s,h=3.6,bold=False,col=ink,angle=0,center=False):
        c.saveState();c.translate(x,y);c.rotate(angle)
        c.setFont('Helvetica-Bold' if bold else 'Helvetica',h)
        c.setFillColor(HexColor(col))
        (c.drawCentredString if center else c.drawString)(0,0,s)
        c.restoreState()
    def dim(x,y,run,txt,angle=0):
        c.saveState();c.translate(x,y);c.rotate(angle);pen(blue,.18)
        c.line(0,0,run,0)
        for u,k in [(0,1),(run,-1)]:
            c.line(u,0,u+k*3,.65);c.line(u,0,u+k*3,-.65)
        label(run/2,2,txt,4,True,blue,center=True)
        c.restoreState()
    pen(ink,.45);c.rect(10,10,400,277);c.line(10,48,410,48);c.line(248,48,248,266)
    label(21,274,'FRC     /     ROLLER GUIDE      +      SIDE PANEL',4.6,True,green)
    label(297,274,'DESIGN REVIEW    /    NOT FOR FABRICATION',4,True,rust)
    x0,y0=38,94
    c.saveState();c.translate(x0,y0)
    for entity in ezdxf.readfile(dxf).modelspace():
        k=entity.dxf.layer
        pen(dict(BORES=blue,OUTER=ink,WINDOWS=green,POCKET_2MM=rust)[k],.48)
        for e in entity.virtual_entities():
            if e.dxftype()=='LINE':c.line(e.dxf.start.x,e.dxf.start.y,e.dxf.end.x,e.dxf.end.y)
            elif e.dxftype()=='ARC':
                x,y=e.dxf.center.x,e.dxf.center.y;r=e.dxf.radius
                c.arc(x-r,y-r,x+r,y+r,e.dxf.start_angle,(e.dxf.end_angle-e.dxf.start_angle)%360)
            else:raise ValueError('Unsupported curve')
    pen(blue,.17)
    for x,y,s in [(34,30,17),(149,30,17),(41.5,117,5),(141.5,117,5)]:
        c.line(x-s,y,x+s,y);c.line(x,y-s,x,y+s)
    for x in (0,183):c.line(x,11,x,-15)
    for x in (34,149):c.line(x,13,x,-27)
    for x in (41.5,141.5):c.line(x,122,x,148)
    c.line(10,0,-12,0);c.line(25,132,-12,132)
    dim(0,-13,183,'183');dim(34,-25,115,'115');dim(41.5,146,100,'100')
    dim(-10,0,132,'132',90)
    c.restoreState()
    label(129,55,'GROOVED FACE     /     1 : 1',3.7,True,green,center=True)
    label(259,250,'01    /    Hole table',5,True)
    label(259,240,'Origin at lower left of stock, viewed from grooved face.',3.5)
    for i,(a,b,d) in enumerate([('X','Y','THROUGH DIA'),('34   /   149','30','28.575'),('41.5   /   141.5','117','5.50')]):
        for x,t in zip([259,321,353],[a,b,d]):label(x,228-10*i,t,3.8,i==0,blue)
    pen(ink,.18);c.line(259,201,399,201)
    label(259,189,'02    /    Blind groove',5,True,rust)
    label(259,179,'R %.3f to R %.3f    /    nominal 88 deg    /    end blends R1.5'%(g['inner_radius_mm']-.25,g['inner_radius_mm']+3.425))
    label(259,170,'Centre (91.5, 0). Groove faces inward on both panels.')
    pen(ink,.42)
    pts=[(261,148),(286,148),(286,138),(304.375,138),(304.375,148),(329,148),(329,116.25),(261,116.25),(261,148)]
    for p,q in zip(pts,pts[1:]):c.line(*p,*q)
    dim(286,155,18.375,'3.675')
    pen(blue,.18);c.line(286,150,286,157);c.line(304.375,150,304.375,157)
    pen(rust,.32);c.line(295,138,311,128);c.line(311,128,341,128)
    label(343,127,'DEPTH   2.00',4,True,rust)
    label(343,117,'FLOOR   4.35',4,True)
    label(261,108,'SECTION THROUGH GROOVE    /    5 : 1',3,True,green)
    pen(ink,.18);c.line(259,101,399,101)
    label(259,90,'03    /    Design checks',5,True,green)
    for i,t in enumerate(['Three through windows, R5 blends. Outer corners R10.',
        'Two panels per vehicle. Keep pocket separate from through cuts.',
        'Confirm material, fits, tooling and load cases before machining.',
        'Use the matched DXF for full contour geometry.']):
        label(259,80-i*7,t,3.55)
    for x,a,b in [(20,'PART','G_Panel'),(108,'MODEL REV',rev),(212,'STOCK','6.35 mm'),(294,'SHEET','A3   /   mm'),(365,'QTY','2')]:
        label(x,35,a,3.5,True,green);label(x,20,b,5.4,True)
    c.showPage();c.save()
