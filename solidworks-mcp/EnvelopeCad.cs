using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;

internal sealed partial class Builder {
    static bool Shared(ISketchPoint a,ISketchPoint b){return ((int[])a.GetID()).SequenceEqual((int[])b.GetID());}
    void Together(ISketchPoint a,ISketchPoint b){if(!Shared(a,b))Relation("sgCOINCIDENT",a,b);}
    void TangentOutline(Envelope s,bool cut=false){
        if(cut)BeginCut();else New(false);
        var origin=Datum();
        int count=s.arcs.Count;
        var arcs=new ISketchArc[count];
        var lines=new ISketchLine[count];
        for(int j=0;j<count;j++){
            var a=s.arcs[j];var p=a.start;var q=a.end;var m=a.mid;
            arcs[j]=sk.Create3PointArc(p.x/1000,p.y/1000,0,q.x/1000,q.y/1000,0,m.x/1000,m.y/1000,0) as ISketchArc;
            Require(arcs[j]!=null,"Outer arc "+j);
            var b=s.arcs[(j+1)%count].start;
            lines[j]=sk.CreateLine(q.x/1000,q.y/1000,0,b.x/1000,b.y/1000,0) as ISketchLine;
            Require(lines[j]!=null,"Outer tangent "+j);
        }
        sk.AddToDB=false;Relation("sgFIXED",origin);
        for(int j=0;j<count;j++){
            var p=s.arcs[j].start;
            var a=(ISketchPoint)arcs[j].GetStartPoint2();var b=(ISketchPoint)arcs[j].GetEndPoint2();
            bool reverse=!(Near(a.X*1000,p.x)&&Near(a.Y*1000,p.y));
            var prev=lines[(j+count-1)%count];
            Together((ISketchPoint)prev.GetEndPoint2(),reverse?b:a);
            Together((ISketchPoint)lines[j].GetStartPoint2(),reverse?a:b);
        }
        for(int j=0;j<count;j++){
            Relation("sgTANGENT",arcs[j],lines[j]);
            Relation("sgTANGENT",lines[j],arcs[(j+1)%count]);
        }
        var master=new Dictionary<int,ISketchArc>();
        WithDims(()=>{
            for(int j=0;j<count;j++){
                int i=s.arcs[j].hole;var h=s.holes[i];var pt=h.center;
                if(master.ContainsKey(i)){
                    if(!Shared(Center(master[i]),Center(arcs[j])))Relation("sgCONCENTRIC",master[i],arcs[j]);
                    Relation("sgSAMELENGTH",master[i],arcs[j]);
                }else{
                    master.Add(i,arcs[j]);
                    Locate(origin,Center(arcs[j]),pt.x,pt.y,"P"+i);
                    var mid=s.arcs[j].mid;
                    Dim("Pad"+i,2*h.radius_mm/1000,mid.x/1000,mid.y/1000,'D',arcs[j]);
                }
            }
        });
        if(cut)Cut("BeltInside",0);else Finish("TangentBlank",s.t/1000);
    }
    void DrillLayout(Envelope s){
        BeginCut();var p=Datum();
        var circles=s.holes.Select(h=>(object)sk.CreateCircleByRadius(h.center.x/1000,h.center.y/1000,0,h.diameter_mm/2000)).ToArray();
        sk.AddToDB=false;Relation("sgFIXED",p);
        WithDims(()=>{
            for(int i=0;i<circles.Length;i++){
                var h=s.holes[i];var c=h.center;
                Locate(p,Center(circles[i]),c.x,c.y,"H"+i);
                Dim("Bore"+i,h.diameter_mm/1000,(c.x+8)/1000,(c.y+9)/1000,'D',circles[i]);
            }
        });
        Cut("Drill",0);
        foreach(int i in s.arcs.Select(a=>a.hole).Distinct()){
            var h=s.holes[i];
            if(h.center.x!=0)Link("XH"+i+"@SK_Drill",Ref("XP"+i+"@Layout"));
            if(h.center.y!=0)Link("YH"+i+"@SK_Drill",Ref("YP"+i+"@Layout"));
            Link("Bore"+i+"@SK_Drill",Ref("Pad"+i+"@Layout")+" - "+N(h.rim_mm*2)+"mm");
        }
        Health("Hole links");
    }
    internal void EnvelopePlate(Envelope s){
        TangentOutline(s);
        DrillLayout(s);
        if(s.windows.Count==0)return;
        BeginCut();var p=Datum();sk.AddToDB=false;Relation("sgFIXED",p);
        int i=0;
        foreach(var win in s.windows){
            var pts=win.corners.Select(v=>v.XY()).ToArray();
            Polygon(pts,p,"W"+(i++)+"P");
        }
        Cut("Windows",s.depth);
        var corners=s.windows.SelectMany(v=>v.corners).ToArray();
        Rounds("WindowBlends",s.fillet,corners.Length,(x,y)=>corners.Any(v=>Near(x,v.x)&&Near(y,v.y)));
        doc.ViewZoomtofit2();
    }
}
