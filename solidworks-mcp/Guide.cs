using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed class GuideSpec {
    internal const double thickness=3.175,gap=.25,depth=2,plate=6.35,fit=1.75;
    internal readonly double radius;
    internal double Width{get{return 450+2*fit;}}
    internal GuideSpec(J a){radius=Precise.Read(a,"inner_radius",112,108,114);}
    internal object Summary(){
        return new {profile="roller_guard",inner_radius_mm=radius,thickness_mm=thickness,span_mm=Width,
            included_angle_deg=86,groove_angle_deg=88,groove_width_mm=thickness+gap*2,
            groove_depth_mm=depth,remaining_floor_mm=plate-depth,engagement_mm=fit,
            radial_clearance_mm=gap,end_clearance_mm=depth-fit,neutral_arc_estimate_mm=(radius+thickness/2)*86*Math.PI/180,
            roller_radial_clearance_lower_mm=radius-Math.Sqrt(57.5*57.5+30*30)-25,
            tie_clearance_lower_mm=Math.Sqrt(50*50+117*117)-8-radius-thickness,
            scope="FRC roller guard, cylindrical section and blind seats. Developed length assumes neutral axis at half thickness. Forming, loads and retention need validation."};
    }
}
internal sealed partial class Builder{
    void ShellProfile(double r,double t,double angle,double depth,bool slot){
        if(slot)BeginCut();else New(false);
        double k=Math.Sin(angle*Rad),v=Math.Cos(angle*Rad);
        var arcs=new ISketchArc[2];
        var ends=new ISketchPoint[2,2];
        for(int i=0;i<2;i++){
            double q=(r+i*t)/1000;
            arcs[i]=sk.Create3PointArc(q*k,q*v,0,-q*k,q*v,0,0,q,0) as ISketchArc;
            Require(arcs[i]!=null,"Shell arc");
            var a=(ISketchPoint)arcs[i].GetStartPoint2();
            var b=(ISketchPoint)arcs[i].GetEndPoint2();
            ends[i,0]=a.X<b.X?a:b;ends[i,1]=a.X<b.X?b:a;
        }
        var lines=new ISketchLine[2];
        for(int j=0;j<2;j++){
            var a=ends[0,j];var b=ends[1,j];
            lines[j]=(ISketchLine)sk.CreateLine(a.X,a.Y,0,b.X,b.Y,0);
        }
        sk.AddToDB=false;
        Relation("sgFIXED",Center(arcs[0]));
        if(!Shared(Center(arcs[0]),Center(arcs[1])))Relation("sgCONCENTRIC",arcs[0],arcs[1]);
        for(int j=0;j<2;j++){
            Together(ends[0,j],(ISketchPoint)lines[j].GetStartPoint2());
            Together(ends[1,j],(ISketchPoint)lines[j].GetEndPoint2());
            Relation("sgHORIZONTALPOINTS2D",ends[j,0],ends[j,1]);
        }
        WithDims(()=>{
            for(int i=0;i<2;i++){
                double q=(r+i*t)/1000;
                Dim("Curve"+i,2*q,.022+.023*i,q+.02,'D',arcs[i]);
                Dim("Span"+i,2*q*k,0,q+.032+i*.01,'X',ends[i,0],ends[i,1]);
            }
        });
        if(slot)Cut("Seat",depth);else Finish("Guard",depth/1000);
        string suffix=slot?"@SK_Seat":"@Layout";
        Link("Curve1"+suffix,Ref("Curve0"+suffix)+" + "+N(2*t)+"mm");
        for(int i=0;i<2;i++)Link("Span"+i+suffix,Ref("Curve"+i+suffix)+" * "+N(k));
        Health("Shell links");
    }
    object ReadShell(string label,double r,double t,double angle,double depth,bool slot){
        Require(doc.ForceRebuild3(false),"Rebuild "+label);Health(label);
        var body=Solid();
        var rows=CylinderData(((object[])body.GetFaces()).Cast<IFace2>().ToArray());
        MatchCylinder(rows,0,0,r*2,0,depth);
        MatchCylinder(rows,0,0,(r+t)*2,0,depth);
        if(!slot){
            CheckVolume((2*r+t)*t*angle*Rad*depth);
            Require(Near(Extreme(body,1,1),r+t)&&Near(Extreme(body,0,1),(r+t)*Math.Sin(angle*Rad)),"Guard extent");
        }else{
            foreach(double x in new[]{-57.5,57.5})MatchCylinder(rows,x,30,28.575,0,6.35);
            foreach(double x in new[]{-50.0,50})MatchCylinder(rows,x,117,5.5,0,6.35);
            Require(rows.Count(c=>Near(c.d,3)&&Near(c.end,depth))==4,"Groove ends");
            Require(rows.Count(c=>Near(c.d,10)&&Near(c.end,6.35))==13,"Lightening radii");
        }
        int n=0;
        for(IFeature f=doc.FirstFeature() as IFeature;f!=null;f=f.GetNextFeature() as IFeature)
            if(f.GetTypeName2()=="ProfileFeature"){
                Require(((ISketch)f.GetSpecificFeature2()).GetConstrainedStatus()==3,"Sketch "+f.Name);n++;
            }
        Require(n==(slot?5:1),"Sketch count "+n);
        return new {state=label,inner_radius_mm=r,outer_radius_mm=r+t,depth_mm=depth,volume_mm3=Volume(),sketches=n,equations=doc.GetEquationMgr().GetCount()};
    }
    internal static double[][] GOutline={XY(-91.5,0),XY(91.5,0),XY(91.5,100),XY(67,132),XY(-67,132),XY(-91.5,100)};
    internal static double[][][] GWindows(){
        var side=new[]{XY(73,57),XY(66,76),XY(42,90),XY(24,90),XY(40,57)};
        return new[]{new[]{XY(-32,10),XY(32,10),XY(0,86)},side,side.Reverse().Select(q=>XY(-q[0],q[1])).ToArray()};
    }
    double GuidePlate(GuideSpec s){
        New(false);var zero=Datum();sk.AddToDB=false;Relation("sgFIXED",zero);
        Polygon(GOutline,zero,"P");Finish("Blank",.00635);
        Rounds("Outline",10,6,(x,y)=>true);
        GroupDrill("Bearings",28.575,new List<double[]>{XY(-57.5,30),XY(57.5,30)});
        GroupDrill("Ties",5.5,new List<double[]>{XY(-50,117),XY(50,117)});
        double inner=s.radius-GuideSpec.gap,thick=GuideSpec.thickness+2*GuideSpec.gap;
        ShellProfile(inner,thick,44,GuideSpec.depth,true);
        Rounds("GrooveEnds",1.5,4,(x,y)=>Near(Math.Sqrt(x*x+y*y),inner)||Near(Math.Sqrt(x*x+y*y),inner+thick));
        double baseline=Volume();FuelLog("Groove built");
        BeginCut();zero=Datum();sk.AddToDB=false;Relation("sgFIXED",zero);
        var windows=GWindows();
        for(int i=0;i<3;i++)Polygon(windows[i],zero,"W"+i+"_");
        Cut("Relief",0);
        Rounds("Blends",5,13,(x,y)=>windows.SelectMany(w=>w).Any(q=>Near(x,q[0])&&Near(y,q[1])));
        Require(Volume()<baseline,"No material removed");return baseline;
    }
    List<object> TestGuide(GuideSpec s,bool slot){
        var tests=new List<object>();string id=slot?"Curve0@SK_Seat":"Curve0@Layout";
        double q=s.radius-(slot?GuideSpec.gap:0);
        Action<string,double> test=(st,r)=>tests.Add(ReadShell(st,r,GuideSpec.thickness+(slot?2*GuideSpec.gap:0),slot?44:43,slot?GuideSpec.depth:s.Width,slot));
        double next=q+(s.radius>=113?-1:1);
        test("reopen",q);CornerChange(id,2*next);test("changed",next);
        CornerChange(id,2*q);test("restored",q);
        FuelLog("Verified radius edit "+id);return tests;
    }
    void GuideParts(GuideSpec s){
        ShellProfile(s.radius,GuideSpec.thickness,43,s.Width,false);
        Paint(.06,.58,.60);doc.ViewZoomtofit2();Reopen(Save("G_Hood"));
        var hood=TestGuide(s,false);
        double baseline=GuidePlate(s);
        Paint(.03,.31,.53);doc.ViewZoomtofit2();Reopen(Save("G_Panel"));
        var panel=TestGuide(s,true);
        var final=Volume();
        File.WriteAllText(Path.Combine(folder,"guard.json"),DetailJson.Serialize(new {spec=s.Summary(),hood,panel,
            before_mm3=baseline,after_mm3=final,reduction_percent=100*(1-final/baseline),outline=GOutline,windows=GWindows()}));
    }
}
