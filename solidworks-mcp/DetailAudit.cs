using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Web.Script.Serialization;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed partial class Builder {
    internal static readonly JavaScriptSerializer DetailJson=new JavaScriptSerializer{MaxJsonLength=30000000};
    static double Sq(double n){return n*n;}
    static double VCircle(double d){return Math.PI*Sq(d/2);}
    static double ChamferVolume(double d,double a,bool inner){return Math.PI*a*a*(d/2+(inner?1:-1)*a/3);}
    static double PlateVolume(Precise s,double p){
        double blank=(p+50)*60-(4-Math.PI)*Sq(s.outer);
        double through=2*VCircle(s.bore)+4*(VCircle(5.5)+VCircle(4.2));
        // Fillet area per trapezoid: sum of corner wedges minus four circular sectors.
        double lost=Sq(s.radius)*(2+2*Math.Sqrt(1+Sq(16.0/44))-Math.PI);
        double windows=(p-42-s.web)*44-2*lost;
        return (blank-through)*s.t-windows*(s.depth>0?s.depth:s.t)
               -4*(VCircle(10)-VCircle(5.5))*s.sink-4*ChamferVolume(s.bore,.35,true);
    }
    static double HubVolume(Precise s,double pcd){
        return VCircle(s.od)*s.t+VCircle(s.boss)*s.rise-Math.Sqrt(3)*Sq(s.flat)*(s.t+s.rise)/2
            -6*(VCircle(5.2)*(s.t-s.sink)+VCircle(9.5)*s.sink)
            -2*ChamferVolume(s.od,.5,false)-ChamferVolume(s.boss,.4,false);
    }
    class Patch {
        internal double x,y,d,start,end;
        internal string feature;
    }
    List<Patch> CylinderData(IFace2[] faces){
        var rows=new List<Patch>();
        foreach(var face in faces){
            var surface=(ISurface)face.GetSurface();
            if(!surface.IsCylinder())continue;
            var data=(double[])surface.CylinderParams;
            Require(Near(Math.Abs(data[5]),1),"Angled cylindrical surface");
            var z=new List<double>();
            foreach(IEdge edge in (object[])face.GetEdges()){
                var curve=edge.GetCurve() as ICurve;
                if(curve!=null&&curve.IsCircle())z.Add(((double[])curve.CircleParams)[2]*1000);
            }
            Require(z.Count>=2,"Cannot measure axial cylinder limits");
            rows.Add(new Patch{x=data[0]*1000,y=data[1]*1000,d=data[6]*2000,
                      start=z.Min(),end=z.Max(),feature=((IFeature)face.GetFeature()).Name});
        }
        return rows;
    }
    static void MatchCylinder(List<Patch> rows,double x,double y,double d,double z0,double z1){
        var hit=rows.Where(c=>Near(c.x,x)&&Near(c.y,y)&&Near(c.d,d)&&Near(c.start,z0)&&Near(c.end,z1)).ToList();
        Require(hit.Count==1,"Expected one diameter "+N(d)+" at "+N(x)+","+N(y)+" Z "+N(z0)+".."+N(z1)+", got "+hit.Count);
    }
    static double Extreme(IBody2 b,int i,double sign){
        double x,y,z;
        Require(b.GetExtremePoint(i==0?sign:0,i==1?sign:0,i==2?sign:0,out x,out y,out z),"No extreme point");
        return new[]{x,y,z}[i]*1000;
    }
    static double HexDistance(IFace2 face){
        var s=(ISurface)face.GetSurface();
        if(!s.IsPlane())return -1;
        var p=(double[])s.PlaneParams;
        if(Math.Abs(p[2])>1e-7)return -1;
        return 2000*Math.Abs(p[0]*p[3]+p[1]*p[4]);
    }
    internal object InspectFine(Precise s,double position){
        Require(doc.ForceRebuild3(false),"Force rebuild failure");
        Health("Inspect");
        var body=Solid();
        var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
        var rows=CylinderData(faces);
        int cones=faces.Count(f=>((ISurface)f.GetSurface()).IsCone());
        double width=Extreme(body,0,1)-Extreme(body,0,-1);
        double height=Extreme(body,1,1)-Extreme(body,1,-1);
        double thickness=Extreme(body,2,1)-Extreme(body,2,-1);
        var names=new List<string>();
        var sequence=s.plate?new[]{"Plate","OuterRadius","Mount","Spotface","Retainers","Lightening","WindowRadius","BearingLead"}:
                             new[]{"FlangeBlank","Shoulder","HexDrive","BoltCircle","BoltSeats","FlangeChamfer","PilotChamfer"};
        var sketches=new HashSet<string>();
        for(IFeature f=doc.FirstFeature() as IFeature;f!=null;f=f.GetNextFeature() as IFeature){
            if(f.GetTypeName2()=="ProfileFeature"){
                var k=(ISketch)f.GetSpecificFeature2();
                Require(k.GetConstrainedStatus()==3,"Unconstrained "+f.Name);
                sketches.Add(f.Name);
            }
            if(sequence.Contains(f.Name))names.Add(f.Name);
        }
        Require(sequence.SequenceEqual(names),"Unexpected feature sequence "+String.Join(",",names));
        double expected=s.plate?PlateVolume(s,position):HubVolume(s,position);
        CheckVolume(expected);
        if(s.plate){
            Require(Near(width,position+50)&&Near(height,60)&&Near(thickness,s.t),"Plate extents");
            foreach(double x in new[]{0.0,position}){
                MatchCylinder(rows,x,0,s.bore,.35,s.t-.35);
                foreach(int side in new[]{-1,1}){
                    double u=x==0?-12.7:x+12.7;
                    MatchCylinder(rows,u,side*19.05,10,0,s.sink);
                    MatchCylinder(rows,u,side*19.05,5.5,s.sink,s.t);
                    MatchCylinder(rows,x,side*21,4.2,0,s.t);
                }
            }
            Require(rows.Count(c=>c.feature=="OuterRadius"&&Near(c.d,s.outer*2))==4,"Outer radius count");
            Require(rows.Count(c=>c.feature=="WindowRadius"&&Near(c.d,s.radius*2)&&Near(c.end,s.depth>0?s.depth:s.t))==8,"Window radius count");
            Require(cones==4,"Bearing lead count");
        }else{
            Require(Near(width,s.od)&&Near(height,s.od)&&Near(thickness,s.t+s.rise),"Hub extents");
            MatchCylinder(rows,0,0,s.od,s.rise+.5,s.rise+s.t-.5);
            MatchCylinder(rows,0,0,s.boss,.4,s.rise);
            for(int i=0;i<6;i++){
                double x=position/2*Math.Cos(i*Math.PI/3),y=position/2*Math.Sin(i*Math.PI/3);
                MatchCylinder(rows,x,y,9.5,s.rise,s.rise+s.sink);
                MatchCylinder(rows,x,y,5.2,s.rise+s.sink,s.rise+s.t);
            }
            Require(faces.Count(f=>Near(HexDistance(f),s.flat))==6,"Hex flats mismatch");
            Require(cones==3,"Hub chamfer count");
        }
        Require(sketches.Count==5,"Expected 5 fully defined sketches, saw "+sketches.Count);
        Require(doc.GetEquationMgr().GetCount()==(s.plate?35:29),"Equation count");
        return new {width_mm=width,height_mm=height,total_depth_mm=thickness,
            hex_across_flats_mm=s.plate?(double?)null:faces.Select(HexDistance).Where(x=>x>0).Average(),
            driver_mm=position,faces=faces.Length,conical_faces=cones,features=names,fully_defined_sketches=sketches.ToArray(),
            equations=doc.GetEquationMgr().GetCount(),volume_mm3=Volume(),independent_volume_mm3=expected,
            cylinders=rows.Select(c=>new{c.feature,x_mm=c.x,y_mm=c.y,diameter_mm=c.d,z_min_mm=c.start,z_max_mm=c.end}).ToArray()};
    }
    internal void MoveFine(Precise s,double position){
        Guard();
        string id=s.plate?"Pitch@Layout":"XB1@SK_BoltCircle";
        var dim=doc.Parameter(id) as IDimension;
        Require(dim!=null&&dim.DrivenState==2&&dim.SetSystemValue3(position/(s.plate?1000:2000),1,null)==0,"Cannot change "+id);
        Health(id);
    }
    internal void SaveMesh(string path){
        var mesh=((IPartDoc)doc).GetTessTriangles(true) as float[];
        Require(mesh!=null&&mesh.Length>9&&mesh.Length%9==0,"Tessellation failed");
        File.WriteAllText(path,DetailJson.Serialize(mesh.Select(v=>Math.Round(v*1000.0,5)).ToArray()));
    }
    internal void SaveStep(string path){
        Guard();doc.ClearSelection2(true);
        int err=0,warn=0;
        Require(!File.Exists(path)&&doc.Extension.SaveAs3(path,0,1,null,null,ref err,ref warn)&&err==0&&File.Exists(path),"STEP export failed "+err);
        string file=File.ReadAllText(path);
        Require(file.Contains("MANIFOLD_SOLID_BREP")&&file.Contains("END-ISO-10303-21;"),"STEP solid not confirmed");
    }
}
