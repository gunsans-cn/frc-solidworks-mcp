using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using J=System.Collections.Generic.Dictionary<string,object>;

internal static class Design {
    const double ShaftD=12.7, Bore=28.575, T=6.35, Edge=25;
    sealed class Spec {
        internal double pitch,length,diameter;
        internal string token;
        internal DateTime expires;
        internal string kind;
        internal Precise detail;
        internal CornerPlanData corner;
        internal Envelope envelope;
        internal FuelSpec fuel;
        internal PivotSpec pivot;
        internal Mk5Plan mk5;
        internal PerimeterSpec perimeter;
        internal CompoundSpec compound;
        internal LiftSpec lift;
        internal VehicleSpec vehicle;
        internal TransmissionSpec transmission;
    }
    static Spec pending;
    internal static object TransmissionPlan(J a){
        pending=null;var t=new TransmissionSpec(a);
        pending=new Spec{kind="transmission",transmission=t,token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        return new {model=pending.kind,parameters=t.Summary(),pending.token,expires_utc=pending.expires.ToString("o")};
    }
    internal static object VehiclePlan(J a,bool guarded=false,bool drawings=false,bool powered=false){
        pending=null;var s=new VehicleSpec(a,guarded,drawings,powered);
        pending=new Spec{kind=powered?"integrated_vehicle":drawings?"vehicle_drawings":guarded?"guard_vehicle":"vehicle_sweep",vehicle=s,token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        return new {model=pending.kind,parameters=s.Summary(),pending.token,expires_utc=pending.expires.ToString("o")};
    }
    internal static object Mk5nPlan(J a){
        pending=null;var s=new Mk5Plan(a);
        pending=new Spec{kind="mk5n_frame",mk5=s,token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        return new {model=pending.kind,parameters=s.Summary(),pending.token,expires_utc=pending.expires.ToString("o")};
    }
    internal static object PerimeterPlan(J a){
        pending=null;var s=new PerimeterSpec(a);
        pending=new Spec{kind="swerve_frame",perimeter=s,token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        return new {model=pending.kind,parameters=s.Summary(),pending.token,expires_utc=pending.expires.ToString("o")};
    }
    internal static object CompoundPlan(J a){
        pending=null;var s=new CompoundSpec(a);
        pending=new Spec{kind="compound_drive",compound=s,token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        return new {model=pending.kind,parameters=s.Summary(),pending.token,expires_utc=pending.expires.ToString("o")};
    }
    internal static object LiftPlan(J a){
        pending=null;var s=new LiftSpec(a);
        pending=new Spec{kind="cascade_lift",lift=s,token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        return new {model=pending.kind,parameters=s.Summary(),pending.token,expires_utc=pending.expires.ToString("o")};
    }
    internal static object PivotPlan(J a){
        pending=null;var s=new PivotSpec(a);
        pending=new Spec{kind="sensor_pivot",pivot=s,token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        return new {model=pending.kind,parameters=s.Summary(),pending.token,expires_utc=pending.expires.ToString("o")};
    }
    internal static object FuelPlan(J a){
        pending=null;var s=new FuelSpec(a);
        pending=new Spec{kind="fuel_module",fuel=s,token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        return new {model=pending.kind,parameters=s.Summary(),pending.token,expires_utc=pending.expires.ToString("o")};
    }
    internal static object EnvelopePlan(J a){
        pending=null;
        var x=new Envelope(a);
        pending=new Spec{kind="envelope_plate",envelope=x,token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        return new {model=pending.kind,parameters=x.Summary(),pending.token,expires_utc=pending.expires.ToString("o"),
            note="Convex outer tangent envelope. Windows use fixed sketch dimensions. Replan after hole changes. No load, fit or swept volume validation."};
    }
    internal static object CornerPlan(J a){
        pending=null;
        var c=new CornerPlanData(a);
        pending=new Spec{kind="corner_plate",corner=c,token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        return new {model=pending.kind,parameters=c.Summary(),pending.token,expires_utc=pending.expires.ToString("o"),
            note="Study only. New part, no vendor compatibility claim. Five counterbores and six blind pockets on Z=0."};
    }
    internal static object DetailPlan(J a){
        pending=null;
        var d=new Precise(a);
        pending=new Spec{kind=d.Kind,detail=d,token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        return new {model=d.Kind,parameters=d.Summary(),pending.token,expires_utc=pending.expires.ToString("o"),
          note="Nominal design. Check fasteners, machining fits, tooling, loads and interfaces. Builds new SLDPRT, STEP and inspection files."};
    }
    static double Input(J args,string name,double lo,double hi){
        object raw=args[name];
        if(!(raw is double||raw is decimal||raw is int||raw is long))throw new Exception("Number required "+name);
        double n=Convert.ToDouble(raw,CultureInfo.InvariantCulture);
        if(!(n>=lo&&n<=hi))throw new Exception("Out of range "+name);
        return n;
    }
    internal static object Compare(J a){
        double pitch=Input(a,"belt_pitch_mm",1,20),od=Input(a,"roller_od_mm",20,56);
        double lo=Input(a,"gap_min_mm",0,230),hi=Input(a,"gap_max_mm",0,230);
        if(lo>hi||!(a["pulley_teeth"] is int))throw new Exception("Invalid gap or pulley");
        int z=(int)Input(a,"pulley_teeth",5,300);
        var stock=a["belt_teeth"] as object[];
        if(stock==null||stock.Length<1||stock.Length>64||stock.Any(v=>!(v is int)||(int)v<5||(int)v>2000))
            throw new Exception("Invalid belt teeth");
        var rows=stock.Cast<int>().Distinct().OrderBy(v=>v).Select(n=>{
            double center=(n-z)*pitch/2,gap=center-od;
            string reason=center<=pitch*z/Math.PI?"pitch circles overlap":
                center<40||center>250?"outside robot template":
                gap<=0?"roller collision":gap<lo-1e-8||gap>hi+1e-8?"gap outside range":null;
            return new {belt_teeth=n,pitch_mm=center,roller_gap_mm=gap,frame_length_mm=center+500,eligible=reason==null,reason};
        }).ToArray();
        return new {rows,recommended=rows.FirstOrDefault(r=>r.eligible),scope="Shortest frame within specified ideal gap. No hardware or tensioning allowance."};
    }
    internal static object Plan(J args){
        pending=null;
        var spec=new Spec{kind=(string)args["model"],pitch=Input(args,"pitch_mm",40,500),length=Input(args,"span_mm",50,900),
            diameter=Input(args,"roller_od_mm",20,200),token=Guid.NewGuid().ToString("N"),expires=DateTime.UtcNow.AddMinutes(5)};
        if(spec.kind!="plate"&&spec.kind!="twin_roller"&&spec.kind!="robot")throw new Exception("Unknown model");
        if(spec.kind=="robot"&&(spec.length<300||spec.length>600||spec.pitch>250||spec.diameter>56))
            throw new Exception("Robot template requires span 300..600, pitch 40..250 and OD 20..56 mm");
        if(spec.kind!="plate"&&spec.pitch<=spec.diameter)throw new Exception("Rollers touch or overlap");
        pending=spec;
        return new {model=spec.kind,spec.token,expires_utc=spec.expires.ToString("o"),
            plate_mm=new {width=spec.pitch+2*Edge,height=60,thickness=T,pitch=spec.pitch,bore=Bore,edge_ligament=Edge-Bore/2},
            module_mm=spec.kind=="plate"?null:new {roller_length=spec.length,od=spec.diameter,gap=spec.pitch-spec.diameter,shaft_length=spec.length+40,shaft_od=ShaftD},
            chassis_mm=spec.kind=="robot"?new {length=spec.pitch+500,overall_width=spec.length+141.75,ground_clearance=25.4,wheelbase=spec.pitch+330,rail_wall=1.5875}:null,
            notes="Concept geometry only. Plain round shafts, simplified supports, no fasteners, tolerances or working drive. Build starts a private CAD process and saves NEW native files."};
    }
    internal static object Build(string token,string root){
        using(var gate=new System.Threading.Mutex(false,@"Local\CodexFrcSolidWorksBuild")){
            bool locked;
            try{locked=gate.WaitOne(0);}catch(System.Threading.AbandonedMutexException){locked=true;}
            if(!locked)throw new Exception("A CAD build is already running in this Windows session.");
            try{return Generate(token,root);}finally{gate.ReleaseMutex();}
        }
    }
    static object Generate(string token,string root){
        var s=pending;
        if(s==null||s.token!=token)throw new Exception("Invalid or consumed build token");
        pending=null;
        if(DateTime.UtcNow>s.expires)throw new Exception("Expired build plan");
        var target=Path.Combine(root,"FRC-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
        string primary;
        var files=new List<string>();
        var tests=new List<string>();
        try{
            if(s.transmission!=null)return Builder.TransmissionBuild(target,s.transmission);
            if(s.vehicle!=null)return Builder.VehicleBuild(target,s.vehicle);
            if(s.mk5!=null)return Builder.BuildMk5(target,s.mk5);
            if(s.perimeter!=null)return Builder.BuildPerimeter(target,s.perimeter);
            if(s.compound!=null)return Builder.BuildCompound(target,s.compound);
            if(s.lift!=null)return Builder.BuildLift(target,s.lift);
            if(s.pivot!=null)return Builder.BuildPivot(target,s.pivot);
            if(s.fuel!=null)return Builder.FuelBuild(target,s.fuel);
            if(s.envelope!=null)return Builder.MakeEnvelope(target,s.envelope);
            if(s.corner!=null)return s.corner.Generate(target);
            if(s.detail!=null)return s.detail.Generate(target);
            using(var b=new Builder(target)){
                double pitch=s.pitch;
                b.Plate(pitch/1000,Edge/1000,.06,Bore/1000,T/1000);
                primary=b.Save("Sideplate");files.Add(primary);b.Reopen(primary);
                b.CheckVolume(((pitch+Edge*2)*60-Math.PI*Bore*Bore/2)*T);
                b.CheckPitch(pitch,Bore);
                b.EditPitch(pitch+5);b.CheckPitch(pitch+5,Bore);
                b.EditPitch(pitch);b.CheckPitch(pitch,Bore);
                tests.Add("Plate: solid volume, reopen, hole axes, pitch +5 mm and restore");
                if(s.kind!="plate"){
                    Action<string,double,double,double> make=(name,od,depth,id)=>{
                        b.Round(name,od/1000,depth/1000,id/1000);
                        string part=b.Save(name);files.Add(part);b.Reopen(part);
                        b.CheckVolume(Math.PI*(od*od-id*id)*depth/4);
                        tests.Add(name+": one solid, reopen and volume");
                    };
                    make("Shaft",ShaftD,s.length+40,0);
                    make("Roller",s.diameter,s.length,ShaftD);
                    make("Support",Bore,T,ShaftD);
                    bool robot=s.kind=="robot";
                    if(robot)b.FrameParts(pitch,s.length,files,tests,make);
                    b.Assemble(pitch,s.length,ShaftD,T,robot);
                    primary=b.Save(robot?"FRC_Layout":"TwinRoller");files.Add(primary);b.Reopen(primary);
                    b.VerifyModule(pitch,s.length,T,robot);
                    tests.Add((robot?"27":"10")+" resolved components, local references, reopen, both rollers +0.35/-0.65/0 rad, no static interference");
                    if(robot)tests.Add("All four wheels +0.25/0 rad, rail orientation and equipment placement");
                }
            }
        }catch(Exception e){throw new Exception("Build incomplete. Do not use partial files in "+target+". "+e.Message,e);}
        var report=new {model=s.kind,pitch_mm=s.pitch,span_mm=s.length,roller_od_mm=s.diameter,primary=Path.GetFileName(primary),files=files.Select(Path.GetFileName).ToArray(),tests,scope="Concept only. Check tolerances, retention, drive and load before fabrication."};
        File.WriteAllText(Path.Combine(target,"verification.json"),new JavaScriptSerializer().Serialize(report));
        return new {model=s.kind,primary,files,tests,report.scope};
    }
}
