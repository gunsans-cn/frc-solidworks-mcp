using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;

internal sealed partial class Builder{
    // The catalog bearing is represented by its functional mounting envelope.
    void FlangeEnvelope(){
        Round("Bearing",.031115,.0079375,.01375);
        BeginCut();
        var a=sk.CreateCircleByRadius(0,0,0,.028575/2);
        var b=sk.CreateCircleByRadius(0,0,0,.018);
        sk.AddToDB=false;Relation("sgFIXED",Center(a));Relation("sgCONCENTRIC",a,b);
        WithDims(()=>{
            Dim("Seat",.028575,.018,.012,'D',a);
            Dim("Clear",.036,.015,.022,'D',b);
        });
        Cut("Flange",6.35);
        CheckVolume(VCircle(28.575)*6.35+VCircle(31.115)*1.5875-VCircle(13.75)*7.9375);
        Register("G_REV1916",.54,.62,.72);
    }
    void GuideShaft(double extension){
        // Demonstration rounded hex: six flats inscribed into a 13.70 mm blank.
        Round("Shaft",.01370,(480+extension)/1000);
        BeginCut();var origin=Datum();sk.AddToDB=false;Relation("sgFIXED",origin);
        for(int i=0;i<6;i++){
            double a=(30+60*i)*Rad,c=Math.Cos(a),s=Math.Sin(a);
            Func<double,double,double[]> p=(x,y)=>XY(x*c-y*s,x*s+y*c);
            Polygon(new[]{p(6.35,-3),p(8,-3),p(8,3),p(6.35,3)},origin,"F"+i+"_");
        }
        Cut("DriveFlats",0);
        double r=6.85,d=6.35;
        CheckVolume((Math.PI*r*r-6*(r*r*Math.Acos(d/r)-d*Math.Sqrt(r*r-d*d)))*(480+extension));
        Register(extension==0?"Shaft":"D_Shaft",.75,.55,.18);
    }
    void GuardDriveParts(double extension=0){
        FlangeEnvelope();GuideShaft(extension);
        Round("Roller",.05,.44);KeyHex(12.8);
        CheckVolume((VCircle(50)-Math.Sqrt(3)*.5*Sq(12.8))*440);
        Register("Roller",.92,.54,.09);
        Round("Tie",.016,.450,.0052);Register("G_Tie",.2,.33,.46);
        FuelLog("Bearing envelope, shaft, roller and stays ready");
    }
    IComponent2 FlipGuide(string name,double x,double y,double z){
        var c=Place(name,x,y,z,false);
        c.Transform2=(MathTransform)((IMathUtility)app.GetMathUtility()).CreateTransform(
            new double[]{-1,0,0,0,1,0,0,0,-1,x/1000,y/1000,z/1000,1,0,0,0});
        Require(c.Select4(false,null,false),"Flip "+name);
        Assy.FixComponent();doc.ClearSelection2(true);
        Require(c.IsFixed()&&Near(Pose(c)[8],-1),"Facing "+name);
        return c;
    }
    void GuardModule(bool chassis,TransmissionSpec t=null){
        double extra=t==null?0:t.extension;
        New(true);
        FlipGuide("G_Panel",57.5,-30,6.35);Place("G_Panel",57.5,-30,456.35,true);
        Place("G_Hood",57.5,-30,4.6,true);
        foreach(double x in new[]{7.5,107.5})Place("G_Tie",x,87,6.35,true);
        foreach(double x in new[]{0.0,115}){
            FlipGuide("G_REV1916",x,0,6.35);
            var back=Place("G_REV1916",x,0,456.35,true);
            var shaft=Place(t==null?"Shaft":"D_Shaft",x,0,-8.65-extra,false);
            var roller=Place("Roller",x,0,11.35,false);
            Mate(Face(back,true,13.75),Face(shaft,true,13.70),true,0,false);
            Mate(Face(back,false,0),Face(shaft,false,480+extra),false,15,false);
            RigidPair(shaft,roller,13.7,20+extra,50);
            if(t!=null)AttachPulley(shaft,x,-8.65-extra);
            Require(doc.EditRebuild3(),"Drive rebuild");
            CheckPosition(shaft,x,0,-8.65-extra);CheckPosition(roller,x,0,11.35);
        }
        if(t!=null)Couple();
        if(chassis)Chassis(115,440);
        Require(doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0,"Guard assembly rebuild");
        doc.ShowNamedView2("",7);doc.ViewZoomtofit2();
        if(t!=null)VerifyDrive(t,chassis);
        else VerifyModule(115,440,6.35,chassis,null,true);
        FuelLog("Drive solved and checked");
    }
}
