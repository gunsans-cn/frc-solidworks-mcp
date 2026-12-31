using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed class VehicleSpec {
    internal const double arm=148,postX=-144,probeY=58,radius=3;
    internal readonly double height,postY;
    internal readonly GuideSpec guard;
    internal readonly bool drawings;
    internal readonly TransmissionSpec drive;
    internal VehicleSpec(J a,bool guarded=false,bool native=false,bool powered=false){
        if(powered)drive=new TransmissionSpec(a);
        drawings=native;
        if(guarded)guard=new GuideSpec(a);
        height=Precise.Read(a,"standoff",105,102,155);
        postY=Precise.Read(a,"mast_y",110,105,155);
    }
    internal double Lift{get{return height+6.35;}}
    // Conservative distance from a vertical cylinder to the horizontal projection
    // of the tilted arm and bridge boxes. Signed lower bound, not penetration.
    internal static double Bound(double yaw,double tilt,double y){
        double u=yaw*Math.PI/180,v=tilt*Math.PI/180;
        double X=Math.Cos(u)*postX+Math.Sin(u)*y,Y=-Math.Sin(u)*postX+Math.Cos(u)*y;
        double xGap=Math.Abs(X)-64;
        double yGap=Math.Max(Y-arm*Math.Cos(v),-22*Math.Cos(v)-Y)-14*Math.Abs(Math.Sin(v));
        return Math.Sqrt(Math.Pow(Math.Max(0,xGap),2)+Math.Pow(Math.Max(0,yGap),2))-radius;
    }
    internal static double Reach{get{return Math.Sqrt(arm*arm+64*64+14*14);}}
    // Linear interpolation between simultaneous start and end orientations.
    static void Segment(double t0,double t1,double y,List<double[]> rows){
        double half=(t1-t0)/2,m=t0+half;
        double distance=Bound(30+30*m,15*m,y);
        // Each rotation displaces any point by <= radius * radians.
        double lower=distance-Reach*45*Math.PI/180*half;
        if(lower>0||t1-t0<=1.0/512){
            rows.Add(new[]{t0,t1,lower});return;
        }
        Segment(t0,m,y,rows);Segment(m,t1,y,rows);
    }
    internal static object PathCheck(double y){
        var rows=new List<double[]>();Segment(0,1,y,rows);
        var uncertain=rows.Where(r=>r[2]<=0).ToArray();
        return new {post_y_mm=y,interval_count=rows.Count,
            unresolved=uncertain.Length,review_windows=uncertain.Select(r=>new[]{r[0],r[1]}).ToArray(),
            coarse_end_bounds_mm=new[]{Bound(30,0,y),Bound(60,15,y)},mid_bound_mm=Bound(45,7.5,y),
            lower_bound_mm=rows.Min(r=>r[2])};
    }
    internal object Summary(){
        return new {profile="vehicle_sweep",transmission=drive==null?null:drive.Summary(),native_sheets=drive!=null?new[]{"G_Panel","V_Pad","G_Hood","D_Shaft"}:drawings?new[]{"G_Panel","V_Pad","G_Hood"}:new string[0],guard=guard==null?null:guard.Summary(),standoff_mm=height,mast_y_mm=postY,mast_x_mm=postX,mast_radius_mm=radius,arm_length_mm=arm,
            battery_top_mm=166.878-Lift,tilt_floor_bound_mm=116-arm*Math.Sin(Math.PI/12)-14,
            arm_to_battery_vertical_bound_mm=116-arm*Math.Sin(Math.PI/12)-14-(166.878-Lift),
            mast_radial_bound_mm=Math.Sqrt(postX*postX+postY*postY)-Reach-radius,
            path_start_deg=new[]{30,0},path_end_deg=new[]{60,15},
            control=PathCheck(probeY),proposed=PathCheck(postY),
            scope="Position envelopes for the 148 mm arm, bridge, mast and battery only. Other pairs require CAD tests. Chassis is a concept layout. No event or load approval."};
    }
}
internal sealed partial class Builder {
    void ReloadFrame(TransmissionSpec drive){
        Guard();
        var list=(object[])app.GetDocuments();
        Require(list.Length==app.GetDocumentCount()&&list.Cast<IModelDoc2>().All(d=>owned.Contains(d)&&
            String.Equals(Path.GetDirectoryName(d.GetPathName()),folder,StringComparison.OrdinalIgnoreCase)),
            "Frame inventory changed");
        app.CloseAllDocuments(true);
        Require(!app.Visible&&app.GetDocumentCount()==0,"Private frame did not close");
        doc=null;sk=null;list=null;owned.Clear();
        GC.Collect();GC.WaitForPendingFinalizers();
        int err=0,warn=0;
        doc=app.OpenDoc6(Path.Combine(folder,"V_Chassis.SLDASM"),2,1,"",ref err,ref warn) as IModelDoc2;
        Require(err==0&&doc!=null,"Frame reopen "+err);
        owned.Add(doc);Guard();
        Assy.ResolveAllLightWeightComponents(false);
        Require(doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0&&JointCount()==(drive==null?18:37),"Frame rebuild");
        if(drive==null)VerifyModule(115,440,6.35,true,null,true);
        else{
            var samples=VerifyDrive(drive,true);
            File.WriteAllText(Path.Combine(folder,"chassis.json"),DetailJson.Serialize(new{
                parameters=drive.Summary(),parts=37,mates=37,samples,
                scope="Reopened V_Chassis; roller axes linked by angular mate. Vehicle level keeps chassis rigid."}));
        }
        FuelLog("Chassis reloaded and drive retested");
    }
    void VehicleFrame(VehicleSpec s){
        const double pitch=115,length=440;
        var files=new List<string>();var tests=new List<string>();
        Action<string,double,double,double> make=(name,od,depth,id)=>{
            Round(name,od/1000,depth/1000,id/1000);Save(name);
            CheckVolume(Math.PI*(od*od-id*id)*depth/4);
        };
        if(s.guard!=null){GuideParts(s.guard);GuardDriveParts(s.drive==null?0:s.drive.extension);if(s.drive!=null)TransmissionParts();}
        else{
            Plate(.115,.025,.06,.028575,.00635);CheckPitch(pitch,28.575);Save("Sideplate");
            make("Shaft",12.7,length+40,0);make("Roller",50,length,12.7);make("Support",28.575,6.35,12.7);
        }
        FrameParts(pitch,length,files,tests,make);
        if(s.guard!=null){
            GuardModule(true,s.drive);RecordGroup("V_Chassis",s.drive==null?30:37,s.drive==null?18:37);
            ReloadFrame(s.drive);
        }else{
            Assemble(pitch,length,12.7,6.35,true);
            VerifyModule(pitch,length,6.35,true);RecordGroup("V_Chassis",27,18);
        }
        Round("Riser",.016,s.height/1000,.0066);Register("V_Riser",.12,.56,.52);
        New(false);var origin=Datum();sk.AddToDB=false;Relation("sgFIXED",origin);
        Polygon(new[]{XY(-80,-80),XY(80,-80),XY(80,80),XY(-80,80)},origin,"Pad");
        Finish("Pad",.00635);
        Rounds("Corners",10,4,(x,y)=>true);
        GroupDrill("Mounts",6.6,new List<double[]>{XY(-60,-60),XY(60,-60),XY(-60,60),XY(60,60)});
        CheckVolume((160*160-(4-Math.PI)*100-4*Math.PI*3.3*3.3)*6.35);
        Register("V_Pad",.34,.43,.54);
        Round("Witness",.006,(s.Lift+220)/1000);Register("V_Mast",.86,.16,.1);
        FuelLog("Frame ready");
    }
    void ReloadVehicleGroups(){
        // Start the upper-level assembly from saved native references only.
        UnloadSample();
        foreach(string name in new[]{"V_Chassis","P_Yaw","P_Pitch","P_Base","P_Thrust","P_Post","V_Mast","V_Pad","V_Riser"}){
            int kind=name=="V_Chassis"||name=="P_Yaw"||name=="P_Pitch"?2:1;
            string file=Path.Combine(folder,name+(kind==2?".SLDASM":".SLDPRT"));
            int err=0,warn=0;
            doc=app.OpenDoc6(file,kind,1,"",ref err,ref warn) as IModelDoc2;
            Require(err==0&&doc!=null&&String.Equals(doc.GetPathName(),file,StringComparison.OrdinalIgnoreCase),"Group reopen "+name);
            owned.Add(doc);Guard();
            if(kind==2){
                Assy.ResolveAllLightWeightComponents(false);
                var children=FuelComponents(false);
                Require(children.Length==(name=="V_Chassis"?37:name=="P_Yaw"?9:4),"Missing components "+name);
                foreach(var c in children)Require(c.GetModelDoc2()!=null&&c.GetSuppression2()==2&&
                    String.Equals(Path.GetDirectoryName(c.GetPathName()),folder,StringComparison.OrdinalIgnoreCase),"External component "+c.Name2);
            }
        }
        FuelLog("Verified saved chassis, yaw and pitch references");
    }
    void VehicleAttach(VehicleSpec s){
        if(s.drive!=null)ReloadVehicleGroups();
        PivotTop(true);FuelLog("Top pivot solved");
        var body=Place("V_Chassis",0,0,0,false,false,true);
        body.Transform2=(MathTransform)((IMathUtility)app.GetMathUtility()).CreateTransform(
            new double[]{1,0,0,0,0,1,0,-1,0,-.310,.225,(26.825-s.Lift)/1000,1,0,0,0});
        Require(body.Select4(false,null,false),"Select chassis");Assy.FixComponent();doc.ClearSelection2(true);
        foreach(double x in new[]{-60.0,60})foreach(double y in new[]{-60.0,60})Place("V_Riser",x,y,-s.Lift,true);
        Place("V_Pad",0,0,-6.35,true);
        Place("V_Mast",VehicleSpec.postX,s.postY,-s.Lift,true);
        Require(doc.ForceRebuild3(false)&&JointCount()==4,"Initial vehicle rebuild");
        PivotClashes(new string[0]);FuelLog("Top assembly clear at home");
        doc.ShowNamedView2("",7);doc.ViewZoomtofit2();
        Reopen(Save("FRC_VehicleSweep"));FuelLog("Vehicle assembly reopened");
    }
    void SetMast(IComponent2 mast,VehicleSpec s,double y){
        Guard();
        Require(mast.Select4(false,null,false),"Select mast");Assy.UnfixComponent();doc.ClearSelection2(true);
        mast.Transform2=Transform(VehicleSpec.postX,y,-s.Lift,0);
        Require(mast.Select4(false,null,false),"Fix mast");Assy.FixComponent();doc.ClearSelection2(true);
        Require(doc.EditRebuild3()&&mast.IsFixed(),"Reset mast");CheckPosition(mast,VehicleSpec.postX,y,-s.Lift);
    }
    internal static object VehicleBuild(string dir,VehicleSpec v){
        string manifest=null;
        using(var b=new Builder(dir)){
            var p=new PivotSpec(new J());
            try{
                b.FuelLog("Start vehicle build");
                b.VehicleFrame(v);b.PivotParts(p);b.PivotGroups(p);b.VehicleAttach(v);b.VerifyPivot(p,v);
                if(v.drawings)manifest=b.MakeDrawings(v.guard.radius,v.drive);
            }catch(Exception e){
                b.FuelLog("Incomplete: "+e.Message);
                throw;
            }
        }
        return new {drawings=manifest,model=v.drive!=null?"integrated_vehicle":v.drawings?"vehicle_drawings":v.guard==null?"vehicle_sweep":"guard_vehicle",parameters=v.Summary(),primary=Path.Combine(dir,"FRC_VehicleSweep.SLDASM"),samples=25};
    }
}
