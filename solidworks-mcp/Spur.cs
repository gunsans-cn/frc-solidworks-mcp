using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using J=System.Collections.Generic.Dictionary<string,object>;

// Reviewed geometry only. This family does not establish strength, tooth phase or procurement status.
internal static class Spur {
    public sealed class Gear {
        public string sku {get;set;}
        public string material {get;set;}
        public int teeth {get;set;}
        public double pitch_in {get;set;}
        public double od_in {get;set;}
    }
    public sealed class Adapter {
        public string sku {get;set;}
        public double length_mm {get;set;}
        public bool verified_step {get;set;}
    }
    public sealed class AdapterFamily {
        public string vendor {get;set;}
        public string source {get;set;}
        public string drawing {get;set;}
        public string step {get;set;}
        public string sha256 {get;set;}
        public string input {get;set;}
        public double output_hex_mm {get;set;}
        public Adapter[] variants {get;set;}
    }
    public sealed class Catalog {
        public AdapterFamily adapter {get;set;}
        public string vendor {get;set;}
        public string drawing {get;set;}
        public string source {get;set;}
        public string source_type {get;set;}
        public string date {get;set;}
        public int page {get;set;}
        public int dp {get;set;}
        public double nominal_shaft_af_in {get;set;}
        public double body_in {get;set;}
        public double face_under_30_in {get;set;}
        public double face_30_plus_in {get;set;}
        public Gear[] items {get;set;}
        public double Face(Gear g){return 25.4*(g.teeth<30?face_under_30_in:face_30_plus_in);}
        public object Ref(){return new{vendor,drawing,date,page,source,source_type,dp,nominal_shaft_af_in,
            scope="Parallel 20 DP external spur geometry. Check angular indexing, bore fit, loads, hub spacing, availability and retention separately."};}
        public object Part(Gear g,int qty){
            return new{vendor,g.sku,g.teeth,g.material,quantity=qty,pitch_mm=25.4*g.pitch_in,od_mm=25.4*g.od_in,
                nominal_face_mm=Face(g),drawing_reference_width_mm=25.4*body_in,status="historical_candidate"};
        }
    }
    internal static Catalog Load(){
        using(var r=new StreamReader(typeof(Spur).Assembly.GetManifestResourceStream("spur20.json")))
            return new JavaScriptSerializer().Deserialize<Catalog>(r.ReadToEnd());
    }
    static double Dist(double a,double b){return Math.Sqrt(a*a+b*b);}
    static double Pitch(Gear a,Gear b){return 12.7*(a.pitch_in+b.pitch_in);}
    static double Tips(Gear a,Gear b){return 12.7*(a.od_in+b.od_in);}
    static double FaceOverlap(Catalog db,Gear a,Gear b,double offset){
        double x=db.Face(a),y=db.Face(b);
        return Math.Max(0,Math.Min(Math.Min(x,y),(x+y)/2-Math.Abs(offset)));
    }
    static object Adapters(J a,Catalog db){
        var family=db.adapter;
        double? space=a.ContainsKey("adapter_window_mm")?(double?)N(a,"adapter_window_mm",0,500):null;
        double? stack=a.ContainsKey("adapter_stack_mm")?(double?)N(a,"adapter_stack_mm",0,500):null;
        var options=family.variants.Select(p=>new{p.sku,p.length_mm,p.verified_step,
            status=space.HasValue&&space.Value<p.length_mm-1e-8?"too_long":
                stack.HasValue&&stack.Value>p.length_mm+1e-8?"too_short":
                !space.HasValue||!stack.HasValue?"missing_stack_dimensions":p.verified_step?"nominal_length_only":"verify_short_variant",
            spare_length_mm=p.length_mm-stack,window_left_mm=space-p.length_mm}).ToArray();
        return new{family.vendor,family.source,family.drawing,family.step,family.sha256,family.input,family.output_hex_mm,
            options,scope="First shaft only. Long variant STEP and drawing only. Check usable spline, shoulders, retention hardware and axial alignment before selection."};
    }
    static string Shaft(J a,Catalog db){
        string shape=(string)a["shaft_profile"];
        if(shape=="falcon_spline"){
            if(a.ContainsKey("shaft_nominal_mm"))throw new ArgumentException("Hex AF input does not describe a spline");
            return "adapter_required";
        }
        if(a.ContainsKey("adapter_window_mm")||a.ContainsKey("adapter_stack_mm"))throw new ArgumentException("Adapter inputs require falcon_spline");
        if(a.ContainsKey("shaft_nominal_mm"))N(a,"shaft_nominal_mm",.1,100);
        if(!new[]{"hex","rounded_hex","round","unknown"}.Contains(shape))throw new ArgumentException("shaft_profile");
        if(shape=="round")return "wrong_profile";
        if(!a.ContainsKey("shaft_nominal_mm"))return "missing_nominal";
        double w=BallPath.Number(a["shaft_nominal_mm"],.1,100);
        if(Math.Abs(w-25.4*db.nominal_shaft_af_in)>1e-6)return "wrong_size";
        if(shape!="hex")return "verify_profile";
        return "nominal_only";
    }
    static double N(J a,string k,double lo,double hi){return BallPath.Number(a[k],lo,hi);}
    internal static object Select(J a){
        var db=Load();
        int count=(int)N(a,"stage_count",1,5);
        if(count!=N(a,"stage_count",1,5))throw new ArgumentException("Whole stage count required");
        double target=N(a,"target_ratio",1,3000),pct=N(a,"ratio_error_pct",0,100);
        double center=N(a,"center_mm",1,2000),tol=N(a,"center_tolerance_mm",0,5);
        double limit=N(a,"max_od_mm",1,500),offset=N(a,"face_offset_mm",-500,500),min=N(a,"min_overlap_mm",.001,100);
        string profile=Shaft(a,db),material=(string)a["driver_material"];
        if(!new[]{"steel","aluminum","any"}.Contains(material))throw new ArgumentException("driver_material");
        var rejected=new Dictionary<string,int>();
        var rows=new List<Tuple<double,double,string,object>>();
        foreach(var pin in db.items)foreach(var wheel in db.items){
            if(pin.teeth>=wheel.teeth)continue;
            double ratio=Math.Pow((double)wheel.teeth/pin.teeth,count),err=Math.Abs(ratio/target-1)*100;
            double delta=center-Pitch(pin,wheel),overlap=FaceOverlap(db,pin,wheel,offset);
            string reason=(material!="any"&&pin.material!=material)?"driver_material":
                profile.StartsWith("wrong")?profile:err>pct+1e-9?"ratio":
                Math.Max(pin.od_in,wheel.od_in)*25.4>limit+1e-9?"outside_diameter":
                center>=Tips(pin,wheel)-1e-9?"no_radial_engagement":
                Math.Abs(delta)>tol+1e-9?"center_distance":overlap+1e-9<min?"face_overlap":null;
            if(reason!=null){
                if(!rejected.ContainsKey(reason))rejected[reason]=0;
                rejected[reason]++;continue;
            }
            object candidate=new{driver=db.Part(pin,count),driven=db.Part(wheel,count),overall_ratio=ratio,
                center_mm=Pitch(pin,wheel),center_error_mm=delta,face_overlap_mm=overlap,error_pct=err};
            rows.Add(Tuple.Create(err,Math.Abs(delta),pin.sku+wheel.sku,candidate));
        }
        return new{catalog=db.Ref(),adapter_review=profile=="adapter_required"?Adapters(a,db):null,stage_count=count,shaft_screen=profile,screen=rows.Count==0?"excluded":profile=="nominal_only"?"nominal_candidates":"missing_interface_evidence",
            model="Same reducing pair repeated at every stage. Face offsets are measured between tooth midplanes.",
            direction=count%2==0?"same":"opposite",passing=rows.Count,first_rejection_counts=rejected,
            top=rows.OrderBy(x=>x.Item1).ThenBy(x=>x.Item2).ThenBy(x=>x.Item3,StringComparer.Ordinal).Take(12).Select(x=>x.Item4).ToArray()};
    }
    sealed class Placement {
        public Gear gear;
        public double u,v,axial,width;
        public bool measured;
        public Placement(object o,Catalog db){
            var row=o as J;
            if(row==null||row.Count!=(row.ContainsKey("body_width_mm")?5:4)||!new[]{"sku","u_mm","v_mm","axial_mm"}.All(row.ContainsKey))throw new ArgumentException("Invalid gear placement");
            gear=db.items.SingleOrDefault(x=>x.sku==(row["sku"] as string));
            if(gear==null)throw new ArgumentException("Unknown gear SKU");
            measured=row.ContainsKey("body_width_mm");
            width=measured?N(row,"body_width_mm",.001,500):25.4*db.body_in;
            if(width+1e-8<db.Face(gear))throw new ArgumentException("Body narrower than the catalog tooth face");
            u=N(row,"u_mm",-100000,100000);v=N(row,"v_mm",-100000,100000);axial=N(row,"axial_mm",-100000,100000);
        }
        public double Distance(Placement p){return Dist(p.u-u,p.v-v);}
    }
    internal static object Audit(J a){
        var db=Load();
        var items=BallPath.List(a["placements"],2,10,"Gear placements");
        if(items.Count%2!=0)throw new ArgumentException("Provide one driver and one driven gear per stage");
        var gears=items.Cast<object>().Select(x=>new Placement(x,db)).ToArray();
        double tol=N(a,"center_tolerance_mm",0,5), coax=N(a,"coax_tolerance_mm",0,5),min=N(a,"min_overlap_mm",.001,100);
        double ratio=1;var checks=new List<object>();var failed=new List<int>();
        for(int i=0;i<gears.Length;i+=2){
            var x=gears[i];var y=gears[i+1];int stage=i/2+1;
            double d=x.Distance(y),nom=Pitch(x.gear,y.gear),space=d-Tips(x.gear,y.gear),overlap=FaceOverlap(db,x.gear,y.gear,x.axial-y.axial);
            double align=i==0?Dist(x.u-N(a,"input_u_mm",-100000,100000),x.v-N(a,"input_v_mm",-100000,100000)):x.Distance(gears[i-1]);
            bool measured=i!=0&&x.measured&&gears[i-1].measured;
            double? hubGap=i==0?(double?)null:Math.Abs(x.axial-gears[i-1].axial)-(x.width+gears[i-1].width)*.5;
            var problems=new List<string>();
            if(space>=-1e-9)problems.Add("no_radial_engagement");
            if(Math.Abs(d-nom)>tol+1e-9)problems.Add("center_distance");
            if(overlap+1e-9<min)problems.Add("face_overlap");
            if(align>coax+1e-9)problems.Add(i==0?"input_axis":"compound_axis");
            if(hubGap.HasValue&&hubGap.Value<-.000001)problems.Add(measured?"axial_body_overlap":"verify_actual_hub_width");
            if(problems.Count!=0)failed.Add(stage);
            ratio*=(double)y.gear.teeth/x.gear.teeth;
            checks.Add(new{stage,driver=x.gear.sku,driven=y.gear.sku,center_mm=d,nominal_center_mm=nom,tip_circle_gap_mm=space,
                face_overlap_mm=overlap,axis_offset_mm=align,compound_body_gap_mm=hubGap,compound_width_source=i==0?null:measured?"both_measured":"includes_drawing_reference",issues=problems});
        }
        return new{catalog=db.Ref(),pairs=checks,failed_stages=failed,nominal_ratio=ratio,nominal_direction=checks.Count%2==0?"same":"opposite",
            result=failed.Count==0?"nominal_geometry_only":"review_required",
            limitations="Inputs are measured parallel axes and tooth midplanes. Bodies assumed symmetric about tooth midplanes. Drawing width unless measured. No shaft coupling, phase, contact ratio or mesh continuity is proven.",
            inventory=gears.GroupBy(g=>g.gear.sku).Select(g=>db.Part(g.First().gear,g.Count())).ToArray()};
    }
}
