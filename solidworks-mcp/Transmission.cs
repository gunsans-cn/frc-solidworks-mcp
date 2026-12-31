using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed class TransmissionSpec {
    internal readonly GuideSpec guard;
    internal readonly double extension;
    internal TransmissionSpec(J args){
        guard=new GuideSpec(args);
        extension=Precise.Read(args,"extension",10,10,20);
    }
    internal object Summary(){
        return new{profile="transmission",guard=guard.Summary(),shaft_length_mm=480+extension,extension_mm=extension,
            pulley_candidate="am-4625",belt_candidate="350-5M-9",ratio=1,center_mm=115,teeth=24,belt_teeth=70,
            pitch_mm=5,belt_width_mm=9,spacer_mm=.5,retainer_reserve_mm=3,margin_mm=extension-9.1375,
            scope="Smooth belt and flange envelopes only. 1:1 orientation mate. No teeth, preload, axial retainers, motor, torque, forming or event approval."};
    }
}
internal sealed partial class Builder{
    void TransmissionParts(){
        Round("Pulley",.037084,.0127);KeyHex(12.7);
        CheckVolume((VCircle(37.084)-Math.Sqrt(3)*.5*Sq(12.7))*12.7);
        Register("D_Pulley",.86,.54,.16);
        Round("Rim",.041402,.001,.037084);
        CheckVolume((VCircle(41.402)-VCircle(37.084)));
        Register("D_Flange",.65,.7,.76);
        Func<double,Envelope> path=r=>{
            Func<double,J> site=x=>new J{{"x_mm",x},{"y_mm",0},{"diameter_mm",10},{"rim_mm",r-5}};
            return new Envelope(new J{{"holes_mm",new object[]{site(0),site(115)}},{"thickness_mm",9},{"windows","none"}});
        };
        double rad=60/Math.PI;
        TangentOutline(path(rad+3));TangentOutline(path(rad),true);
        CheckVolume((350*3+9*Math.PI)*9);Register("D_Belt",.1,.14,.19);
    }
    void AttachPulley(IComponent2 shaft,double x,double start){
        double at=-14.7875;
        var pulley=Place("D_Pulley",x,0,at,false);
        RigidPair(shaft,pulley,13.7,at-start,37.084);
        foreach(double z in new[]{at,at+11.7}){
            var rim=Place("D_Flange",x,0,z,false);
            RigidPair(shaft,rim,13.7,z-start,41.402);
        }
    }
    void Couple(){
        var shafts=((object[])Assy.GetComponents(true)).Cast<IComponent2>().Where(k=>FuelKey(k)=="D_Shaft").ToArray();
        Require(shafts.Length==2,"Missing driver");
        Place("D_Belt",0,0,-12.9375,true);
        doc.ClearSelection2(true);
        Require(AngularPlane(shafts[0]).Select2(false,1)&&AngularPlane(shafts[1]).Select2(true,1),"Shaft datums");
        int err=0;
        var pair=Assy.AddMate5(3,0,false,0,0,0,1,1,0,0,0,false,false,0,out err);
        Require(pair!=null&&err==1,"Synchronization mate "+err);
        doc.ClearSelection2(true);
    }
    object VerifyDrive(TransmissionSpec spec,bool chassis=false){
        var list=((object[])Assy.GetComponents(true)).Cast<IComponent2>().ToArray();
        Require(list.Length==(chassis?37:20)&&JointCount()==(chassis?37:29)&&list.All(c=>c.GetModelDoc2()!=null&&c.GetSuppression2()==2&&
             Path.GetDirectoryName(c.GetPathName()).Equals(folder,StringComparison.OrdinalIgnoreCase)),"Transmission inventory");
        if(chassis)VerifyChassis(list,115,440);
        var motion=list.Where(c=>new[]{"D_Shaft","Roller","D_Pulley","D_Flange"}.Contains(FuelKey(c))).ToArray();
        Require(motion.Length==10&&motion.All(c=>!c.IsFixed()),"Driven members");
        var belt=list.Single(c=>FuelKey(c)=="D_Belt");
        Require(belt.IsFixed(),"Envelope moved");CheckPosition(belt,0,0,-12.9375);
        double start=-8.65-spec.extension;
        var driver=motion.Single(c=>FuelKey(c)=="D_Shaft"&&Math.Abs(Pose(c)[9])<1e-6);
        var samples=new List<object>();
        foreach(double angle in new[]{.35,1.1,.25,-.65,0}){
            Guard();
            Require(driver.SetTransformAndSolve2(Transform(0,0,start,angle))&&doc.EditRebuild3(),"Drive solve");
            var rows=new List<object>();
            foreach(double x in new[]{0.0,115}){
                var at=motion.Where(c=>Math.Abs(Pose(c)[9]*1000-x)<.001).ToArray();
                Require(at.Length==5&&at.Count(c=>FuelKey(c)=="D_Flange")==2,"Drive stack");
                foreach(var c in at){
                    string n=FuelKey(c);
                    var p=Pose(c);double z=n=="D_Shaft"?start:n=="Roller"?11.35:n=="D_Pulley"?-14.7875:p[11]<-.01?-14.7875:-3.0875;
                    CheckPosition(c,x,0,z);
                    Require(Math.Abs(p[0]-Math.Cos(angle))+Math.Abs(p[1]-Math.Sin(angle))<1e-5,"Phase "+c.Name2+" at "+angle);
                    rows.Add(new {name=c.Name2,angle_rad=Math.Atan2(p[1],p[0]),x_mm=x,z_mm=z});
                }
            }
            int hits=ClashCount();Require(hits==0,"Transmission interference "+hits);
            samples.Add(new {angle_rad=angle,members=rows,clashes=hits});
        }
        return samples;
    }
    internal static object TransmissionBuild(string dir,TransmissionSpec t){
        using(var b=new Builder(dir)){
            b.FuelLog("Start drive");b.GuideParts(t.guard);b.GuardDriveParts(t.extension);
            b.TransmissionParts();b.FuelLog("Transmission parts ready");
            b.GuardModule(false,t);
            b.RecordGroup("FRC_RollerDrive",20,29);
            var primary=Path.Combine(dir,"FRC_RollerDrive.SLDASM");
            b.Reopen(primary);var samples=b.VerifyDrive(t);
            var step=Path.Combine(dir,"FRC_RollerDrive.STEP");b.SaveStep(step);
            var report=new {model="transmission",parameters=t.Summary(),primary,parts=20,mates=29,samples,step_sha256=Fingerprint(step)};
            File.WriteAllText(Path.Combine(dir,"transmission.json"),DetailJson.Serialize(report));b.FuelLog("Verified");
            return report;
        }
    }
}
