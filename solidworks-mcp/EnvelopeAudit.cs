using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed partial class Builder {
    internal object CheckEnvelope(Envelope s,double t){
        Require(doc.ForceRebuild3(false),"Force rebuild");
        Health("Envelope");
        var body=Solid();
        var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
        var rows=CylinderData(faces);
        double w=Extreme(body,0,1)-Extreme(body,0,-1),h=Extreme(body,1,1)-Extreme(body,1,-1);
        Require(Near(w,s.width)&&Near(h,s.height)&&Near(Extreme(body,0,-1),s.Left)
            &&Near(Extreme(body,1,-1),s.Bottom)&&Near(Extreme(body,2,1),t)&&Near(Extreme(body,2,-1),0),"Envelope changed");
        foreach(var hole in s.holes)MatchCylinder(rows,hole.center.x,hole.center.y,hole.diameter_mm,0,t);
        foreach(var group in s.arcs.GroupBy(a=>a.hole)){
            var pad=s.holes[group.Key];
            Require(rows.Count(x=>Near(x.x,pad.center.x)&&Near(x.y,pad.center.y)&&Near(x.d,pad.radius_mm*2)&&
                Near(x.start,0)&&Near(x.end,t))==group.Count(),"Outer arc count "+group.Key);
        }
        var reliefs=rows.Where(z=>z.feature=="WindowBlends").ToList();
        Require(reliefs.Count==s.windows.Sum(v=>v.corners.Length)&&reliefs.All(z=>Near(z.start,0)&&
            Near(z.end,s.depth>0?s.depth:t)&&Near(z.d,2*s.fillet)),"Window corners");
        Require(rows.Count==reliefs.Count+s.arcs.Count+s.holes.Length,"Unexpected cylinders");
        var feats=new List<string>();var sketches=new List<string>();
        var expected=s.windows.Count>0?new[]{"TangentBlank","Drill","Windows","WindowBlends"}:new[]{"TangentBlank","Drill"};
        for(IFeature f=doc.FirstFeature() as IFeature;f!=null;f=f.GetNextFeature() as IFeature){
            if(expected.Contains(f.Name))feats.Add(f.Name);
            if(f.GetTypeName2()=="ProfileFeature"){
                Require(((ISketch)f.GetSpecificFeature2()).GetConstrainedStatus()==3,"Sketch not fully defined "+f.Name);
                sketches.Add(f.Name);
            }
        }
        Require(feats.SequenceEqual(expected)&&sketches.Count==(s.windows.Count>0?3:2),"Features or sketches");
        CheckVolume(s.Expected(t));
        return new {width_mm=w,height_mm=h,total_depth_mm=t,faces=faces.Length,conical_faces=0,
            volume_mm3=Volume(),independent_volume_mm3=s.Expected(t),features=feats,fully_defined_sketches=sketches,
            equations=doc.GetEquationMgr().GetCount(),cylinders=rows.Select(z=>new{z.feature,x_mm=z.x,y_mm=z.y,diameter_mm=z.d,z_min_mm=z.start,z_max_mm=z.end}).ToArray()};
    }
    // A small reduction tests the bore/outer arc link without moving window vertices.
    static Envelope Shrunk(Envelope s,int idx){
        var list=s.holes.Select((p,i)=>(object)new J{{"x_mm",p.center.x},{"y_mm",p.center.y},
             {"diameter_mm",p.diameter_mm-(i==idx ? .2 : 0)},{"rim_mm",p.rim_mm}}).ToArray();
        return new Envelope(new J{{"holes_mm",list},{"thickness_mm",s.t},{"fillet_mm",s.fillet},{"web_mm",s.web},{"pocket_depth_mm",s.depth}},s.windows);
    }
    internal static object MakeEnvelope(string folder,Envelope s){
        var tests=new List<object>();var states=new List<string>();
        string name="FRC_Envelope_"+Path.GetFileName(folder).Split('-').Last(),primary;
        string step=Path.Combine(folder,name+".STEP"),report=Path.Combine(folder,"inspection.json"),mesh=Path.Combine(folder,"mesh-mm.json");
        int driver=-1;
        using(var b=new Builder(folder)){
            b.EnvelopePlate(s);
            b.doc.SetTessellationQuality(85);b.doc.ShowNamedView2("",7);b.doc.ViewZoomtofit2();
            primary=b.Save(name);b.Reopen(primary);
            tests.Add(b.CheckEnvelope(s,s.t));states.Add("reopened");
            b.SaveStep(step);b.SaveMesh(mesh);
            double t=s.t<=11?s.t+.5:s.t-.5;
            b.CornerChange("D1@TangentBlank",t);
            tests.Add(b.CheckEnvelope(s,t));states.Add("thickness");
            b.CornerChange("D1@TangentBlank",s.t);
            foreach(int i in s.arcs.Select(a=>a.hole).Distinct().OrderByDescending(i=>s.holes[i].diameter_mm)){
                if(s.holes[i].diameter_mm<3.2)continue;
                Envelope q;
                try{q=Shrunk(s,i);}catch(ArgumentException){continue;}
                if(!s.arcs.Select(x=>x.hole).SequenceEqual(q.arcs.Select(x=>x.hole)))continue;
                driver=i;
                string id="Pad"+i+"@Layout";
                b.CornerChange(id,2*q.holes[i].radius_mm);
                
                tests.Add(b.CheckEnvelope(q,s.t));states.Add("pad_and_bore");
                b.CornerChange(id,2*s.holes[i].radius_mm);
                break;
            }
            tests.Add(b.CheckEnvelope(s,s.t));states.Add("restored");
        }
        File.WriteAllText(report,DetailJson.Serialize(new {spec=s.Summary(),units="mm",states,tests,edited_hole=driver}));
        return new {model="envelope_plate",primary,parameters=s.Summary(),files=new[]{primary,step,report,mesh},states,edited_hole=driver};
    }
}
