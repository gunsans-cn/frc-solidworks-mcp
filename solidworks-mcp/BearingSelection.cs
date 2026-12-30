using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using J=System.Collections.Generic.Dictionary<string,object>;

internal static class BearingSelection {
    internal static readonly string[] Profiles={"round","hex","rounded_hex","dead_axle_needle","number10_clearance"};
    public sealed class Item {
        public string vendor {get;set;}
        public string sku {get;set;}
        public string source {get;set;}
        public string bore {get;set;}
        public string step {get;set;}
        public string sha256 {get;set;}
        public string[] shaft_profiles {get;set;}
        public double shaft_nominal_mm {get;set;}
        public double seat_od_mm {get;set;}
        public double width_mm {get;set;}
        public double? outer_envelope_mm {get;set;}
        public int? pack {get;set;}
        public int? solids {get;set;}
    }
    static Item[] Read(){
        using(var input=typeof(BearingSelection).Assembly.GetManifestResourceStream("bearings.json"))
        using(var r=new StreamReader(input))
            return new JavaScriptSerializer().Deserialize<Item[]>(r.ReadToEnd());
    }
    internal static object Select(J a,int quantity){
        string profile=(string)a["shaft_profile"];
        if(!Profiles.Contains(profile))throw new ArgumentException("Unsupported shaft_profile");
        double shaft=Precise.Read(a,"shaft_nominal",0,.01,500);
        double seat=Precise.Read(a,"seat_od",0,.01,500);
        double width=Precise.Read(a,"axial_space",0,.01,500);
        double outer=Precise.Read(a,"outer_space",0,.01,500);
        var matches=new List<object>();var review=new List<object>();var rejected=new List<object>();
        foreach(var p in Read()){
            var fail=new List<string>();var missing=new List<string>();
            if(!p.shaft_profiles.Contains(profile))fail.Add("shaft_profile");
            if(Math.Abs(shaft-p.shaft_nominal_mm)>1e-7)fail.Add("shaft_nominal");
            if(Math.Abs(seat-p.seat_od_mm)>1e-7)fail.Add("seat_od");
            if(width==0)missing.Add("axial_space");
            else if(p.width_mm-width>1e-7)fail.Add("axial_space");
            if(!p.outer_envelope_mm.HasValue)missing.Add("supplier_flange_od");
            if(outer==0)missing.Add("outer_space");
            else if((p.outer_envelope_mm??p.seat_od_mm)-outer>1e-7)fail.Add("outer_space");
            if(fail.Count!=0){rejected.Add(new {p.sku,reasons=fail,p.width_mm,p.seat_od_mm,p.outer_envelope_mm,p.source});continue;}
            int? packs=p.pack.HasValue?(quantity+p.pack.Value-1)/p.pack.Value:(int?)null;
            var row=new {part=p,missing,axial_margin_mm=width==0?(double?)null:Math.Round(width-p.width_mm,6),
                radial_margin_mm=outer==0||!p.outer_envelope_mm.HasValue?(double?)null:Math.Round((outer-p.outer_envelope_mm.Value)/2,6),
                required_units=quantity,packs,surplus=packs*p.pack-quantity};
            if(missing.Count==0)matches.Add(row);else review.Add(row);
        }
        return new {matches,review,rejected,order_ready=false,scope="Nominal geometry only. Check tolerances, retention, loads, speed, installation, stock and packaging before use."};
    }
}
