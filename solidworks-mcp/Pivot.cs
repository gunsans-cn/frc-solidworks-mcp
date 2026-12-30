using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;
internal sealed class PivotSpec {
    internal double arm;
    internal PivotSpec(J a){arm=Precise.Read(a,"arm_length",148,132,165);}
    internal object Summary(){
        return new {profile="sensor_pivot",arm_length_mm=arm,axis_height_mm=116,yaw_deg=new[]{-60,60},pitch_deg=new[]{-15,30},
            scope="FRC camera bracket. Geometric stops, no actuator, retention, electronics or load validation."};
    }
}
internal sealed partial class Builder {
    const double Rad=Math.PI/180;
    static double[][] YStops(){double a=60*Rad+Math.Asin(12.0/101);
        return new[]{-a,a}.Select(u=>XY(-101*Math.Sin(u),101*Math.Cos(u))).ToArray();}
    static double[][] PStops(){double a=Math.Asin(18.0/28);
        return new[]{-15*Rad-a,30*Rad+a}.Select(u=>XY(28*Math.Cos(u),28*Math.Sin(u))).ToArray();}
    void PivotPlate(double left,double bottom,double right,double top){
        New(false);var origin=Datum();sk.AddToDB=false;Relation("sgFIXED",origin);
        Polygon(new[]{XY(left,bottom),XY(right,bottom),XY(right,top),XY(left,top)},origin,"R");
        Finish("Outline",.008);
        BeginCut();var bore=sk.CreateCircleByRadius(0,0,0,.00635);sk.AddToDB=false;
        Relation("sgFIXED",Center(bore));WithDims(()=>Dim("Pivot",.0127,.012,.012,'D',bore));Cut("Trunnion",0);
    }
    void PivotParts(PivotSpec p){
        Round("Base",.216,.012,.050);
        GroupDrill("StopSeats",8,YStops().ToList());
        GroupDrill("Mounts",6.6,new List<double[]>{XY(60,60),XY(-60,60),XY(-60,-60),XY(60,-60)});
        Register("P_Base",.12,.20,.29);
        Round("Post",.008,.042);Register("P_Post",.9,.29,.09);
        Round("Thrust",.080,.003,.050);Register("P_Thrust",.75,.5,.14);
        Round("Pilot",.05,.015,.034);Register("P_Pilot",.45,.54,.65);
        Round("Deck",.192,.010,.034);Register("P_Deck",.05,.35,.52);
        Stock("Tongue",16,30,8,0);Register("P_Tongue",.88,.53,.08);
        PivotPlate(-35,-91,35,36);
        GroupDrill("Pins",8,PStops().ToList());
        Rounds("Top",12,2,(x,y)=>Near(y,36));Register("P_Fork",.04,.34,.5);
        Round("Limit",.008,.022);Register("P_Limit",.89,.29,.09);
        Round("Axle",.0127,.168);Register("P_Axle",.59,.67,.75);
        PivotPlate(-22,-14,p.arm,14);
        Rounds("Tip",7,4,(x,y)=>true);
        GroupDrill("CrossBar",5.5,new List<double[]>{XY(p.arm-16,5),XY(p.arm-16,-5)});
        Register("P_Arm",.08,.52,.43);
        Stock("Bridge",112,32,20,0);
        GroupDrill("Sensor",4.5,new List<double[]>{XY(26,16),XY(86,16)});
        Register("P_Bridge",.89,.56,.16);
        FuelLog("Pivot parts verified");
    }
    MathTransform AxisX(double x,double y,double z){
        return (MathTransform)((IMathUtility)app.GetMathUtility()).CreateTransform(
           new double[]{0,1,0,0,0,1,1,0,0,x/1000,y/1000,z/1000,1,0,0,0});
    }
    void PivotX(string name,double x,double y,double z){
        var c=Place(name,x,y,z,false);c.Transform2=AxisX(x,y,z);
        Require(c.Select4(false,null,false),"Fix "+name);Assy.FixComponent();doc.ClearSelection2(true);
        Require(c.IsFixed()&&Near(Pose(c)[6],1),"X axis "+name);
    }
    void PivotGroups(PivotSpec p){
        New(true);
        Place("P_Deck",0,0,0,true);Place("P_Pilot",0,0,-15,true);
        Place("P_Tongue",-8,76,10,true);
        foreach(double x in new[]{-76.0,68})PivotX("P_Fork",x,0,101);
        foreach(double x in new[]{-76.0,54})foreach(var a in PStops())PivotX("P_Limit",x,a[0],101+a[1]);
        RecordGroup("P_Yaw",9,0);
        New(true);
        PivotX("P_Axle",-84,0,0);
        foreach(double x in new[]{-64.0,56})PivotX("P_Arm",x,0,0);
        Place("P_Bridge",-56,p.arm-32,-10,true);
        RecordGroup("P_Pitch",4,0);
    }
    static IComponent2 Child(IComponent2 parent,string k){
        return ((object[])parent.GetChildren()).Cast<IComponent2>().Where(c=>FuelKey(c)==k).OrderBy(c=>Pose(c)[9]).First();
    }
    void PivotTop(bool attachFrame=false){
        New(true);
        var b=Place("P_Base",0,0,0,true);
        foreach(var a in YStops())Place("P_Post",a[0],a[1],0,true);
        Place("P_Thrust",0,0,12,true);
        var yaw=Place("P_Yaw",0,0,15,false,false,true);
        Mate(Face(b,true,50),Face(Child(yaw,"P_Pilot"),true,50),true,0,false);
        Mate(Face(b,false,0),Face(Child(yaw,"P_Deck"),false,0),false,15,false);
        Require(doc.EditRebuild3(),"Yaw rebuild");CheckPosition(yaw,0,0,15);
        var pitch=Place("P_Pitch",0,0,116,false,false,true);
        var support=Child(yaw,"P_Fork");var axle=Child(pitch,"P_Axle");
        Mate(Face(support,true,12.7),Face(axle,true,12.7),true,0,false);
        Mate(Face(axle,false,0),Face(support,false,0),false,8,false);
        Require(doc.EditRebuild3(),"Pitch rebuild");CheckPosition(pitch,0,0,116);
        Require(ClashCount()==0,"Home clash");
        if(attachFrame)return;
        doc.ShowNamedView2("",7);doc.ViewZoomtofit2();Reopen(Save("FRC_SensorPivot"));
        FuelLog("Top assembly reopened");
    }
}
