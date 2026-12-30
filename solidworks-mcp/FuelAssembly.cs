using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;

internal sealed partial class Builder{
    void FuelLog(string stage){
        File.AppendAllText(Path.Combine(folder,"build.log"),DateTime.Now.ToString("HH:mm:ss")+"  "+stage+System.Environment.NewLine);
    }
    int JointCount(){
        int count=0;
        for(IFeature f=doc.FirstFeature() as IFeature;f!=null;f=f.GetNextFeature() as IFeature)
            if(f.GetTypeName2()=="MateGroup")
                for(IFeature m=f.GetFirstSubFeature() as IFeature;m!=null;m=m.GetNextSubFeature() as IFeature){
                    if(!(m.GetSpecificFeature2() is IMate2))continue;
                    bool warn; Require(m.GetErrorCode2(out warn)==0,"Mate issue "+m.Name);count++;
                }
        return count;
    }
    void RecordGroup(string name,int count,int joints){
        Guard();
        Require(doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0,name+" rebuild");
        Require(((object[])Assy.GetComponents(true)).Length==count&&JointCount()==joints,name+" count");
        int hits=ClashCount();Require(hits==0,name+" interferences "+hits);
        doc.ShowNamedView2("",7);doc.ViewZoomtofit2();Save(name);
        FuelLog(name+" OK items="+count+" mates="+joints+" clashes="+hits);
    }
    void FrameGroup(FuelSpec s){
        New(true);
        Place("F_Panel",0,0,0,true);Place("F_Panel",0,0,FT+s.span,true);
        foreach(double x in TieX(s.p))foreach(double y in TieY){
            Place("F_Tie",x,y,FT,true);
            Place("F_Pin",x,y,0,true);Place("F_Cap",x,y,-4,true);
            Place("F_Pin",x,y,s.rear-FT-10,true);Place("F_Cap",x,y,s.rear,true);
        }
        foreach(double z in new[]{FT,FT+s.span-8})
            foreach(double x in new[]{s.p/2-45,s.p/2+31})Place("F_Guide",x,-178,z,true);
        RecordGroup("F_Cage",36,0);
    }
    void SpinGroup(FuelSpec s,bool front){
        New(true);
        var shaft=Place("F_Axle",0,0,0,true);
        double center=32+FT+s.span/2;
        foreach(double u in new[]{-52.0,0,52}){
            double z=center+u-19.05;
            var core=Place("F_Core",0,0,z,false);
            RigidPair(shaft,core,12.7,z);
            Require(doc.EditRebuild3(),"Core solve");CheckPosition(core,0,0,z);
            Place(front?"F_Fly":"F_Feed",0,0,z,true);
        }
        foreach(double u in new[]{-32.95,19.05})Place("F_Spacer",0,0,center+u,true);
        foreach(double u in new[]{-79.05,71.05})Place("F_Collar",0,0,center+u,true);
        Place("F_Pulley",0,0,10,true);
        Place("F_Flange",0,0,8.5,true);Place("F_Flange",0,0,24,true);
        RecordGroup(front?"F_LaunchRotor":"F_FeedRotor",14,9);
    }
    void DriveGroup(FuelSpec s){
        New(true);
        foreach(double x in GearX(s.p)){
            Place("F_Belt",x,0,-21,true);
            Place("F_MotorMount",x,0,s.rear,true);
            Place("F_MotorEnvelope",x,0,s.rear+18,true);
        }
        RecordGroup("F_Drive",6,0);
    }
    static IComponent2 AxleOf(IComponent2 r){
        return ((object[])r.GetChildren()).Cast<IComponent2>().Single(v=>FuelKey(v)=="F_Axle");
    }
    void FuelTop(FuelSpec s){
        New(true);
        Place("F_Cage",0,0,0,true,false,true);
        Place("F_Drive",0,0,0,true,false,true);
        foreach(double x in GearX(s.p))foreach(double y in GearY){
            var a=Place("F_Bearing",x,y,0,true);Place("F_Bearing",x,y,s.span+FT,true);
            var r=Place(y==0?"F_LaunchRotor":"F_FeedRotor",x,y,-32,false,false,true);
            var child=AxleOf(r);
            Mate(Face(a,true,12.7),Face(child,true,12.7),true,0,false);
            Mate(Face(a,false,FT),Face(child,false,0),false,FT+32,false);
            Require(doc.EditRebuild3(),"Rotor solve");CheckPosition(r,x,y,-32);
        }
        Require(doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0,"Top rebuild");
        doc.ShowNamedView2("",7);doc.ViewZoomtofit2();
        Reopen(Save("FRC_FUEL_Module"));
        FuelLog("Top assembly reopened");
    }
    IComponent2[] FuelComponents(bool top){
        return ((object[])Assy.GetComponents(top)).Cast<IComponent2>().ToArray();
    }
    void CheckFuel(FuelSpec s){
        Guard();Require(doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0,"Top reopen rebuild");
        var top=FuelComponents(true);var all=FuelComponents(false);
        Require(top.Length==14&&JointCount()==8,"Unexpected top count "+top.Length+" mates "+JointCount());
        Require(all.Length==112,"Expected 106 parts plus 6 nested instances, got "+all.Length);
        foreach(var c in all){
            Require(c.GetModelDoc2()!=null&&c.GetSuppression2()==2,"Unresolved: "+c.Name2);
            Require(string.Equals(Path.GetDirectoryName(c.GetPathName()),folder,StringComparison.OrdinalIgnoreCase),"External component "+c.Name2);
        }
        var rotors=top.Where(c=>FuelKey(c).EndsWith("Rotor")).ToList();
        Require(rotors.Count==4&&rotors.All(c=>!c.IsFixed()),"Rotation locked");
        foreach(double a in new[]{.35,-.65,0}){
            foreach(var c in rotors){
                double x=Pose(c)[9]>.1?s.p:0,y=FuelKey(c)=="F_LaunchRotor"?0:-150;
                CheckPosition(c,x,y,-32);
                Require(c.SetTransformAndSolve2(Transform(x,y,-32,x==0?a:-a)),"Cannot rotate "+c.Name2);
            }
            Require(doc.EditRebuild3(),"Motion rebuild");
            foreach(var c in rotors){
                var t=Pose(c);double x=t[9]>.1?s.p:0,y=FuelKey(c)=="F_LaunchRotor"?0:-150;
                CheckPosition(c,x,y,-32);double target=x==0?a:-a;
                foreach(var k in ((object[])c.GetChildren()).Cast<IComponent2>()){
                    var q=Pose(k);
                    Require(Near(q[0],Math.Cos(target))&&Near(q[1],Math.Sin(target)),k.Name2+" did not follow "+target+" got "+Math.Atan2(q[1],q[0]));
                }
            }
            Require(ClashCount()==0,"Rotor interference at "+N(a));
            FuelLog("Solved all rotors at +/- "+N(a)+" rad, clashes=0");
        }
        Guard();
        Require(doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0,"Final rebuild");
        int err=0,warn=0;
        Require(doc.Save3(1,ref err,ref warn)&&err==0,"Save neutral pose "+err);
        FuelLog("Saved neutral pose, warnings="+warn);
    }
    void FuelReport(FuelSpec s){
        var parts=new Dictionary<string,object>();
        var poses=new List<object>();
        var counts=new Dictionary<string,int>();
        foreach(var c in FuelComponents(false)){
            var part=c.GetModelDoc2() as IPartDoc;if(part==null)continue;
            var k=FuelKey(c);Require(fuelParts.ContainsKey(k),"Unknown part "+k);
            counts[k]=counts.ContainsKey(k)?counts[k]+1:1;
            poses.Add(new {key=k,instance=c.Name2,pose=Pose(c).Select(v=>Math.Round(v,9)).ToArray()});
            if(parts.ContainsKey(k))continue;
            var body=(IBody2)((object[])part.GetBodies2(0,false))[0];
            var v3=((double[])body.GetMassProperties(1))[3]*1e9;
            Require(Math.Abs(v3-fuelParts[k])<.001,"Volume mismatch "+k);
            var tris=part.GetTessTriangles(true) as float[];
            Require(tris!=null&&tris.Length>0&&tris.Length%9==0,"Missing triangles "+k);
            parts.Add(k,new {volume_mm3=v3,mesh=tris.Select(v=>Math.Round(v*1000.0,4)).ToArray()});
        }
        Require(poses.Count==106&&parts.Count==fuelParts.Count,"Missing parts");
        File.WriteAllText(Path.Combine(folder,"geometry.json"),DetailJson.Serialize(new{parts,poses}));
        File.WriteAllText(Path.Combine(folder,"inspection.json"),DetailJson.Serialize(new{spec=s.Summary(),counts,leaf_count=poses.Count,part_types=parts.Count,
            solidworks=app.RevisionNumber(),top_level=14,subassembly_instances=6,top_mates=8,rotor_mates_per_definition=9,
            tested_rad=new[]{.35,-.65,0},clashes=0,reopened=true,local_references=true}));
    }
    internal static object FuelBuild(string folder,FuelSpec s){
        using(var b=new Builder(folder)){
            b.FuelLog("Start private assembly build");b.FuelParts(s);b.FuelLog("Parts OK");
            b.SpinGroup(s,true);b.SpinGroup(s,false);b.FrameGroup(s);b.DriveGroup(s);
            b.FuelTop(s);b.CheckFuel(s);b.SaveStep(Path.Combine(folder,"FRC_FUEL_Module.STEP"));
            b.FuelReport(s);b.FuelLog("Verified");
        }
        return new {model="fuel_module",primary=Path.Combine(folder,"FRC_FUEL_Module.SLDASM"),files=Directory.GetFiles(folder),parameters=s.Summary(),leaf_count=106};
    }
}
