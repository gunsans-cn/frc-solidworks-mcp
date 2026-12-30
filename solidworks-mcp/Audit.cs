// Standalone, not an MCP tool. Only run on trusted generated models.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using SolidWorks.Interop.sldworks;
internal sealed partial class Builder {
    object Inspect(string dir,double pitch,double span,bool robot){
        int errors=0,warnings=0;
        doc=app.OpenDoc6(Path.Combine(dir,robot?"FRC_Layout.SLDASM":"TwinRoller.SLDASM"),2,67,"",ref errors,ref warnings) as IModelDoc2;
        Require(doc!=null&&errors==0,"Cannot load, error "+errors);
        owned.Add(doc);
        foreach(IModelDoc2 model in (object[])app.GetDocuments()){
            Require(String.Equals(Path.GetDirectoryName(model.GetPathName()),dir,StringComparison.OrdinalIgnoreCase),"Nonlocal reference");
            owned.Add(model);
        }
        Guard();
        Require(doc.IsOpenedReadOnly()&&doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0,"Read-only rebuild failed");
        VerifyModule(pitch,span,6.35,robot,dir);
        var parts=new Dictionary<string,object>();
        var poses=new List<object>();
        var counts=new Dictionary<string,int>();
        double minY=double.MaxValue,ground=double.MaxValue;
        int mates=0;
        for(IFeature f=doc.FirstFeature() as IFeature;f!=null;f=f.GetNextFeature() as IFeature)
            if(f.GetTypeName2()=="MateGroup")
                for(IFeature m=f.GetFirstSubFeature() as IFeature;m!=null;m=m.GetNextSubFeature() as IFeature){
                    if(!(m.GetSpecificFeature2() is IMate2))continue;
                    bool warning;Require(m.GetErrorCode2(out warning)==0,"Mate errors "+m.Name);
                    mates++;
                }
        Require(mates==(robot?18:10),"Mate count "+mates);
        foreach(IComponent2 c in (object[])Assy.GetComponents(false)){
            string name=Path.GetFileNameWithoutExtension(c.GetPathName());
            var pose=Pose(c);
            var model=(IModelDoc2)c.GetModelDoc2();
            var part=(IPartDoc)model;
            var body=(IBody2)((object[])part.GetBodies2(0,false))[0];
            double x,y,z;
            Require(body.GetExtremePoint(0,-1,0,out x,out y,out z),"No bottom surface");
            double bottom=1000*(y+pose[10]);
            if(name=="Wheel")ground=Math.Min(ground,bottom);else minY=Math.Min(minY,bottom);
            poses.Add(new{part=name,pose=pose.Select(v=>Math.Round(v,9)).ToArray(),fixed_in_assembly=c.IsFixed(),bottom_mm=bottom});
            counts[name]=counts.ContainsKey(name)?counts[name]+1:1;
            if(parts.ContainsKey(name))continue;
            var triangles=part.GetTessTriangles(true) as float[];
            var volume=((double[])body.GetMassProperties(1))[3]*1e9;
            parts[name]=new{volume_mm3=Math.Round(volume,4),vertices_mm=triangles==null?null:triangles.Select(v=>Math.Round(1000.0*v,4)).ToArray()};
        }
        Require(!robot||Math.Abs(minY-ground-25.4)<1e-4,"Ground clearance mismatch");
        return new {solidworks=app.RevisionNumber(),read_only=true,load_warning=warnings,rebuild_ok=true,mates,
            clearance_mm=robot?Math.Round(minY-ground,4):(double?)null,roller_tests_rad=new[]{.35,-.65,0},interferences=0,
            pitch_mm=pitch,span_mm=span,counts,poses,parts};
    }
    [STAThread] static int Main(string[] args){
        try{
            if(args.Length!=2)throw new Exception("FrcAudit.exe <trusted model directory> <new report directory>");
            string dir=new DirectoryInfo(args[0]).FullName;
            var json=new JavaScriptSerializer{MaxJsonLength=32000000};
            var report=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(dir,"verification.json")));
            string kind=report["model"] as string;
            Require(kind=="robot"||kind=="twin_roller","Unsupported model");
            string result;
            using(var builder=new Builder(Path.GetFullPath(args[1]))){
                result=json.Serialize(builder.Inspect(dir,Convert.ToDouble(report["pitch_mm"]),Convert.ToDouble(report["span_mm"]),kind=="robot"));
            }
            File.WriteAllText(Path.Combine(args[1],"inspection.json"),result);
            Console.WriteLine("Verified "+kind);
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.ToString());return 1;}
    }
}
