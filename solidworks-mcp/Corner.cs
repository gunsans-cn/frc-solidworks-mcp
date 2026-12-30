using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;

internal sealed partial class Builder {
    const double AxisC=66.675,LegW=25.4,Blend=11.7164402;
    void CornerBase(double len,double t,double radius){
        New(false);
        var p=Datum();sk.AddToDB=false;Relation("sgFIXED",p);
        Polygon(new[]{XY(0,0),XY(len,0),XY(len,LegW),XY(LegW,LegW),XY(LegW,len),XY(0,len)},p,"P");
        Finish("CornerBlank",t/1000);
        Link("XP3@Layout",Ref("XP2@Layout"));
        Link("YP5@Layout",Ref("XP2@Layout"));
        Link("YP6@Layout",Ref("XP2@Layout"));
        foreach(var v in new[]{"XP4","YP4","XP5"}) Link(v+"@Layout",Ref("YP3@Layout"));
        Health("L legs");
        Rounds("EndRounds",9.525,4,(x,y)=>Near(x,len)||Near(y,len));
        Rounds("Heel",6.35,1,(x,y)=>Near(x,0)&&Near(y,0));
        BeginCut();p=Datum();
        var a=sk.CreateCircleByRadius(AxisC/1000,AxisC/1000,0,radius/1000);
        sk.AddToDB=false;Relation("sgFIXED",p);
        WithDims(()=>{
            Locate(p,Center(a),AxisC,AxisC,"C");
            Dim("Opening",2*radius/1000,.11,.11,'D',a);
        });
        Cut("SwingClearance",0);
        Rounds("TangentBlend",Blend,2,(x,y)=>(Near(y,LegW)&&x>85&&x<120)||(Near(x,LegW)&&y>85&&y<120));
    }
    void CornerHoles(string name,double length,double diameter,double depth){
        BeginCut();var p=Datum();double a=12.7,b=114.3,e=length-a;
        var xy=new[]{XY(a,a),XY(b,a),XY(e,a),XY(a,b),XY(a,e)};
        var holes=xy.Select(v=>(object)sk.CreateCircleByRadius(v[0]/1000,v[1]/1000,0,diameter/2000)).ToArray();
        sk.AddToDB=false;Relation("sgFIXED",p);
        WithDims(()=>{
            for(int i=0;i<holes.Length;i++){
                Locate(p,Center(holes[i]),xy[i][0],xy[i][1],"H"+i);
                if(i==0)Dim("Hole",diameter/1000,.018,.018,'D',holes[0]);
                else Relation("sgSAMELENGTH",holes[i],holes[0]);
            }
        });
        Cut(name,depth);
        string f="@SK_"+name;
        if(depth==0){
            foreach(string k in new[]{"YH0","YH1","YH2","XH3","XH4"})Link(k+f,Ref("XH0"+f));
            Link("YH3"+f,Ref("XH1"+f));
            Link("XH2"+f,Ref("XP2@Layout")+" - "+Ref("XH0"+f));
            Link("YH4"+f,Ref("XH2"+f));
        }else{
            foreach(string k in new[]{"XH","YH"})for(int i=0;i<5;i++)Link(k+i+f,Ref(k+i+"@SK_Mounts"));
        }
        Health(name+" links");
    }
    void CornerPockets(double length,double radius,double wall,double depth){
        BeginCut();var p=Datum();sk.AddToDB=false;Relation("sgFIXED",p);
        double offset=radius+wall; ISketchArc master=null;
        foreach(bool flip in new[]{false,true}){
            for(int i=0;i<3;i++){
                bool first=i==0,end=i==2;
                double lo=5.08,hi=first?16:(end?20.32:11.5),x=first?20:(end?122:106.5);
                Func<double,double> at=y=>end?length-20.4:AxisC+(first?-1:1)*Math.Sqrt(offset*offset-(y-AxisC)*(y-AxisC));
                Func<double,double,double[]> point=(u,v)=>flip?XY(v,u):XY(u,v);
                double[][] pts={point(x,lo),point(at(lo),lo),point(at(hi),hi),point(x,hi)};
                string prefix=(flip?"V":"U")+i;
                if(end){
                    Polygon(pts,p,prefix);
                    string axis=flip?"Y":"X",suffix="@SK_Relief";
                    linksForEnd.Add(axis+prefix+"2"+suffix);
                    linksForEnd.Add(axis+prefix+"3"+suffix);
                    continue;
                }
                var mid=point(at((hi+lo)/2),(hi+lo)/2);
                sk.AddToDB=true;
                var starts=new ISketchPoint[4];var ends=new ISketchPoint[4];
                ISketchArc arc=null;
                for(int j=0;j<4;j++){
                    var a=pts[j];var b=pts[(j+1)%4];
                    if(j==1){
                        arc=(ISketchArc)sk.Create3PointArc(a[0]/1000,a[1]/1000,0,b[0]/1000,b[1]/1000,0,mid[0]/1000,mid[1]/1000,0);
                        Require(arc!=null,"Relief arc");
                        starts[j]=(ISketchPoint)arc.GetStartPoint2();ends[j]=(ISketchPoint)arc.GetEndPoint2();
                        if(!Near(starts[j].X*1000,a[0])||!Near(starts[j].Y*1000,a[1])){
                            var temp=starts[j];starts[j]=ends[j];ends[j]=temp;
                        }
                    }else{
                        var l=(ISketchLine)sk.CreateLine(a[0]/1000,a[1]/1000,0,b[0]/1000,b[1]/1000,0);
                        starts[j]=(ISketchPoint)l.GetStartPoint2();ends[j]=(ISketchPoint)l.GetEndPoint2();
                    }
                }
                sk.AddToDB=false;
                for(int j=0;j<4;j++){
                    var a=ends[(j+3)%4];var b=starts[j];
                    if(!((int[])a.GetID()).SequenceEqual((int[])b.GetID()))Relation("sgCOINCIDENT",a,b);
                }
                WithDims(()=>{
                    Locate(p,starts[0],pts[0][0],pts[0][1],prefix+"A");
                    Locate(p,starts[3],pts[3][0],pts[3][1],prefix+"D");
                    if(master==null)Locate(p,Center(arc),AxisC,AxisC,"UC");
                    else if(!((int[])Center(arc).GetID()).SequenceEqual((int[])Center(master).GetID()))
                        Relation("sgCONCENTRIC",master,arc);
                    Relation(flip?"sgVERTICALPOINTS2D":"sgHORIZONTALPOINTS2D",starts[0],starts[1]);
                    Relation(flip?"sgVERTICALPOINTS2D":"sgHORIZONTALPOINTS2D",starts[2],starts[3]);
                    if(master==null){Dim("ReliefOD",2*offset/1000,.06,.04,'D',arc);master=arc;}
                    else Relation("sgSAMELENGTH",master,arc);
                });
            }
        }
        Cut("Relief",depth);
        foreach(var d in linksForEnd)Link(d,Ref("XP2@Layout")+" - 20.4mm");
        Link("ReliefOD@SK_Relief",Ref("Opening@SK_SwingClearance")+" + "+N(wall*2)+"mm");
        foreach(var axis in new[]{"X","Y"}) Link(axis+"UC@SK_Relief",Ref(axis+"C@SK_SwingClearance"));
        Health("Relief offsets");
        Rounds("PocketFillets",2,24,(x,y)=>Math.Min(x,y)>5&&Math.Min(x,y)<20.35&&Math.Max(x,y)>=19.99&&Math.Max(x,y)<=length-20.3);
    }
    readonly List<string> linksForEnd=new List<string>();
    internal void Corner(double length,double t,double radius,double wall,double depth){
        CornerBase(length,t,radius);
        CornerHoles("Mounts",length,5.08,0);
        CornerHoles("Counterbores",length,8.128,3.2);
        CornerPockets(length,radius,wall,depth);
        BreakEdges("BoreLead",5.08,.3,5,(x,y,z)=>Near(z,t));
        doc.ViewZoomtofit2();
    }
}
