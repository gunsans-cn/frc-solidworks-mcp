using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;

internal sealed partial class Builder {
    IAssemblyDoc Assy {get{return (IAssemblyDoc)doc;}}
    MathTransform Transform(double x,double y,double z,double angle){
        double c=Math.Cos(angle),s=Math.Sin(angle);
        return (MathTransform)((IMathUtility)app.GetMathUtility()).CreateTransform(
            new double[]{c,s,0,-s,c,0,0,0,1,x/1000,y/1000,z/1000,1,0,0,0});
    }
    IComponent2 Place(string file,double x,double y,double z,bool locked,bool longitudinal=false,bool sub=false){
        Guard();
        var comp=Assy.AddComponent5(Path.Combine(folder,file+(sub?".SLDASM":".SLDPRT")),0,"",false,"",0,0,0) as IComponent2;
        Require(comp!=null,"Cannot insert "+file);
        if(comp.IsFixed()){
            Require(comp.Select4(false,null,false),"Select anchor");Assy.UnfixComponent();
        }
        comp.Transform2=longitudinal?(MathTransform)((IMathUtility)app.GetMathUtility()).CreateTransform(
            new double[]{0,0,-1,0,1,0,1,0,0,x/1000,y/1000,z/1000,1,0,0,0}):Transform(x,y,z,0);
        if(locked){
            Require(comp.Select4(false,null,false),"Select "+file);Assy.FixComponent();
        }
        doc.ClearSelection2(true);
        Require(comp.IsFixed()==locked,"Fix state "+file);
        return comp;
    }
    // Locate analytic faces in part coordinates and select in assembly context.
    IEntity Face(IComponent2 comp,bool cylindrical,double size){
        var body=(IBody2)((object[])((IPartDoc)comp.GetModelDoc2()).GetBodies2(0,false))[0];
        foreach(IFace2 face in (object[])body.GetFaces()){
            var s=(ISurface)face.GetSurface();
            if(cylindrical){
                if(!s.IsCylinder()||Math.Abs(((double[])s.CylinderParams)[6]*2000-size)>.0001)continue;
            }else{
                if(!s.IsPlane())continue;
                var box=(double[])face.GetBox();
                if(Math.Abs(box[2]*1000-size)>.001||Math.Abs(box[5]*1000-size)>.001)continue;
            }
            var e=comp.GetCorresponding(face) as IEntity;
            if(e!=null)return e;
        }
        throw new Exception("Missing face "+comp.Name2+" "+size+" cylinder="+cylindrical);
    }
    void Mate(IEntity a,IEntity b,bool concentric,double distance,bool lockSpin){
        Guard();doc.ClearSelection2(true);
        var sel=((ISelectionMgr)doc.SelectionManager).CreateSelectData();
        sel.Mark=1;
        Require(a.Select4(false,sel)&&b.Select4(true,sel),"Select mate faces");
        int err=0;
        double d=distance/1000;
        var mate=Assy.AddMate5(concentric?1:5,2,!concentric,d,d,d,1,1,0,0,0,false,lockSpin,0,out err);
        Require(mate!=null&&err==1,"Mate "+(concentric?"concentric":"distance")+" failed "+err);
        doc.ClearSelection2(true);
    }
    static double[] Pose(IComponent2 c){return (double[])c.Transform2.ArrayData;}
    static IFeature AngularPlane(IComponent2 c){
        int n=0;
        for(IFeature f=c.FirstFeature();f!=null;f=f.GetNextFeature() as IFeature)
            if(f.GetTypeName2()=="RefPlane"&&++n==2)return f;
        throw new Exception("No radial reference plane");
    }
    void RigidPair(IComponent2 shaft,IComponent2 roller,double shaftD,double offset=20,double rollerD=0){
        Mate(Face(shaft,true,shaftD),Face(roller,true,rollerD>0?rollerD:shaftD),true,0,false);
        Mate(Face(shaft,false,0),Face(roller,false,0),false,offset,false);
        Guard();doc.ClearSelection2(true);
        Require(AngularPlane(shaft).Select2(false,1)&&AngularPlane(roller).Select2(true,1),"Select radial planes");
        int err=0;
        var mate=Assy.AddMate5(3,0,false,0,0,0,1,1,0,0,0,false,false,0,out err);
        Require(mate!=null&&err==1,"Angular mate failed "+err);
        doc.ClearSelection2(true);
    }
    static void CheckPosition(IComponent2 c,double x,double y,double z){
        var t=Pose(c);
        Require(Math.Abs(t[9]*1000-x)+Math.Abs(t[10]*1000-y)+Math.Abs(t[11]*1000-z)<.001&&Math.Abs(t[8]-1)<1e-6,
            c.Name2+" misplaced "+t[9]*1000+","+t[10]*1000+","+t[11]*1000);
    }
    internal int ClashCount(){
        var manager=Assy.InterferenceDetectionManager;
        try{
            manager.TreatCoincidenceAsInterference=false;
            manager.TreatSubAssembliesAsComponents=false;
            var hits=manager.GetInterferences() as object[];
            int count=manager.GetInterferenceCount();
            Require(count>=0&&count==(hits==null?0:hits.Length),"Interference result unavailable");
            return count;
        }finally{manager.Done();}
    }
    internal void Assemble(double pitch,double length,double shaftD,double plateT,bool robot){
        New(true);
        double z2=length+10+plateT,start=plateT+5;
        Place("Sideplate",0,0,0,true);
        Place("Sideplate",0,0,z2,true);
        foreach(double x in new[]{0.0,pitch}){
            var bearing=Place("Support",x,0,0,true);
            Place("Support",x,0,z2,true);
            var shaft=Place("Shaft",x,0,start-20,false);
            var roll=Place("Roller",x,0,start,false);
            Mate(Face(bearing,true,shaftD),Face(shaft,true,shaftD),true,0,false);
            Mate(Face(bearing,false,plateT),Face(shaft,false,0),false,15,false);
            RigidPair(shaft,roll,shaftD);
            Require(doc.EditRebuild3(),"Assembly rebuild");
            CheckPosition(shaft,x,0,start-20);CheckPosition(roll,x,0,start);
        }
        if(robot)Chassis(pitch,length);
        Require(doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0,"Assembly needs rebuild");
        doc.ShowNamedView2("",7);doc.ViewZoomtofit2();
    }
    internal void VerifyModule(double pitch,double length,double plateT,bool robot=false,string sourceFolder=null,bool guard=false){
        Guard();
        var list=((object[])Assy.GetComponents(false)).Cast<IComponent2>().ToArray();
        Require(list.Length==(robot?27:10)+(guard?3:0)&&list.All(c=>c.GetModelDoc2()!=null&&c.GetSuppression2()==2),"Unresolved assembly");
        Require(list.All(c=>Path.GetDirectoryName(c.GetPathName()).Equals(sourceFolder??folder,StringComparison.OrdinalIgnoreCase)),"External component path");
        if(robot)VerifyChassis(list,pitch,length);
        double start=plateT+5;
        foreach(double x in new[]{0.0,pitch}){
            Func<string,IComponent2> get=name=>list.Single(c=>Path.GetFileNameWithoutExtension(c.GetPathName())==name&&Math.Abs(Pose(c)[9]*1000-x)<.001);
            var shaft=get("Shaft");var roll=get("Roller");
            CheckPosition(shaft,x,0,start-20);CheckPosition(roll,x,0,start);
            Require(!shaft.IsFixed()&&!roll.IsFixed(),"Moving elements fixed");
            foreach(double angle in new[]{.35,-.65,0}){
                Require(shaft.SetTransformAndSolve2(Transform(x,0,start-20,angle)),"Rotation solve");
                Require(doc.EditRebuild3(),"Motion rebuild");
                if(guard)Require(ClashCount()==0,"Drive interference at "+angle);
                CheckPosition(shaft,x,0,start-20);CheckPosition(roll,x,0,start);
                foreach(var c in new[]{shaft,roll}){
                    var t=Pose(c);
                    Require(Math.Abs(t[1]-Math.Sin(angle))+Math.Abs(t[0]-Math.Cos(angle))<1e-5,
                            c.Name2+" rotation failed, expected "+angle+" actual "+Math.Atan2(t[1],t[0]));
                }
            }
        }
        int count=ClashCount();
        Require(count==0,"Interferences "+count);
    }
}

