using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed class FuelSpec{
    internal const double T=6.35,Fuel=150.114,Fly=101.6,Feed=98,Pitch=150,Axle=12.7,Bearing=28.575,WheelW=38.1;
    internal const double BeltR=60/Math.PI;
    internal double span,compression,p;
    internal double rear{get{return span+2*T;}}
    internal FuelSpec(J a){
        span=Precise.Read(a,"inside_width",184,178,220);
        compression=Precise.Read(a,"compression",6,4,10);
        p=Fly+Fuel-compression;
    }
    internal object Summary(){
        // Contact with the middle tire on the centerline, undeformed nominal sphere.
        double upper=.5*Math.Sqrt((Fuel+Fly)*(Fuel+Fly)-p*p);
        double lower=.5*Math.Sqrt((Fuel+Feed)*(Fuel+Feed)-p*p);
        double free=Math.Max(0,Pitch-upper-lower);
        return new {profile="fuel_module",fuel_diameter_mm=Fuel,inside_width_mm=span,axis_spacing_mm=p,stage_spacing_mm=Pitch,
            lower_release_y_mm=-Pitch+lower,upper_entry_y_mm=-upper,uncontacted_travel_mm=free,
            handoff_review_required=free>0,
            flywheel_mm=Fly,feeder_mm=Feed,upper_gap_mm=p-Fly,lower_gap_mm=p-Feed,compression_mm=compression,
            feed_interference_mm=Fuel-(p-Feed),guide_gap_mm=span-16,guide_clearance_per_side_mm=(span-16-Fuel)/2,
            belt_pitch_mm=5,pulley_teeth=24,belt_teeth=84,belt_pitch_length_mm=420,nominal_ratio=1,
            scope="Stationary layout for the 2026 FRC foam ball. Belt and motor envelopes, no torque, trajectory, deformation or rule validation."};
    }
}
internal sealed partial class Builder{
    const double FT=FuelSpec.T;
    static double[] TieY={-175,-75,25};
    static double[] TieX(double p){return new[]{-56.0,p+56};}
    static double[] GearX(double p){return new[]{0.0,p};}
    static double[] GearY={0,-150};
    static string FuelKey(IComponent2 c){return Path.GetFileNameWithoutExtension(c.GetPathName());}
    void GroupDrill(string name,double d,List<double[]> points){
        BeginCut();var origin=Datum();
        var circles=points.Select(v=>(object)sk.CreateCircleByRadius(v[0]/1000,v[1]/1000,0,d/2000)).ToArray();
        sk.AddToDB=false;Relation("sgFIXED",origin);
        WithDims(()=>{
            for(int i=0;i<points.Count;i++){
                Locate(origin,Center(circles[i]),points[i][0],points[i][1],"D"+i);
                if(i==0)Dim("Hole",d/1000,.012,.013,'D',circles[i]);
                else Relation("sgSAMELENGTH",circles[0],circles[i]);
            }
        });
        Cut(name,0);
    }
    void FrameSkin(double p){
        New(false);var origin=Datum();sk.AddToDB=false;Relation("sgFIXED",origin);
        Polygon(new[]{XY(-70,-190),XY(p+70,-190),XY(p+70,40),XY(-70,40)},origin,"L");
        Finish("Panel",FT/1000);
        Rounds("RoundCorners",18,4,(x,y)=>true);
        GroupDrill("BearingSeats",FuelSpec.Bearing,(from x in GearX(p) from y in GearY select XY(x,y)).ToList());
        GroupDrill("Ties",5.5,(from x in TieX(p) from y in TieY select XY(x,y)).ToList());
        BeginCut();origin=Datum();sk.AddToDB=false;Relation("sgFIXED",origin);
        Polygon(new[]{XY(58,-162),XY(p-58,-162),XY(p-58,12),XY(58,12)},origin,"W");
        foreach(int k in new[]{0,1}){
            double x=k*p;
            Polygon(new[]{XY(x-34,-105),XY(x+34,-105),XY(x+34,-45),XY(x-34,-45)},origin,"V"+k);
        }
        Cut("SightWindows",0);
        Rounds("WindowRadius",12,12,(x,y)=>Near(y,-105)||Near(y,-45)||Near(y,12)||Near(y,-162));
        BreakEdges("SeatLead",FuelSpec.Bearing,.25,8,(x,y,z)=>true);
    }
    static Envelope BeltLoop(double r){
        Func<double,J> site=y=>new J{{"x_mm",0},{"y_mm",y},{"diameter_mm",10},{"rim_mm",r-5}};
        return new Envelope(new J{{"holes_mm",new object[]{site(0),site(-150)}},{"thickness_mm",12},{"windows","none"}});
    }
    void BeltBand(){
        TangentOutline(BeltLoop(FuelSpec.BeltR+1.5));
        TangentOutline(BeltLoop(FuelSpec.BeltR-1.5),true);
        CheckVolume(420*3*12);
    }
    void Paint(double r,double g,double b){
        doc.MaterialPropertyValues=new[]{r,g,b,.35,.78,.27,.25,0,0};
    }
    readonly Dictionary<string,double> fuelParts=new Dictionary<string,double>();
    void Register(string id,double r,double g,double b){
        Health(id);Solid();Paint(r,g,b);doc.ViewZoomtofit2();
        double volume=Volume();Require(volume>0,"Empty "+id);
        Save(id);fuelParts.Add(id,volume);
    }
    void FuelParts(FuelSpec s){
        FrameSkin(s.p);Register("F_Panel",.035,.32,.52);
        BeltBand();Register("F_Belt",.08,.1,.13);
        Round("Core",.063,.0381,.0127);
        BoltPattern("BoltCircle",44,9,0);
        BreakEdges("Edge",63,.6,2,(x,y,z)=>true);
        Register("F_Core",.84,.53,.15);
        Stock("Guide",14,206,8,0);Register("F_Guide",.08,.55,.5);
        Action<string,double,double,double> make=(name,d,l,h)=>{
            Round(name,d/1000,l/1000,h/1000);
            CheckVolume((VCircle(d)-VCircle(h))*l);
            switch(name){
             case "F_Fly":Register(name,.055,.09,.14);break;
             case "F_Feed":Register(name,.14,.56,.42);break;
             case "F_Pulley":case "F_Flange":Register(name,.89,.39,.08);break;
             case "F_MotorEnvelope":Register(name,.12,.17,.24);break;
             case "F_Tie":Register(name,.21,.42,.56);break;
             default:Register(name,.60,.67,.72);break;
            }
        };
        make("F_Fly",101.6,38.1,63);make("F_Feed",98,38.1,63);
        make("F_Axle",12.7,s.rear+54,0);make("F_Bearing",28.575,FT,12.7);
        make("F_Collar",22,8,12.7);make("F_Spacer",20,13.9,12.7);
        make("F_Tie",16,s.span,5.2);
        make("F_Pin",5,FT+10,0);make("F_Cap",10,4,0);
        make("F_Pulley",2*FuelSpec.BeltR-3.1,14,12.7);
        make("F_Flange",44,1.5,12.7);
        make("F_MotorMount",46,18,32);
        make("F_MotorEnvelope",60,83,12.7);
    }
}
