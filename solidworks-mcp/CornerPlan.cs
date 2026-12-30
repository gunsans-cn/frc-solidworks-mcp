using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed class CornerPlanData {
    internal readonly double leg,t,r,wall,depth;
    internal CornerPlanData(J a){
        string[] keys={"leg_mm","thickness_mm","clearance_radius_mm","radial_wall_mm","pocket_depth_mm"};
        foreach(var k in a.Keys) if(!keys.Contains(k))throw new Exception("Unexpected parameter "+k);
        leg=Precise.Read(a,"leg",165.1,158.75,190.5);
        t=Precise.Read(a,"thickness",7.9375,6.35,10);
        r=Precise.Read(a,"clearance_radius",59.53125,59.2,60);
        wall=Precise.Read(a,"radial_wall",3.81,3.5,4.2);
        depth=Precise.Read(a,"pocket_depth",Math.Min(t-1.5,4.75),2,t-1.5);
    }
    internal object Summary(){
        return new {profile="corner_plate",leg_mm=leg,width_mm=leg,height_mm=leg,thickness_mm=t,
          leg_width_mm=25.4,axis_mm=new[]{66.675,66.675},clearance_radius_mm=r,radial_wall_mm=wall,
          relief_radius_mm=r+wall,edge_min_at_axis_mm=66.675-r,blend_radius_mm=11.7164402,
          seat_diameter_mm=8.128,seat_depth_mm=3.2,through_mm=5.08,through_count=5,
          pocket_depth_mm=depth,floor_mm=t-depth,pockets=6,pocket_fillet_mm=2};
    }
    internal object Generate(string target){
        string name="FRC_CornerStudy",part,step=Path.Combine(target,name+".STEP");
        string report=Path.Combine(target,"inspection.json"),mesh=Path.Combine(target,"mesh-mm.json");
        var tests=new List<object>();
        using(var b=new Builder(target)){
            b.Corner(leg,t,r,wall,depth);
            b.doc.SetTessellationQuality(85);
            b.doc.ShowNamedView2("",7); b.doc.ViewZoomtofit2();
            part=b.Save(name); b.Reopen(part);
            tests.Add(b.CheckCorner(this,leg,r));
            double v=b.Volume();b.SaveStep(step); b.SaveMesh(mesh);
            double changed=r<=59.75?r+.2:r-.2,extended=leg<=185?leg+5:leg-5;
            b.CornerChange("Opening@SK_SwingClearance",2*changed);
            tests.Add(b.CheckCorner(this,leg,changed));
            b.CornerChange("XP2@Layout",extended);
            tests.Add(b.CheckCorner(this,extended,changed));
            b.CornerChange("XP2@Layout",leg);
            b.CornerChange("Opening@SK_SwingClearance",2*r);
            tests.Add(b.CheckCorner(this,leg,r)); b.CheckVolume(v);
        }
        File.WriteAllText(report,Builder.DetailJson.Serialize(new {spec=Summary(),tests,units="mm",states=new[]{"reopened","radius","radius_and_leg","restored"}}));
        return new {model="corner_plate",primary=part,files=new[]{part,step,mesh,report},parameters=Summary(),
            tested="Reopen, tangent centers, counterbores, relief offsets, radius and leg edits, restore. Study part only."};
    }
}
internal sealed partial class Builder {
    internal void CornerChange(string id,double mm){
        Guard();var d=doc.Parameter(id) as IDimension;
        Require(d!=null&&d.DrivenState==2&&d.SetSystemValue3(mm/1000,1,null)==0,"Cannot change "+id);
        Health(id);
    }
    internal object CheckCorner(CornerPlanData s,double length,double r){
        Require(doc.ForceRebuild3(false),"Rebuild failed");
        Health("Corner");
        var body=Solid();
        double w=Extreme(body,0,1)-Extreme(body,0,-1),h=Extreme(body,1,1)-Extreme(body,1,-1),t=Extreme(body,2,1)-Extreme(body,2,-1);
        Require(Near(w,length)&&Near(h,length)&&Near(t,s.t),"Leg dimensions");
        var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
        var rows=CylinderData(faces);
        var sketch=new List<string>();var features=new List<string>();
        string[] order={"CornerBlank","EndRounds","Heel","SwingClearance","TangentBlend","Mounts","Counterbores","Relief","PocketFillets","BoreLead"};
        for(IFeature f=doc.FirstFeature() as IFeature;f!=null;f=f.GetNextFeature() as IFeature){
            if(order.Contains(f.Name))features.Add(f.Name);
            if(f.GetTypeName2()=="ProfileFeature"){
                Require(((ISketch)f.GetSpecificFeature2()).GetConstrainedStatus()==3,"Sketch not fully defined "+f.Name);
                sketch.Add(f.Name);
            }
        }
        Require(order.SequenceEqual(features)&&sketch.Count==5,"Corner feature/constraint check");
        double a=12.7,b=114.3,c=length-a;
        foreach(var pt in new[]{XY(a,a),XY(a,b),XY(b,a),XY(c,a),XY(a,c)}){
            MatchCylinder(rows,pt[0],pt[1],8.128,0,3.2);
            MatchCylinder(rows,pt[0],pt[1],5.08,3.2,t-.3);
        }
        MatchCylinder(rows,AxisC,AxisC,2*r,0,t);
        double low=LegW-Blend;
        double high=AxisC+Math.Sqrt(Sq(r+Blend)-Sq(AxisC-low));
        MatchCylinder(rows,low,high,2*Blend,0,t);
        MatchCylinder(rows,high,low,2*Blend,0,t);
        Require(rows.Count(z=>Near(z.x,AxisC)&&Near(z.y,AxisC)&&Near(z.d,2*(r+s.wall))&&Near(z.start,0)&&Near(z.end,s.depth))==4,"Relief arc tracking");
        Require(rows.Count(z=>Near(z.d,4)&&Near(z.start,0)&&Near(z.end,s.depth))==24,"Pocket fillet count");
        Require(rows.Count(z=>Near(z.d,19.05))==4,"Tip radii");
        MatchCylinder(rows,6.35,6.35,12.7,0,t);
        int floors=faces.Count(f=>{var p=(ISurface)f.GetSurface();if(!p.IsPlane())return false;
            var v=(double[])p.PlaneParams;return Near(Math.Abs(v[2]),1)&&Near(v[5]*1000,s.depth);});
        // A 3.2 mm pocket floor shares its Z plane with the five counterbores.
        Require(floors==(Near(s.depth,3.2)?11:6),"Floor count "+floors);
        int cones=faces.Count(f=>((ISurface)f.GetSurface()).IsCone());Require(cones==5,"Lead count");
        return new {driver_mm=r,width_mm=w,height_mm=h,total_depth_mm=t,faces=faces.Length,volume_mm3=Volume(),conical_faces=cones,
           features,fully_defined_sketches=sketch,equations=doc.GetEquationMgr().GetCount(),floor_faces_at_depth=floors,
           cylinders=rows.Select(z=>new{z.feature,x_mm=z.x,y_mm=z.y,diameter_mm=z.d,z_min_mm=z.start,z_max_mm=z.end}).ToArray()};
    }
}
