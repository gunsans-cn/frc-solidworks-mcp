using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
internal sealed partial class Builder{
    static double RectPin(double x,double y,double left,double right,double bottom,double top){
        double u=Math.Max(left-x,x-right),v=Math.Max(bottom-y,y-top);
        return Math.Sqrt(Math.Pow(Math.Max(0,u),2)+Math.Pow(Math.Max(0,v),2))+Math.Min(Math.Max(u,v),0)-4;
    }
    static double StopGap(bool yaw,double r,double arm){
        double c=Math.Cos(r),s=Math.Sin(r);
        return (yaw?YStops():PStops()).Min(a=>{
            double x=c*a[0]+s*a[1],y=-s*a[0]+c*a[1];
            return yaw?RectPin(x,y,-8,8,76,106):RectPin(x,y,-22,arm,-14,14);
        });
    }
    List<object> PivotClashes(string[] expected){
        var m=Assy.InterferenceDetectionManager;
        try{
            m.TreatCoincidenceAsInterference=false;
            m.TreatSubAssembliesAsComponents=false;
            var hits=m.GetInterferences() as object[]??new object[0];
            var results=new List<object>();
            Require(m.GetInterferenceCount()==hits.Length,"Missing interference details");
            foreach(IInterference hit in hits){
                var pair=((object[])hit.Components).Cast<IComponent2>().ToArray();
                var names=pair.Select(c=>c.Name2).ToArray();
                Require(expected.Length>0&&expected.All(k=>pair.Any(c=>FuelKey(c)==k)),"Unexpected collision "+string.Join(" / ",names));
                results.Add(new {components=names,volume_mm3=hit.Volume*1e9});
            }
            Require(results.Count==(expected.Length==0?0:expected[0]=="P_Arm"?2:1),"Unexpected clash count "+results.Count);
            return results;
        }finally{m.Done();}
    }
    void VerifyPivot(PivotSpec p,VehicleSpec vSpec=null){
        bool vehicle=vSpec!=null,guarded=vehicle&&vSpec.guard!=null,powered=vehicle&&vSpec.drive!=null;
        var all=FuelComponents(false);var top=FuelComponents(true);
        Require(top.Length==(vehicle?13:6)&&all.Length==(vehicle?(powered?63:guarded?56:53):19)&&JointCount()==4,"Assembly counts");
        foreach(var i in all)Require(i.GetSuppression2()==2&&i.GetModelDoc2()!=null&&String.Equals(Path.GetDirectoryName(i.GetPathName()),folder,StringComparison.OrdinalIgnoreCase),"External reference "+i.Name2);
        var yaw=top.Single(c=>FuelKey(c)=="P_Yaw");var pitch=top.Single(c=>FuelKey(c)=="P_Pitch");
        Require(!yaw.IsFixed()&&!pitch.IsFixed(),"Axis locked");
        var samples=new List<object>();
        var cases=(from u in new[]{-60,-30,0,30,60} from v in new[]{-15,0,15,30} select XY(u,v)).ToList();
        IComponent2 mast=null;
        if(vehicle){
            mast=top.Single(c=>FuelKey(c)=="V_Mast");
            var frame=top.Single(c=>FuelKey(c)=="V_Chassis");
            var pos=Pose(Child(frame,"BatteryEnvelope"));
            Require(frame.IsFixed()&&Near(pos[9]*1000,-105)&&Near(pos[10]*1000,200)&&Near(pos[11]*1000,-vSpec.Lift),"Battery pose");
            CheckPosition(mast,VehicleSpec.postX,vSpec.postY,-vSpec.Lift);
            cases.InsertRange(0,new[]{XY(30,0),XY(45,7.5),XY(60,15)});
            cases.Add(XY(45,7.5));cases.Add(XY(0,0));
            SetMast(mast,vSpec,VehicleSpec.probeY);
        }else cases.AddRange(new[]{XY(-61,0),XY(61,0),XY(0,-16),XY(0,31),XY(0,0)});
        foreach(var pair in cases){
            Guard();
            bool control=vehicle&&samples.Count<3;
            if(vehicle&&samples.Count==3)SetMast(mast,vSpec,vSpec.postY);
            double u=pair[0]*Rad,v=pair[1]*Rad,a=Math.Cos(u),b=Math.Sin(u),c=Math.Cos(v),d=Math.Sin(v);
            Require(yaw.SetTransformAndSolve2(Transform(0,0,15,u)),"yaw");
            var arr=new double[]{a,b,0,-b*c,a*c,d,b*d,-a*d,c,0,0,.116,1,0,0,0};
            var tr=(MathTransform)((IMathUtility)app.GetMathUtility()).CreateTransform(arr);
            Require(pitch.SetTransformAndSolve2(tr)&&doc.EditRebuild3(),"pitch");
            var y=Pose(yaw);var t=Pose(pitch);
            Require(Math.Abs(y[0]-a)+Math.Abs(y[1]-b)<1e-6&&Enumerable.Range(0,12).All(j=>Math.Abs(t[j]-arr[j])<1e-7),"Pose mismatch "+pair[0]+"/"+pair[1]);
            var q=Pose(Child(pitch,"P_Bridge"));
            double k=p.arm-32;
            var target=new[]{-56*a-k*b*c-10*b*d,-56*b+k*a*c+10*a*d,116+k*d-10*c};
            Require(Enumerable.Range(0,3).All(j=>Math.Abs(q[j+9]*1000-target[j])<.001),"Bridge motion");
            var expected=Math.Abs(pair[0])>60?new[]{"P_Tongue","P_Post"}:pair[1]<-15||pair[1]>30?new[]{"P_Arm","P_Limit"}:new string[0];
            if(control&&samples.Count==1)expected=new[]{"V_Mast","P_Arm"};
            var hits=PivotClashes(expected);
            double gy=StopGap(true,u,p.arm),gp=StopGap(false,v,p.arm);
            Require((Math.Min(gy,gp)<-.0001)==(!control&&hits.Count>0),"Nominal and CAD stop mismatch");
            double? mastY=vehicle?(control?VehicleSpec.probeY:vSpec.postY):(double?)null;
            double? bound=vehicle?VehicleSpec.Bound(pair[0],pair[1],mastY.Value):(double?)null;
            Require(!vehicle||bound<=0||hits.Count==0,"Contradictory clearance bound");
            samples.Add(new {yaw_deg=pair[0],pitch_deg=pair[1],yaw_stop_mm=Math.Round(gy,6),pitch_stop_mm=Math.Round(gp,6),
                bridge_origin_mm=target,outside=!control&&expected.Length>0,control,mast_y_mm=mastY,arm_mast_bound_mm=bound,interferences=hits});
            FuelLog("yaw "+pair[0]+" pitch "+pair[1]+" collisions "+hits.Count);
        }
        Guard();int err=0,warn=0;
        Require(doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0&&JointCount()==4&&doc.Save3(1,ref err,ref warn)&&err==0,"Home rebuild");
        SaveStep(Path.Combine(folder,vehicle?"FRC_VehicleSweep.STEP":"FRC_SensorPivot.STEP"));
        var poses=new List<object>();var parts=new Dictionary<string,object>();
        foreach(var i in FuelComponents(false)){
            var part=i.GetModelDoc2() as IPartDoc;if(part==null)continue;
            var k=FuelKey(i);poses.Add(new {key=k,instance=i.Name2,pose=Pose(i)});
            if(parts.ContainsKey(k))continue;
            var mesh=(float[])part.GetTessTriangles(true);
            var body=(IBody2)((object[])part.GetBodies2(0,false))[0];
            parts[k]=new {mesh=mesh.Select(r=>Math.Round(r*1000,5)).ToArray(),volume_mm3=((double[])body.GetMassProperties(1))[3]*1e9};
        }
        Require(poses.Count==(vehicle?(powered?60:guarded?53:50):17)&&parts.Count==(vehicle?(powered?31:guarded?28:26):11),"Incomplete geometry");
        File.WriteAllText(Path.Combine(folder,"geometry.json"),DetailJson.Serialize(new {parts,poses}));
        File.WriteAllText(Path.Combine(folder,"inspection.json"),DetailJson.Serialize(new {spec=vehicle?vSpec.Summary():p.Summary(),samples,part_count=poses.Count,types=parts.Count,mates=4,solidworks=app.RevisionNumber(),home_warnings=warn}));
        FuelLog("Verified");
    }
    internal static object BuildPivot(string folder,PivotSpec p){
        using(var b=new Builder(folder)){
            b.PivotParts(p);b.PivotGroups(p);b.PivotTop();b.VerifyPivot(p);
        }
        return new {model="sensor_pivot",parameters=p.Summary(),primary=Path.Combine(folder,"FRC_SensorPivot.SLDASM"),tested_pairs=20,collision_probes=4};
    }
}
