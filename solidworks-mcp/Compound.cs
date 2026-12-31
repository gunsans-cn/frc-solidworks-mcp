using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed class CompoundSpec {
    internal readonly int pin,wheel;
    internal readonly double center,backlash;
    internal const double Module=1.27,Width=9.525;
    internal CompoundSpec(J a){
        pin=(int)BallPath.Number(a.ContainsKey("pinion_teeth")?a["pinion_teeth"]:24,20,26);
        if((pin!=20&&pin!=24&&pin!=26)||(a.ContainsKey("pinion_teeth")&&Convert.ToDouble(a["pinion_teeth"])!=pin))
            throw new ArgumentException("Pinion must have 20, 24 or 26 teeth");
        wheel=pin*2;center=(pin+wheel)*Module/2;
        backlash=Precise.Read(a,"backlash",.12,.08,.2);
    }
    internal object Summary(){
        var db=Spur.Load();
        var driver=db.items.Single(i=>i.teeth==pin&&i.material=="steel");
        var driven=db.items.Single(i=>i.teeth==wheel&&i.material=="aluminum");
        return new {catalog=db.Ref(),reference_only=new[]{db.Part(driver,2),db.Part(driven,2)},
            match="Tooth count and nominal pitch only. Model does not reproduce vendor faces, hubs or bores. No purchase approval.",
            profile="compound_drive",pinion_teeth=pin,gear_teeth=wheel,stage_center_mm=center,
            pitch_diameters_mm=new[]{pin*Module,wheel*Module},dp=20,pressure_angle_deg=20,face_mm=Width,
            pitch_backlash_target_mm=backlash,stages=2,total_reduction=4,nominal_shaft_af_mm=12.7,
            scope="Independent involute approximation for FRC layout. Straight root relief, no cutter fillet, load, tolerance or tooth contact certification."};
    }
    internal double[][] Space(int teeth){
        double pitch=teeth*Module/2,root=pitch-1.25*Module,tip=pitch+Module;
        double alpha=Math.PI/9,rb=pitch*Math.Cos(alpha);
        double minAngle=Math.Sqrt(Math.Max(0,root*root/(rb*rb)-1));
        double maxAngle=Math.Sqrt(tip*tip/(rb*rb)-1);
        // At home the small gear has a tooth on +X, the large has a gap on -X.
        double phase=teeth==pin?Math.PI/teeth:0;
        double baseHalf=Math.PI/(2*teeth)-(Math.Tan(alpha)-alpha)+backlash/(4*pitch);
        var points=new List<double[]>();
        foreach(int side in new[]{1,-1}){
            var flank=new List<double[]>();
            Action<double,double> add=(r,ang)=>flank.Add(new[]{r*Math.Cos(phase+side*ang),r*Math.Sin(phase+side*ang)});
            if(root<rb)add(root,baseHalf);
            for(int i=0;i<=12;i++){
                double t=minAngle+(maxAngle-minAngle)*i/12;
                add(rb*Math.Sqrt(1+t*t),baseHalf+t-Math.Atan(t));
            }
            add(tip+.6,baseHalf+maxAngle-Math.Atan(maxAngle));
            if(side<0)flank.Reverse();
            points.AddRange(flank);
        }
        return points.ToArray();
    }
}
internal sealed partial class Builder{
    void ToothGear(CompoundSpec p,int teeth,string id){
        FuelLog("Generating "+id);
        double od=(teeth+2)*CompoundSpec.Module;
        Round("Blank",od/1000,CompoundSpec.Width/1000,.008);
        BeginCut();var zero=Datum();sk.AddToDB=false;Relation("sgFIXED",zero);
        Polygon(p.Space(teeth),zero,"T");
        Cut("ToothSpace",0);
        var seed=((IPartDoc)doc).FeatureByName("ToothSpace") as IFeature;
        var axis=((object[])Solid().GetFaces()).Cast<IFace2>().First(f=>{
            var s=(ISurface)f.GetSurface();
            return s.IsCylinder()&&Math.Abs(((double[])s.CylinderParams)[6]-.004)<1e-7;
        });
        doc.ClearSelection2(true);
        var sel=((ISelectionMgr)doc.SelectionManager).CreateSelectData();sel.Mark=1;
        Require(((IEntity)axis).Select4(false,sel)&&seed.Select2(true,4),"Pattern references");
        Tag(doc.FeatureManager.FeatureCircularPattern4(teeth,Math.PI*2,false,"",true,true,false),"Teeth");
        KeyHex(12.78);
        int tips=((object[])Solid().GetFaces()).Cast<IFace2>().Count(f=>{
            var s=(ISurface)f.GetSurface();
            return s.IsCylinder()&&Math.Abs(((double[])s.CylinderParams)[6]*2000-od)<.0001;
        });
        FuelLog(id+" outer arcs "+tips);
        Require(tips==teeth||tips==teeth+1,"Missing gear tips");
        if(teeth==p.pin)Register(id,.92,.49,.08);else Register(id,.09,.48,.68);
    }
}

internal sealed partial class Builder{
    void GearFrame(CompoundSpec p){
        Stock("Plate",2*p.center+56,92,6.35,0);
        Rounds("OuterCorners",8,4,(x,y)=>true);
        GroupDrill("BearingSeats",28.575,new List<double[]>{XY(28,46),XY(28+p.center,46),XY(28+2*p.center,46)});
        GroupDrill("TieHoles",5.5,(from x in new[]{10.0,2*p.center+46} from y in new[]{10.0,82.0} select XY(x,y)).ToList());
        Register("G_Plate",.16,.26,.38);
        Round("Support",.028575,.00635,.0137);Register("G_Support",.52,.61,.68);
        Round("Tie",.010,.0353,.0055);Register("G_Tie",.62,.7,.74);
        Round("Shaft",.0137,.068);
        BeginCut();var o=Datum();sk.AddToDB=false;Relation("sgFIXED",o);
        for(int j=0;j<6;j++){
            double a=(30+60*j)*Rad,c=Math.Cos(a),s=Math.Sin(a);
            Func<double,double,double[]> pt=(x,y)=>XY(x*c-y*s,x*s+y*c);
            Polygon(new[]{pt(6.35,-3),pt(8,-3),pt(8,3),pt(6.35,3)},o,"G"+j+"_");
        }
        Cut("Flats",0);Register("G_Shaft",.32,.45,.58);
    }
    void DriveAngles(IComponent2 frame,IComponent2[] shafts){
        int n=0;
        IFeature fixedPlane=null;
        for(IFeature f=frame.FirstFeature();f!=null;f=f.GetNextFeature() as IFeature)
            if(f.GetTypeName2()=="RefPlane"&&++n==3){fixedPlane=f;break;}
        foreach(var ax in shafts){
            doc.ClearSelection2(true);
            Require(fixedPlane.Select2(false,1)&&AngularPlane(ax).Select2(true,1),"Angle planes");
            int err;
            var m=Assy.AddMate5(6,0,false,0,0,0,1,1,Math.PI/2,0,0,false,false,0,out err);
            Require(m!=null&&err==1,"Angle mate "+err);
        }
        doc.ClearSelection2(true);
        Require(doc.EditRebuild3(),"Angle solve");
        n=0;
        for(IFeature f=doc.FirstFeature() as IFeature;f!=null;f=f.GetNextFeature() as IFeature){
            if(f.GetTypeName2()!="MateGroup")continue;
            for(IFeature m=f.GetFirstSubFeature() as IFeature;m!=null;m=m.GetNextSubFeature() as IFeature){
                if(!(m.GetSpecificFeature2() is IMate2))continue;
                if(n>=18)m.Name=new[]{"InputPhase","MiddlePhase","OutputPhase"}[n-18];
                n++;
            }
        }
        IEquationMgr eq=doc.GetEquationMgr();
        Require(eq.Add2(-1,"\"D1@MiddlePhase\" = 135 - \"D1@InputPhase\" / 2",true)>=0,"Middle equation");
        Require(eq.Add2(-1,"\"D1@OutputPhase\" = 135 - \"D1@MiddlePhase\" / 2",true)>=0,"Output equation");
        Require(doc.EditRebuild3(),"Equation solve");
    }
    void GearAssemble(CompoundSpec p){
        New(true);
        var frame=Place("G_Plate",-28,-46,0,true);Place("G_Plate",-28,-46,41.65,true);
        foreach(double x in new[]{-18.0,p.center*2+18})foreach(double y in new[]{-36.0,36})Place("G_Tie",x,y,6.35,true);
        var shaft=new IComponent2[3];
        for(int i=0;i<3;i++){
            double x=i*p.center;
            var support=Place("G_Support",x,0,0,true);
            Place("G_Support",x,0,41.65,true);
            var ax=shaft[i]=Place("G_Shaft",x,0,-10,false);
            Mate(Face(support,true,13.7),Face(ax,true,13.7),true,0,false);
            Mate(Face(ax,false,0),Face(support,false,0),false,10,false);
            Require(doc.EditRebuild3(),"Support solve");CheckPosition(ax,x,0,-10);
            for(int stage=0;stage<2;stage++){
                if(i<stage||i>stage+1)continue;
                double z=stage==0?11:37-CompoundSpec.Width;
                var gear=Place(i==stage?"G_Pin":"G_Wheel",x,0,z,false);
                RigidPair(ax,gear,13.7,z+10,((i==stage?p.pin:p.wheel)+2)*CompoundSpec.Module);
                Require(doc.EditRebuild3(),"Gear stack");CheckPosition(gear,x,0,z);
            }
        }
        FuelLog("Before coupling "+JointCount()+" mates, clashes "+ClashCount());
        DriveAngles(frame,shaft);
        doc.ShowNamedView2("",7);doc.ViewZoomtofit2();
        Reopen(Save("FRC_CompoundDrive"));
        FuelLog("Reopened "+JointCount()+" mates");
    }
    internal static object BuildCompound(string folder,CompoundSpec p){
        Action records;
        using(var b=new Builder(folder)){
            b.ToothGear(p,p.pin,"G_Pin");b.ToothGear(p,p.wheel,"G_Wheel");
            b.GearFrame(p);b.GearAssemble(p);records=b.GearTest(p);
        }
        records();
        return new {model="compound_drive",primary=Path.Combine(folder,"FRC_CompoundDrive.SLDASM"),parameters=p.Summary()};
    }
    Action GearTest(CompoundSpec p){
        var bodies=FuelComponents(true);
        Require(bodies.Length==19&&JointCount()==21,"Reopened assembly count");
        foreach(var b in bodies)Require(b.GetSuppression2()==2&&b.GetModelDoc2() is IPartDoc&&
            String.Equals(Path.GetDirectoryName(b.GetPathName()),folder,StringComparison.OrdinalIgnoreCase),"Unexpected reference "+b.Name2);
        var axes=bodies.Where(b=>FuelKey(b)=="G_Shaft").OrderBy(b=>Pose(b)[9]).ToArray();
        var gears=bodies.Where(b=>FuelKey(b)=="G_Pin"||FuelKey(b)=="G_Wheel").OrderBy(b=>Math.Round(Pose(b)[11],6)).ThenBy(b=>Pose(b)[9]).ToArray();
        var moving=axes.Concat(gears).ToArray();
        Require(axes.Length==3&&gears.Length==4,"Rotating parts");
        var names=moving.Select(c=>c.Name2).ToArray();
        int[] stations={0,1,2,0,1,1,2};
        double[] heights={-10,-10,-10,11,11,27.475,27.475};
        IEquationMgr eq=doc.GetEquationMgr();
        var input=doc.Parameter("D1@InputPhase") as IDimension;
        Require(input!=null&&eq.GetCount()==2,"Driver");
        var samples=new List<object>();
        foreach(int i in Enumerable.Range(0,13).Concat(new[]{6,0,-3,0})){
            Guard();double a=Math.PI*i/(3*p.pin);
            Require(input.SetSystemValue3(Math.PI/2+a,1,null)==0,"Drive");
            eq.EvaluateAll();
            Require(doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0&&JointCount()==21,"Rebuild");
            var angles=moving.Select(k=>{var t=Pose(k);return Math.Atan2(t[1],t[0]);}).ToArray();
            for(int j=0;j<moving.Length;j++){
                CheckPosition(moving[j],stations[j]*p.center,0,heights[j]);
                Require(Math.Abs(angles[j]-a*Math.Pow(-.5,stations[j]))<1e-5,"Phase error "+names[j]);
            }
            int hits=ClashCount();
            FuelLog("Input "+a+" radians, measured "+String.Join(",",angles)+" hits "+hits);
            Require(hits==0,"Interference at "+a);
            samples.Add(new{input_rad=a,measured_rad=angles,names,clashes=hits});
        }
        Guard();int err=0,warn=0;
        Require(doc.Save3(1,ref err,ref warn)&&err==0,"Home save");
        string step=Path.Combine(folder,"FRC_CompoundDrive.STEP");
        SaveStep(step);
        string version=app.RevisionNumber();
        var equations=new[]{eq.get_Equation(0),eq.get_Equation(1)};
        var entries=bodies.GroupBy(FuelKey).OrderBy(g=>g.Key).Select(g=>{
            var first=g.First();
            var raw=(object[])((IPartDoc)first.GetModelDoc2()).GetBodies2(0,false);
            Require(raw.Length==1,"Single solid "+g.Key);
            double volume=((double[])((IBody2)raw[0]).GetMassProperties(1))[3]*1e9;
            Require(Math.Abs(volume-fuelParts[g.Key])<.001,"Volume "+g.Key);
            return new{key=g.Key,count=g.Count(),path=first.GetPathName(),volume};
        }).ToArray();
        return ()=>{
            var stamp=LiftHash(Path.Combine(folder,"FRC_CompoundDrive.SLDASM"));
            var bom=new List<string>{"assembly_sha256,part,quantity,kind,unit_volume_mm3,part_sha256"};
            foreach(var g in entries){
                string kind=g.key=="G_Plate"?"fabrication_candidate":g.key=="G_Shaft"?"custom_unverified":"simplified_unverified";
                bom.Add(String.Join(",",stamp,g.key,g.count.ToString(),kind,
                    g.volume.ToString("F5",System.Globalization.CultureInfo.InvariantCulture),LiftHash(g.path)));
            }
            Require(bom.Count==7,"Compound BOM");
            File.WriteAllLines(Path.Combine(folder,"compound-bom.csv"),bom);
            File.WriteAllText(Path.Combine(folder,"compound.json"),DetailJson.Serialize(new {spec=p.Summary(),assembly_sha256=stamp,
                step_sha256=LiftHash(step),home_warnings=warn,solidworks=version,samples,part_instances=19,mates=21,equations}));
            FuelLog("Verified");
        };
    }
}
