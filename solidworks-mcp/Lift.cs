using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;
internal sealed class LiftSpec {
    internal readonly double span,stroke;
    internal LiftSpec(J a){
        span=Precise.Read(a,"rail_spacing",360,260,520);
        stroke=Precise.Read(a,"stage_travel",300,160,360);
    }
    internal object Summary(){
        return new {profile="cascade_lift",rail_spacing_mm=span,stage_travel_mm=stroke,
            carriage_travel_mm=2*stroke,min_overlap_mm=new[]{480-stroke,540-stroke},
            tube_side_clearance_mm=2,guide_running_gap_mm=.15,guide_count=32,driver="D1@StageLift",drive_home_mm=10,ratio_to_ground=new[]{1,2},
            scope="FRC telescoping kinematics fixture. Assumes equal relative travel. Guide rollers are fixed envelopes without mounts. No physical end stops, load, rigging, fastening or rule validation."};
    }
}
internal sealed partial class Builder {
    void LiftTube(string name,double side,double length,double wall){
        // Avoid automatic equal-length constraints while dimensioning square profiles.
        Stock(name,side,side+12,length,wall);
        var d=doc.Parameter("Height@Layout") as IDimension;
        Require(d!=null&&d.SetSystemValue3(side/1000,1,null)==0&&doc.EditRebuild3(),"Square profile");
        Require(Math.Abs(Volume()-4*wall*(side-wall)*length)<.01,"Tube volume");
    }
    void LiftRollers(string id,double span,double half,double z){
        foreach(double x in new[]{0.0,span})foreach(int side in new[]{-1,1})foreach(int row in new[]{-1,1}){
            double d=side*(half+5.15),at=row*(half-5)-2;
            PivotX(id,x+at,d,z);
            var c=Place(id,x+d,at,z,false);
            c.Transform2=(MathTransform)((IMathUtility)app.GetMathUtility()).CreateTransform(
                new double[]{1,0,0,0,0,-1,0,1,0,(x+d)/1000,at/1000,z/1000,1,0,0,0});
            Require(c.Select4(false,null,false),"Guide roller");Assy.FixComponent();doc.ClearSelection2(true);
            Require(c.IsFixed()&&Near(Pose(c)[7],1),"Roller axis");
        }
    }
    void LiftParts(LiftSpec p){
        LiftTube("Outer",44,480,3); Register("L_Outer",.09,.22,.38);
        LiftTube("Middle",34,540,3); Register("L_Middle",.05,.48,.74);
        LiftTube("Inner",24,600,2); Register("L_Inner",.04,.64,.57);
        Round("Guide",.010,.004,.004);Register("L_Guide",.8,.84,.87);
        Stock("Foot",p.span+64,64,10,0);
        GroupDrill("FloorMounts",6.6,(from x in new[]{82.0,p.span-18} from y in new[]{12.0,52} select XY(x,y)).ToList());
        Register("L_Foot",.23,.32,.44);
        LiftTube("Brace",30,p.span-34,2); Register("L_Brace",.05,.48,.74);
        Stock("Cross",p.span-24,24,30,0);
        GroupDrill("PayloadMounts",5.5,new List<double[]>{XY(30,12),XY(60,12),XY(p.span-84,12),XY(p.span-54,12)});
        Register("L_Cross",.92,.48,.10);
        Stock("Obstacle",32,30,20,0); Register("L_Probe",.92,.16,.08);
        New(true);
        Place("L_Foot",-32,-32,-10,true);
        foreach(double x in new[]{0.0,p.span}) Place("L_Outer",x-22,-22,0,true);
        LiftRollers("L_Guide",p.span,17,486);RecordGroup("L_Ground",19,0);
        New(true);
        foreach(double x in new[]{0.0,p.span}) Place("L_Middle",x-17,-17,0,true);
        PivotX("L_Brace",17,-15,500);LiftRollers("L_Guide",p.span,12,546);RecordGroup("L_Frame",19,0);
        New(true);
        foreach(double x in new[]{0.0,p.span}) Place("L_Inner",x-12,-12,0,true);
        Place("L_Cross",12,-12,565,true);RecordGroup("L_Carriage",3,0);
    }
    IEntity LiftEntity(IComponent2 rail,int axis){
        var b=(IBody2)((object[])((IPartDoc)rail.GetModelDoc2()).GetBodies2(0,false))[0];
        foreach(IFace2 f in (object[])b.GetFaces()){
            var box=(double[])f.GetBox();
            if(Math.Abs(box[axis])+Math.Abs(box[axis+3])<1e-7)return (IEntity)rail.GetCorresponding(f);
        }
        throw new Exception("No longitudinal rail plane "+axis);
    }
    void LiftGuide(IComponent2 a,IComponent2 b){
        for(int i=0;i<2;i++)Mate(LiftEntity(a,i),LiftEntity(b,i),false,5,false);
    }
    void LiftAssemble(LiftSpec p){
        New(true);
        var fix=Place("L_Ground",0,0,0,true,false,true);
        var frame=Place("L_Frame",0,0,0,false,false,true);
        var car=Place("L_Carriage",0,0,0,false,false,true);
        var a=Child(fix,"L_Outer");var b=Child(frame,"L_Middle");var c=Child(car,"L_Inner");
        LiftGuide(a,b);LiftGuide(b,c);
        Require(doc.EditRebuild3(),"Rail solve");
        FuelLog("Guide solved "+String.Join(",",Pose(frame))+" "+String.Join(",",Pose(car)));
        var foot=Child(fix,"L_Foot");
        Mate(Face(foot,false,0),Face(b,false,0),false,10,false);
        Mate(Face(foot,false,0),Face(c,false,0),false,10,false);
        Require(doc.EditRebuild3()&&JointCount()==6,"Lift driver mates");
        int n=0;
        for(IFeature f=doc.FirstFeature() as IFeature;f!=null;f=f.GetNextFeature() as IFeature){
            if(f.GetTypeName2()!="MateGroup")continue;
            for(IFeature m=f.GetFirstSubFeature() as IFeature;m!=null;m=m.GetNextSubFeature() as IFeature){
                if(!(m.GetSpecificFeature2() is IMate2))continue;
                if(n>=4)m.Name=n==4?"StageLift":"CarLift";
                n++;
            }
        }
        IEquationMgr eq=doc.GetEquationMgr();
        Require(eq.Add2(-1,"\"D1@CarLift\" = 2 * \"D1@StageLift\" - 10mm",true)>=0,"Stage equation");
        Require(doc.EditRebuild3(),"Equation rebuild");
        Place("L_Probe",p.span/2-16,22,570+p.stroke,true);
        doc.ShowNamedView2("",7);doc.ViewZoomtofit2();
        Reopen(Save("FRC_CascadeLift"));
    }
    internal static string LiftHash(string path){
        using(var h=System.Security.Cryptography.SHA256.Create())
        using(var stream=File.OpenRead(path))return BitConverter.ToString(h.ComputeHash(stream)).Replace("-","");
    }
    Action LiftCheck(LiftSpec p){
        var all=FuelComponents(true);
        var frame=all.Single(c=>FuelKey(c)=="L_Frame");
        var car=all.Single(c=>FuelKey(c)=="L_Carriage");
        var probe=all.Single(c=>FuelKey(c)=="L_Probe");
        var rails=FuelComponents(false);
        Require(all.Length==4&&rails.Length==45&&JointCount()==6,"Reopened assembly count "+rails.Length);
        foreach(var c in rails)Require(c.GetSuppression2()==2&&c.GetModelDoc2()!=null&&
            string.Equals(Path.GetDirectoryName(c.GetPathName()),folder,StringComparison.OrdinalIgnoreCase),"Unexpected reference "+c.Name2);
        IEquationMgr eq=doc.GetEquationMgr();
        Require(eq.GetCount()==1,"Missing equation");
        var input=doc.Parameter("D1@StageLift") as IDimension;
        var traces=new List<object>();
        foreach(bool blocked in new[]{false,true,false}){
            double y=blocked?-15:22;
            Require(probe.Select4(false,null,false),"Probe selection");Assy.UnfixComponent();doc.ClearSelection2(true);
            probe.Transform2=Transform(p.span/2-16,y,570+p.stroke,0);
            Require(probe.Select4(false,null,false),"Probe fix");Assy.FixComponent();doc.ClearSelection2(true);
            foreach(double ratio in traces.Count==0?new[]{0,.25,.5,.75,1,0}:blocked?new[]{0,.5,1,0}:new[]{.5,0}){
                double x=ratio*p.stroke;
                Require(input.SetSystemValue3((10+x)/1000,1,null)==0,"Stage drive");
                eq.EvaluateAll();
                Require(doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0&&JointCount()==6,"Travel rebuild");
                CheckPosition(frame,0,0,x);CheckPosition(car,0,0,2*x);
                CheckPosition(probe,p.span/2-16,y,570+p.stroke);
                double dz=Math.Abs(2*x-p.stroke)-25;
                double gap=blocked?dz:Math.Sqrt(100+Math.Pow(Math.Max(0,dz),2));
                bool hit=blocked&&dz<0;
                var hits=PivotClashes(hit?new[]{"L_Cross","L_Probe"}:new string[0]);
                FuelLog("Probe "+blocked+" stage "+x+" carriage "+Pose(car)[11]*1000+" hits "+hits.Count);
                traces.Add(new {probe_in_path=blocked,stage_mm=Pose(frame)[11]*1000,carriage_mm=Pose(car)[11]*1000,
                    overlap_mm=new[]{480-x,540-x},cross_probe_gap_mm=gap,interferences=hits});
            }
        }
        Guard();int err=0,warn=0;
        Require(doc.Save3(1,ref err,ref warn)&&err==0,"Lift home save");
        SaveStep(Path.Combine(folder,"FRC_CascadeLift.STEP"));
        var version=app.RevisionNumber();
        string formula=eq.get_Equation(0);
        var entries=rails.Where(i=>i.GetModelDoc2() is IPartDoc).GroupBy(FuelKey).OrderBy(x=>x.Key)
            .Select(g=>new {key=g.Key,count=g.Count(),path=g.First().GetPathName(),volume=fuelParts[g.Key]}).ToArray();
        // Native files can remain write-locked until our private CAD session closes.
        return ()=>{
            var stamp=LiftHash(Path.Combine(folder,"FRC_CascadeLift.SLDASM"));
            var bom=new List<string>{"assembly_sha256,part,quantity,kind,unit_volume_mm3,part_sha256"};
            foreach(var g in entries){
                string kind=g.key=="L_Probe"?"test_only":g.key=="L_Guide"?"simplified_unverified":"fabrication_candidate";
                bom.Add(String.Join(",",stamp,g.key,g.count.ToString(),kind,
                        g.volume.ToString("F5",System.Globalization.CultureInfo.InvariantCulture),LiftHash(g.path)));
            }
            Require(bom.Count==9,"Lift bill of materials");
            File.WriteAllLines(Path.Combine(folder,"lift-bom.csv"),bom);
            File.WriteAllText(Path.Combine(folder,"lift.json"),DetailJson.Serialize(new {spec=p.Summary(),assembly_sha256=stamp,home_warnings=warn,solidworks=version,
                samples=traces,part_instances=42,mates=6,equation=formula,cross_probe_clearance_mm=10,
                blocked_stage_interval_mm=new[]{(p.stroke-25)/2,(p.stroke+25)/2}}));
            FuelLog("Verified");
        };
    }
    internal static object BuildLift(string folder,LiftSpec p){
        Action writeRecords;
        using(var b=new Builder(folder)){
            b.LiftParts(p);b.LiftAssemble(p);writeRecords=b.LiftCheck(p);
        }
        writeRecords();
        return new {model="cascade_lift",primary=Path.Combine(folder,"FRC_CascadeLift.SLDASM"),parameters=p.Summary()};
    }
}
