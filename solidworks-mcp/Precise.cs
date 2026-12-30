using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed class Precise {
    internal bool plate;
    internal double pitch,t,bore,sink,outer,web,depth,radius,flat,pcd,boss,rise,od;
    internal static double Read(J a,string k,double fallback,double low,double high){
        object raw;
        if(!a.TryGetValue(k+"_mm",out raw))return fallback;
        if(!(raw is double||raw is decimal||raw is int||raw is long))throw new Exception("Number required "+k);
        double value=Convert.ToDouble(raw);
        if(!(value>=low&&value<=high))throw new Exception(k+" out of range "+low+".."+high);
        return value;
    }
    internal Precise(J a){
        string profile=(string)a["profile"];
        plate=profile=="rib_plate";
        if(!plate&&profile!="hex_hub")throw new Exception("Unknown detail profile");
        string[] allowed=plate?new[]{"pitch_mm","bore_mm","outer_radius_mm","web_mm","pocket_depth_mm","window_radius_mm"}:
                               new[]{"hex_af_mm","bolt_circle_mm","pilot_mm","rise_mm","flange_od_mm"};
        foreach(string key in a.Keys)if(key!="profile"&&key!="thickness_mm"&&key!="seat_depth_mm"&&!allowed.Contains(key))
            throw new Exception("Not applicable to "+profile+": "+key);
        t=Read(a,"thickness",plate?6.35:7,5,12);
        sink=Read(a,"seat_depth",plate?3:2.5,1,t-2);
        if(plate){
            pitch=Read(a,"pitch",115,100,240);
            bore=Read(a,"bore",28.575,20,30);
            outer=Read(a,"outer_radius",8,3,10);
            web=Read(a,"web",10,7,14);
            depth=Read(a,"pocket_depth",0,0,t-1.5);
            radius=Read(a,"window_radius",5,3,6);
            if(depth>0&&depth<1)throw new Exception("Use 0 for through or a pocket depth of at least 1 mm");
            if((pitch-42-web)/2-8<radius*2.5+.2)throw new Exception("Window too narrow for cutter radius");
        }else{
            flat=Read(a,"hex_af",12.7762,9.5,16);
            pcd=Read(a,"bolt_circle",47.625,44,49);
            od=Read(a,"flange_od",64,62,68);
            if((od-pcd-9.5)/2-.5<2)throw new Exception("Chamfer to seat edge below 2 mm template minimum");
            boss=Read(a,"pilot",25.4,23,29);
            rise=Read(a,"rise",11,4,22);
            if((pcd-boss-9.5)/2<2)throw new Exception("Pilot to seat ligament below template minimum");
        }
    }
    internal string Kind{get{return plate?"rib_plate":"hex_hub";}}
    internal object Summary(){
        if(plate)return new {profile=Kind,pitch_mm=pitch,width_mm=pitch+50,height_mm=60,thickness_mm=t,
           bore_mm=bore,lead_chamfer_mm=.35,outer_radius_mm=outer,through_mm=5.5,seat_diameter_mm=10,
           seat_depth_mm=sink,retainers_mm=4.2,web_mm=web,normal_web_mm=web/Math.Sqrt(1+16.0*16/44/44),
           pocket_depth_mm=depth,floor_mm=depth==0?0:t-depth,window_radius_mm=radius};
        return new {profile=Kind,flange_od_mm=od,thickness_mm=t,hex_af_mm=flat,pilot_mm=boss,rise_mm=rise,
            bolt_circle_mm=pcd,count=6,through_mm=5.2,seat_diameter_mm=9.5,seat_depth_mm=sink,
            minimum_outer_ligament_mm=(od-pcd-9.5)/2-.5,pilot_ligament_mm=(pcd-boss-9.5)/2};
    }
    internal object Generate(string target){
        string name=plate?(depth>0?"FRC_PocketPlate":"FRC_RibPlate"):"FRC_HexHub";
        string primary,step=Path.Combine(target,name+".STEP"),mesh=Path.Combine(target,"mesh-mm.json");
        string report=Path.Combine(target,"inspection.json");
        var checks=new List<object>();
        using(var b=new Builder(target)){
            if(plate)b.FinePlate(pitch,t,bore,sink,outer,web,depth,radius);
            else b.FineHub(flat,pcd,boss,rise,t,sink,od);
            b.doc.SetTessellationQuality(85);
            b.doc.ShowNamedView2("",7);b.doc.ViewZoomtofit2();
            primary=b.Save(name);b.Reopen(primary);
            double position=plate?pitch:pcd;
            checks.Add(b.InspectFine(this,position));
            b.SaveStep(step);
            b.SaveMesh(mesh);
            double next=plate?(pitch<=235?pitch+5:pitch-5):
                (pcd<=48&&od-pcd>=15.5?pcd+1:pcd-1);
            b.MoveFine(this,next);checks.Add(b.InspectFine(this,next));
            b.MoveFine(this,position);checks.Add(b.InspectFine(this,position));
        }
        File.WriteAllText(report,Builder.DetailJson.Serialize(new {spec=Summary(),tests=checks,units="mm",states=new[]{"reopened","modified","restored"}}));
        return new {model=Kind,primary,files=new[]{primary,step,mesh,report},parameters=Summary(),tested="Reopen, edit, restore, solid volume and geometry; nominal CAD only"};
    }
}
