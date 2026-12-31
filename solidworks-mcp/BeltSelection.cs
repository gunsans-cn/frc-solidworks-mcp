using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using J=System.Collections.Generic.Dictionary<string,object>;

internal static class BeltSelection {
    public sealed class Item {
        public int teeth {get;set;}
        public int width_mm {get;set;}
        public string sku {get;set;}
        public string vendor {get;set;}
        public string source {get;set;}
        public string evidence {get;set;}
        public double shaft_af_mm {get;set;}
        public double? flange_od_mm {get;set;}
        public double? overall_mm {get;set;}
    }
    public sealed class Data {
        public string profile {get;set;}
        public int pitch_mm {get;set;}
        public string belt_vendor {get;set;}
        public string source {get;set;}
        public string drawing {get;set;}
        public string drawing_sha256 {get;set;}
        public Item[] pulleys {get;set;}
        public Item[] belts {get;set;}
    }
    static Data Read(){
        using(var input=typeof(BeltSelection).Assembly.GetManifestResourceStream("htd5.json"))
        using(var r=new StreamReader(input))
            return new JavaScriptSerializer().Deserialize<Data>(r.ReadToEnd());
    }
    // Open-belt external tangent solution in the pitch plane.
    static double Length(double c,double sum,double delta){
        return 2*Math.Sqrt((c-delta)*(c+delta))+Math.PI*sum+2*delta*Math.Asin(delta/c);
    }
    internal static object Select(J a,int drive,int driven){
        var db=Read();
        var prof=(string)a["shaft_profile"];
        if(!new[]{"hex","rounded_hex","round"}.Contains(prof))throw new ArgumentException("shaft_profile");
        double width=Precise.Read(a,"belt_width",0,1,100);
        double af=Precise.Read(a,"shaft_nominal",0,1,100);
        double center=Precise.Read(a,"center",0,.1,2000);
        double travel=Precise.Read(a,"center_travel",0,0,2000);
        if(travel>=center)throw new ArgumentException("center_travel must be smaller than center");
        double space=Precise.Read(a,"flange_space",0,1,1000);
        double spacer=Precise.Read(a,"spacer",0,0,500);
        double retainer=Precise.Read(a,"retainer",0,0,500);
        double? allowance=a.ContainsKey("spacer_mm")&&a.ContainsKey("retainer_mm")?(double?)(spacer+retainer):null;
        double sum=(drive+driven)*db.pitch_mm/(2*Math.PI),delta=Math.Abs(drive-driven)*db.pitch_mm/(2*Math.PI);
        var lengths=new List<object>();var rejected=new List<object>();
        var centers=new List<double>();
        foreach(var b in db.belts){
            if(b.width_mm!=width){rejected.Add(new{b.sku,reason="belt_width"});continue;}
            double goal=b.teeth*db.pitch_mm;
            if(goal<=Length(sum,sum,delta)){rejected.Add(new {b.sku,reason="pitch_overlap"});continue;}
            double l=sum,h=goal/2;
            for(int i=0;i<65;i++){
                double m=(l+h)/2;
                if(Length(m,sum,delta)<goal)l=m;else h=m;
            }
            double c=(l+h)/2;
            if(Math.Abs(c-center)>travel+1e-7){rejected.Add(new{b.sku,reason="center_travel",center_mm=c});continue;}
            double wrap=180-360*Math.Asin(delta/c)/Math.PI;
            centers.Add(c);
            lengths.Add(new{b.sku,b.teeth,b.width_mm,length_mm=goal,center_mm=c,shift_mm=c-center,
                small_wrap_deg=wrap,small_contact_teeth=Math.Min(drive,driven)*wrap/360});
        }
        Func<int,string,object> check=(teeth,key)=>{
            double end=Precise.Read(a,key,0,0,1000);
            var fits=new List<object>();var review=new List<object>();var fail=new List<object>();
            foreach(var p in db.pulleys){
                var reasons=new List<string>();var missing=new List<string>();
                if(teeth!=p.teeth)reasons.Add("teeth");
                if(p.width_mm!=width)reasons.Add("belt_width");
                if(prof=="round")reasons.Add("shaft_profile");
                if(prof=="rounded_hex")missing.Add("rounded_corner_fit");
                if(Math.Abs(af-p.shaft_af_mm)>1e-7)reasons.Add("shaft_nominal");
                if(!p.overall_mm.HasValue)missing.Add("supplier_overall_width");
                if(!p.flange_od_mm.HasValue)missing.Add("supplier_flange_od");
                if(space==0)missing.Add("flange_space");
                else if(p.flange_od_mm>space+1e-7)reasons.Add("flange_space");
                if(!a.ContainsKey(key+"_mm"))missing.Add(key);
                if(!allowance.HasValue)missing.Add("spacer_or_retainer");
                double? needed=p.overall_mm+allowance;
                double? margin=a.ContainsKey(key+"_mm")?end-needed:null;
                // A full-width seat needs at least belt width, even with no flange data.
                double min=(p.overall_mm??p.width_mm)+spacer+retainer;
                if(a.ContainsKey(key+"_mm")&&end+1e-7<min)reasons.Add("shaft_end");
                if(centers.Count==0)reasons.Add("no_belt_in_range");
                var row=new{part=p,reasons,missing,required_end_mm=needed,minimum_end_mm=min,axial_margin_mm=margin};
                if(reasons.Count>0)fail.Add(row);else if(missing.Count>0)review.Add(row);else fits.Add(row);
            }
            return new {matches=fits,review,rejected=fail};
        };
        return new {db.profile,db.pitch_mm,db.belt_vendor,db.source,db.drawing,db.drawing_sha256,
            belts=lengths,rejected_belts=rejected,driver=check(drive,"driver_end"),driven=check(driven,"driven_end"),
            ratio_output_per_input=(double)drive/driven,order_ready=false,
            scope="Individual shaft screens, same nominal belt width. Check flange-to-flange, groove alignment, preload, load, availability, fasteners and service path before release."};
    }
}
