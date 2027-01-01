using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed class Mk5Plan {
 internal readonly double length,width;
 internal readonly string library;
 internal readonly string[] ids={"A","B"};
 internal static string Digest(string id){
   return id=="A"?"D07A0DFDF836404899C204D94AF176E6D5BA1AF24BF857A2816E49E9AB5B2070":"CB7D454D6B81F6AA2D54F64B7B9BA7304AE1EDD5F5CB35BC2A2EA035D92EE4C8";
 }
 internal Mk5Plan(J a){
   length=Precise.Read(a,"length",736.6,560,840);
   width=Precise.Read(a,"width",685.8,560,840);
   library=System.Environment.GetEnvironmentVariable("FRC_CAD_LIBRARY")??Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments),"Codex","FRC-Library");
 }
 internal string Source(string id){return Path.Combine(library,"SDS","MK5n-"+id+".x_t");}
 internal string State(string id){
    if(!File.Exists(Source(id)))return "missing";
    return new FileInfo(Source(id)).Length<5000000&&Builder.LiftHash(Source(id))==Digest(id)?"verified":"revision_mismatch";
 }
 internal object Summary(){
    return new {profile="mk5n_frame",length_mm=length,width_mm=width,
      module_source="https://www.swervedrivespecialties.com/products/mk5n-swerve-module",
      guide="SDS MK5n v20260103 pp. 30,32,34",module_layout=new[]{"A","B","A","B"},
      required=ids.Select(id=>new{file="SDS/MK5n-"+id+".x_t",sha256=Digest(id),status=State(id)}).ToArray(),
      rail_lengths_mm=new[]{length-215.9,width-215.9},end_offsets_mm=new[]{6.35,44.45},through_mm=4.9784,
      inside_end_chamfer_mm=4.7625,tube_mm=new[]{25.4,50.8,2.032},axis_inset_mm=66.675,
      shaft_spans_mm=new[]{length-133.35,width-133.35},steer_candidate="WCP-0941",drive_candidate="WCP-0940",
      scope="Static fit with four supplier reference modules. Motor and CANcoder candidates are not installed. Check fasteners, plate clearance, wiring, loads and game rules."};
 }
}
internal sealed partial class Builder {
 const double inset=107.95;
 void Rail5(double side,string key,bool bridge){
    double len=side-inset*2;
    FuelLog(key+" "+len);
    Stock("RectangularTube",len,25.4,50.8,0);
    int n=0;doc.ClearSelection2(true);
    for(IFeature f=doc.FirstFeature() as IFeature;f!=null;f=f.GetNextFeature() as IFeature)
      if(f.GetTypeName2()=="RefPlane"&&++n==3){Require(f.Select2(false,0),"End plane");break;}
    sk=doc.SketchManager;sk.InsertSketch(true);sk.AddToDB=true;
    var o=Datum();sk.AddToDB=false;Relation("sgFIXED",o);
    double t=2.032;
    Polygon(new[]{XY(-t,t),XY(t-50.8,t),XY(t-50.8,25.4-t),XY(-t,25.4-t)},o,"C");
    Cut("Hollow",0);
    CheckVolume(len*(25.4*50.8-(25.4-2*t)*(50.8-2*t)));
    BeginCut();o=Datum();sk.AddToDB=false;Relation("sgFIXED",o);
    const double d=4.7625;
    Polygon(new[]{XY(-1,25.4-d-1),XY(-1,26.4),XY(d+1,26.4)},o,"L");
    Polygon(new[]{XY(len+1,25.4-d-1),XY(len+1,26.4),XY(len-d-1,26.4)},o,"R");
    Cut("WheelClearance",0);
    GroupDrill("ModuleMounts",4.9784,new List<double[]>{XY(6.35,12.7),XY(44.45,12.7),XY(len-6.35,12.7),XY(len-44.45,12.7)});
    if(bridge)GroupDrill("BridgeHoles",5.4,new List<double[]>{XY(len/2-25.4,12.7),XY(len/2+25.4,12.7)});
    Register(key,.19,.31,.43);
 }
 void Import5(Mk5Plan p,string id){
    int err=0;
    string src=p.Source(id);
    string temp=Path.Combine(folder,"Layout"+id+".x_t");
    File.Copy(src,temp);Require(LiftHash(temp)==Mk5Plan.Digest(id),"Unrecognized supplier revision");
    doc=app.LoadFile4(temp,"r",null,ref err) as IModelDoc2;
    Require(doc!=null&&doc.GetType()==1&&err==0,"Load "+id+" err "+err);
    owned.Add(doc);Guard();
    Require(((object[])((IPartDoc)doc).GetBodies2(0,false)).Length==10,"Module count");
    Reopen(Save("MK5n_"+id));
    FuelLog("Imported "+id);
 }
 void Build5(Mk5Plan p){
    double L=p.length,W5=p.width;
    Rail5(L,"N_End",false);Rail5(W5,"N_Side",true);
    PerimeterTube("S_Bridge",L,25.4,true);
    PerimeterLink();
    foreach(var id in p.ids)Import5(p,id);
    New(true);
    FramePlace("N_End",inset,0,44.45,0);FramePlace("N_End",L-inset,W5,44.45,2);
    FramePlace("N_Side",L,inset,44.45,1);FramePlace("N_Side",0,W5-inset,44.45,3);
    FramePlace("S_Bridge",25.4,W5/2-12.7,44.45,0);
    FramePlace("S_Link",0,W5/2-38.1,95.25,0);FramePlace("S_Link",L,W5/2+38.1,95.25,2);
    var rails=FuelComponents(true).Where(k=>FuelKey(k)=="N_End").OrderBy(k=>Pose(k)[10]).ToArray();
    for(int i=0;i<4;i++){
      double c=Math.Round(Math.Cos(i*Math.PI/2)),s=Math.Round(Math.Sin(i*Math.PI/2));
      double x=i==0||i==3?0:L,y=i<2?0:W5;
      bool a=i%2==0;
      var mod=Place(a?"MK5n_A":"MK5n_B",x,y,0,false);
      var mat=a?new double[]{-c,-s,0, 0,0,1, -s,c,0, x/1000,y/1000,0,1,0,0,0}:
                new double[]{s,-c,0, 0,0,1, -c,-s,0, x/1000,y/1000,0,1,0,0,0};
      mod.Transform2=(MathTransform)((IMathUtility)app.GetMathUtility()).CreateTransform(mat);
      Attach5(mod,rails[i/2],mat,x,y,L,W5);
      Require(Pose(mod).Zip(mat,(v,q)=>Math.Abs(v-q)).Max()<1e-7,"Shifted "+String.Join(",",Pose(mod)));
      FuelLog("Corner "+i+" aligned");
    }
    doc.ShowNamedView2("",7);doc.ViewZoomtofit2();
    Reopen(Save("FRC_MK5n"));
    var parts=FuelComponents(true);
    Require(parts.Length==11&&JointCount()==8,"Tree");
    foreach(var member in parts){
     Require(member.GetSuppression2()==2&&member.GetModelDoc2()!=null&&String.Equals(Path.GetDirectoryName(member.GetPathName()),folder,StringComparison.OrdinalIgnoreCase),"External reference");
     if(FuelKey(member).StartsWith("MK5n"))Require(member.GetConstrainedStatus()==3,"Module DOF");
    }
    var m=Assy.InterferenceDetectionManager;
    try{
      m.TreatCoincidenceAsInterference=false;
      var hits=m.GetInterferences() as object[]??new object[0];
      FuelLog("Hits "+m.GetInterferenceCount());
      foreach(IInterference hit in hits)FuelLog(String.Join(",",((object[])hit.Components).Cast<IComponent2>().Select(z=>z.Name2))+" "+hit.Volume*1e9);
      Require(hits.Length==0&&m.GetInterferenceCount()==0,"Static fit");
    }finally{m.Done();}
    SaveStep(Path.Combine(folder,"FRC_MK5n.STEP"));
    int e=0,w=0;
    Require(doc.Save3(1,ref e,ref w)&&e==0,"Rebuilt frame save");
    var rows=parts.Select(k=>new {id=k.Name2,key=FuelKey(k),state=k.GetConstrainedStatus(),pose=Pose(k),solids=((object[])((IPartDoc)k.GetModelDoc2()).GetBodies2(0,false)).Length}).ToArray();
    Require(rows.Sum(k=>k.solids)==47,"Expected 47 solids");
    File.WriteAllText(Path.Combine(folder,"mk5n-poses.json"),DetailJson.Serialize(new{revision=app.RevisionNumber(),rows,clashes=0,mates=8,warnings=w}));
    FuelLog("Verified");
 }
 void Attach5(IComponent2 mod,IComponent2 rail,double[] tr,double x,double y,double L,double W5){
    double px=x==0?114.3:L-114.3,py=y==0?12.7:W5-12.7;
    IEntity pilot=null,seat=null,shaft=null;
    foreach(IBody2 b in (object[])((IPartDoc)mod.GetModelDoc2()).GetBodies2(0,false)){
      double a,v,z;
      b.GetExtremePoint(0,-1,0,out a,out v,out z);
      if(Math.Abs(v-.0365125)>1e-5)continue;
      foreach(IFace2 f in (object[])b.GetFaces()){
        var su=(ISurface)f.GetSurface();
        if(su.IsPlane()){
           var box=(double[])f.GetBox();
           if(Math.Abs(box[1]-.04445)+Math.Abs(box[4]-.04445)<1e-6&&f.GetArea()>.001)seat=mod.GetCorresponding(f) as IEntity;
        }else if(su.IsCylinder()){
           var p=(double[])su.CylinderParams;
           double u=1000*(tr[9]+p[0]*tr[0]+p[2]*tr[6]),w=1000*(tr[10]+p[0]*tr[1]+p[2]*tr[7]);
           if(Math.Abs(u-px)+Math.Abs(w-py)<.001&&Math.Abs(p[6]-.0024892)<1e-7)pilot=mod.GetCorresponding(f) as IEntity;
        }
      }
    }
    var rt=Pose(rail);
    foreach(IFace2 f in (object[])((IBody2)((object[])((IPartDoc)rail.GetModelDoc2()).GetBodies2(0,false))[0]).GetFaces()){
       var su=(ISurface)f.GetSurface();if(!su.IsCylinder())continue;
       var p=(double[])su.CylinderParams;
       if(Math.Abs((rt[9]+p[0]*rt[0])*1000-px)<.001&&Math.Abs(p[6]-.0024892)<1e-7)shaft=rail.GetCorresponding(f) as IEntity;
    }
    Require(shaft!=null&&pilot!=null&&seat!=null,"Missing interfaces "+(shaft!=null)+" "+(pilot!=null)+" "+(seat!=null));
    Mate(shaft,pilot,true,0,true);Require(doc.EditRebuild3(),"Pilot");
    var sel=((ISelectionMgr)doc.SelectionManager).CreateSelectData();sel.Mark=1;doc.ClearSelection2(true);
    Require(Face(rail,false,0).Select4(false,sel)&&seat.Select4(true,sel),"Seats");
    int err;
    var m=Assy.AddMate5(0,2,false,0,0,0,1,1,0,0,0,false,false,0,out err);
    Require(m!=null&&err==1&&doc.EditRebuild3(),"Seat "+err);
    doc.ClearSelection2(true);
 }
 internal static object BuildMk5(string folder,Mk5Plan p){
    foreach(var id in p.ids)if(p.State(id)!="verified")throw new ArgumentException("SDS/MK5n-"+id+".x_t "+p.State(id)+" in local FRC_CAD_LIBRARY");
    using(var b=new Builder(folder)){b.Build5(p);}
    var digest=Directory.GetFiles(folder).Where(f=>new[]{".SLDASM",".SLDPRT",".STEP",".x_t",".json"}.Contains(Path.GetExtension(f)))
        .ToDictionary(f=>Path.GetFileName(f),LiftHash);
    File.WriteAllText(Path.Combine(folder,"mk5n.json"),DetailJson.Serialize(new {spec=p.Summary(),sha256=digest}));
    return new {model="mk5n_frame",primary=Path.Combine(folder,"FRC_MK5n.SLDASM"),parameters=p.Summary()};
 }
}
