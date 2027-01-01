using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed class PerimeterSpec {
    internal readonly double length,width;
    internal const double W=25.4,H=50.8,T=2.032,Plate=3.175,Row=15.875;
    internal const double Axis=Row+69.85;
    internal static readonly double[] Pattern={Axis-19.05,Axis+6.35,Axis+31.75,Axis+57.15};
    internal PerimeterSpec(J a){
        length=Precise.Read(a,"length",736.6,560,840);
        width=Precise.Read(a,"width",685.8,560,840);
    }
    internal object Summary(){
        return new {profile="swerve_frame",length_mm=length,width_mm=width,tube_mm=new[]{W,H,T},
            plate_mm=Plate,axis_inset_mm=Axis,axis_span_mm=new[]{length-2*Axis,width-2*Axis},
            axes_mm=new[]{new[]{Axis,Axis},new[]{length-Axis,Axis},new[]{length-Axis,width-Axis},new[]{Axis,width-Axis}},
            mounting_row_inset_mm=Row,mounting_stations_mm=Pattern,sleeve_od_mm=8,sleeve_id_mm=5.4,
            scope="Fixed frame study. Nominal eight-hole corner interface only. Sleeves are illustrative. Check actual module revision, fits, preload, fastener access, bumpers and loads."};
    }
}
internal sealed partial class Builder {
    void PerimeterTube(string key,double length,double trim,bool cross){
        double w=PerimeterSpec.W,h=PerimeterSpec.H,t=PerimeterSpec.T;
        double len=length-2*trim;
        FuelLog("Tube "+key);
        Stock("TubeBlank",len,w,h,0);
        int n=0;doc.ClearSelection2(true);
        for(IFeature f=doc.FirstFeature() as IFeature;f!=null;f=f.GetNextFeature() as IFeature)
            if(f.GetTypeName2()=="RefPlane"&&++n==3){Require(f.Select2(false,0),"Tube end plane");break;}
        sk=doc.SketchManager;sk.InsertSketch(true);sk.AddToDB=true;
        var zero=Datum();sk.AddToDB=false;Relation("sgFIXED",zero);
        Polygon(new[]{XY(-t,t),XY(t-h,t),XY(t-h,w-t),XY(-t,w-t)},zero,"Core");
        Cut("Core",0);
        double area=w*h-(w-2*t)*(h-2*t);
        CheckVolume(area*len);
        var holes=new List<double[]>();
        if(!cross){
            foreach(double x in PerimeterSpec.Pattern){
                holes.Add(XY(x-trim,PerimeterSpec.Row));holes.Add(XY(length-x-trim,PerimeterSpec.Row));
            }
            GroupDrill("SleeveSeats",8,holes);
        }
        var joins=new List<double[]>();
        if(cross)foreach(double x in new[]{12.7,38.1}){
            joins.Add(XY(x,12.7));joins.Add(XY(len-x,12.7));
        }
        else if(trim>0)foreach(double off in new[]{-25.4,25.4})joins.Add(XY(len/2+off,12.7));
        if(joins.Count>0)GroupDrill("BridgeHoles",5.4,joins);
        CheckVolume(area*len-2*t*Math.PI*(16*holes.Count+7.29*joins.Count));
        Register(key,.19,.31,.43);
    }
    void PerimeterParts(PerimeterSpec p){
        PerimeterTube("S_End",p.length,0,false);
        PerimeterTube("S_Side",p.width,25.4,false);
        PerimeterTube("S_Bridge",p.length,25.4,true);
        FuelLog("Gussets");
        New(false);var o=Datum();sk.AddToDB=false;Relation("sgFIXED",o);
        Polygon(new[]{XY(0,0),XY(158.75,0),XY(158.75,25.4),XY(25.4,25.4),XY(25.4,158.75),XY(0,158.75)},o,"L");
        Finish("CornerWeb",.003175);
        Rounds("InsideBlend",19.05,1,(x,y)=>Near(x,25.4)&&Near(y,25.4));
        Rounds("EndBlend",7.5,4,(x,y)=>Near(x,158.75)||Near(y,158.75));
        Rounds("OuterHeel",5,1,(x,y)=>Near(x,0)&&Near(y,0));
        GroupDrill("Mounts",5.4,PerimeterSpec.Pattern.SelectMany(x=>new[]{XY(x,15.875),XY(15.875,x)}).ToList());
        GroupDrill("Relief",12,new List<double[]>{XY(14,14),XY(39,13),XY(13,39)});
        Register("S_Corner",.06,.65,.62);
        PerimeterLink();
        Round("Sleeve",.008,.0508,.0054);Register("S_Sleeve",.92,.59,.13);
    }
    void PerimeterLink(){
        New(false);var o=Datum();sk.AddToDB=false;Relation("sgFIXED",o);
        Polygon(new[]{XY(0,0),XY(25.4,0),XY(76.2,25.4),XY(76.2,50.8),XY(25.4,76.2),XY(0,76.2)},o,"B");
        Finish("BridgeWeb",.003175);
        Rounds("Corners",6,6,(x,y)=>true);
        GroupDrill("BridgeMounts",5.4,new List<double[]>{XY(12.7,12.7),XY(12.7,63.5),XY(38.1,38.1),XY(63.5,38.1)});
        GroupDrill("Relief",19.05,new List<double[]>{XY(17.5,38.1)});
        Register("S_Link",.06,.65,.62);

    }
    void FramePlace(string key,double x,double y,double z,int turn){
        var c=Place(key,x,y,z,false);
        c.Transform2=Transform(x,y,z,turn*Math.PI/2);
        Require(c.Select4(false,null,false),"Fix member");Assy.FixComponent();doc.ClearSelection2(true);
        CheckPosition(c,x,y,z);Require(c.IsFixed(),key);
    }
    void PerimeterAssembly(PerimeterSpec p){
        New(true);
        double l=p.length,w=p.width;
        FramePlace("S_End",0,0,0,0);FramePlace("S_End",l,w,0,2);
        FramePlace("S_Side",l,25.4,0,1);FramePlace("S_Side",0,w-25.4,0,3);
        FramePlace("S_Bridge",25.4,w/2-12.7,0,0);
        FramePlace("S_Link",0,w/2-38.1,50.8,0);FramePlace("S_Link",l,w/2+38.1,50.8,2);
        for(int i=0;i<4;i++){
            double x=i==1||i==2?l:0,y=i>1?w:0;
            FramePlace("S_Corner",x,y,-3.175,i);
            foreach(double s in PerimeterSpec.Pattern){
                FramePlace("S_Sleeve",x==0?s:l-s,y==0?15.875:w-15.875,0,0);
                FramePlace("S_Sleeve",x==0?15.875:l-15.875,y==0?s:w-s,0,0);
            }
        }
        Require(doc.EditRebuild3(),"Frame solve");doc.ShowNamedView2("",7);doc.ViewZoomtofit2();
        Reopen(Save("FRC_SwerveFrame"));
        var parts=FuelComponents(true);
        Require(parts.Length==43&&parts.All(c=>c.IsFixed()&&c.GetSuppression2()==2&&
            String.Equals(Path.GetDirectoryName(c.GetPathName()),folder,StringComparison.OrdinalIgnoreCase)),"Frame references");
        Require(ClashCount()==0,"Frame interference");
        SaveStep(Path.Combine(folder,"FRC_SwerveFrame.STEP"));
        FuelLog("Reopened 43 fixed components, zero interferences");
    }
    internal static object BuildPerimeter(string folder,PerimeterSpec p){
        string file=Path.Combine(folder,"FRC_SwerveFrame.SLDASM");
        Dictionary<string,double> volumes;
        using(var b=new Builder(folder)){
            b.PerimeterParts(p);b.PerimeterAssembly(p);volumes=b.fuelParts;
        }
        var stamp=LiftHash(file);
        var counts=new Dictionary<string,int>{{"S_End",2},{"S_Side",2},{"S_Bridge",1},{"S_Corner",4},{"S_Link",2},{"S_Sleeve",32}};
        var bom=counts.Select(k=>new {part=k.Key,quantity=k.Value,unit_volume_mm3=volumes[k.Key],
            kind=k.Key=="S_Sleeve"?"simplified_unverified":"fabrication_candidate",sha256=LiftHash(Path.Combine(folder,k.Key+".SLDPRT"))}).ToArray();
        File.WriteAllText(Path.Combine(folder,"frame.json"),DetailJson.Serialize(new {spec=p.Summary(),assembly_sha256=stamp,
            step_sha256=LiftHash(Path.Combine(folder,"FRC_SwerveFrame.STEP")),fixed_instances=43,clashes=0,bom}));
        return new {model="swerve_frame",primary=file,parameters=p.Summary()};
    }
}
