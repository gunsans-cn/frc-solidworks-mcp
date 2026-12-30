using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;

internal sealed partial class Builder : IDisposable {
    internal readonly ISldWorks app;
    internal readonly string folder;
    internal IModelDoc2 doc;
    ISketchManager sk;
    readonly int pid;
    readonly HashSet<IModelDoc2> owned=new HashSet<IModelDoc2>();
    const string templates=@"C:\ProgramData\SOLIDWORKS\SOLIDWORKS 2026\templates\gb_";
    internal static void Require(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
    internal Builder(string output){
        Require(File.Exists(templates+"part.prtdot"),"Missing SOLIDWORKS 2026 GB part template");
        Require(!Directory.Exists(output),"A new output folder is required");
        folder=Directory.CreateDirectory(output).FullName;
        var prior=Process.GetProcessesByName("SLDWORKS").Select(x=>x.Id).ToArray();
        app=(ISldWorks)Activator.CreateInstance(Type.GetTypeFromProgID("SldWorks.Application.34",true));
        pid=app.GetProcessID();
        Require(!prior.Contains(pid)&&!app.Visible&&app.GetDocumentCount()==0,"Could not isolate a new CAD session");
    }
    internal void Guard(){
        Require(app.GetProcessID()==pid&&!app.Visible&&owned.Contains(doc)&&Object.ReferenceEquals(app.ActiveDoc,doc),"CAD session changed");
    }
    public void Dispose(){
        if(app.GetProcessID()!=pid||app.Visible)return;
        var list=app.GetDocuments() as object[];
        if((list==null?0:list.Length)!=app.GetDocumentCount())throw new Exception("Document inventory changed, leaving instance open");
        if(list!=null&&list.Any(x=>!owned.Contains((IModelDoc2)x)&&
            !String.Equals(Path.GetDirectoryName(((IModelDoc2)x).GetPathName()),folder,StringComparison.OrdinalIgnoreCase)))
            throw new Exception("Unexpected document, leaving instance open");
        if(app.GetDocumentCount()>0)app.CloseAllDocuments(true);
        for(int i=0;i<30&&app.GetDocumentCount()!=0;i++)System.Threading.Thread.Sleep(100);
        if(app.Visible||app.GetDocumentCount()!=0)throw new Exception("Private CAD session still has open documents");
        doc=null;sk=null;list=null;owned.Clear();
        GC.Collect();GC.WaitForPendingFinalizers();
        if(!app.Visible&&app.GetProcessID()==pid&&app.GetDocumentCount()==0){
            if(app.UserControlBackground)app.UserControlBackground=false;
            if(!app.Visible&&app.GetDocumentCount()==0)app.ExitApp();
            System.Runtime.InteropServices.Marshal.ReleaseComObject(app);
        }
    }
    internal void New(bool assembly){
        doc=app.NewDocument(templates+(assembly?"assembly.asmdot":"part.prtdot"),0,0,0) as IModelDoc2;
        Require(doc!=null,"NewDocument failed");
        owned.Add(doc);Guard();
        if(assembly)return;
        var plane=doc.FirstFeature() as IFeature;
        while(plane!=null&&plane.GetTypeName2()!="RefPlane")plane=plane.GetNextFeature() as IFeature;
        Require(plane!=null&&plane.Select2(false,0),"Front plane unavailable");
        sk=doc.SketchManager;
        sk.InsertSketch(true);
        Require(sk.ActiveSketch!=null,"Failed to enter sketch");
        sk.AddToDB=true;
    }
    void Pick(params object[] entities){
        doc.ClearSelection2(true);
        bool append=false;
        foreach(var x in entities){
            bool ok=x is ISketchPoint?((ISketchPoint)x).Select4(append,null):((ISketchSegment)x).Select4(append,null);
            Require(ok,"Cannot select sketch item");
            append=true;
        }
    }
    void Relation(string type,params object[] entities){
        Pick(entities);
        doc.SketchAddConstraints(type);doc.ClearSelection2(true);
    }
    void Dim(string name,double value,double x,double y,char mode,params object[] items){
        Pick(items);
        object r=mode=='D'?doc.AddDiameterDimension2(x,y,0):mode=='X'?doc.AddHorizontalDimension2(x,y,0):doc.AddVerticalDimension2(x,y,0);
        var dd=r as IDisplayDimension;
        Require(dd!=null,"Dimension failed "+name);
        IDimension d=dd.GetDimension2(0);
        Require(d!=null&&d.DrivenState==2,"Not driving "+name);
        d.Name=name;
        Require(Math.Abs(d.SystemValue-value)<1e-7,name+" got "+d.SystemValue+" expected "+value);
        doc.ClearSelection2(true);
    }
    static ISketchPoint Center(object circle){return (ISketchPoint)((ISketchArc)circle).GetCenterPoint2();}
    void WithDims(Action f){
        bool previous=app.GetUserPreferenceToggle(10);
        try{
            if(previous)app.SetUserPreferenceToggle(10,false);
            f();
        }finally{if(previous)app.SetUserPreferenceToggle(10,true);}
    }
    internal void Plate(double spacing,double edge,double height,double bore,double depth){
        New(false);
        double w=spacing+2*edge,x=-edge,y=-height/2;
        object[] lines=sk.CreateCornerRectangle(x,y,0,x+w,-y,0) as object[];
        Require(lines!=null&&lines.Length==4,"Expected rectangle");
        var ends=lines.SelectMany(l=>new[]{((ISketchLine)l).GetStartPoint2(),((ISketchLine)l).GetEndPoint2()}).Cast<ISketchPoint>().ToArray();
        Func<double,double,ISketchPoint> at=(u,v)=>ends.First(pt=>Math.Abs(pt.X-u)+Math.Abs(pt.Y-v)<1e-6);
        var corner=at(x,y);var right=at(x+w,y);var up=at(x,-y);
        object a=sk.CreateCircleByRadius(0,0,0,bore/2),b=sk.CreateCircleByRadius(spacing,0,0,bore/2);
        sk.AddToDB=false;
        var p=Center(a);var q=Center(b);
        Relation("sgFIXED",p);
        Relation("sgHORIZONTALPOINTS2D",p,q);
        WithDims(()=>{
            Dim("Pitch",spacing,spacing/2,-y+.01,'X',p,q);
            Dim("BoreA",bore,.014,.018,'D',a);
            Dim("BoreB",bore,spacing+.014,.018,'D',b);
            Dim("Left",edge,x/2,y-.01,'X',corner,p);
            Dim("Bottom",height/2,x-.01,y/2,'Y',corner,p);
            Dim("Width",w,x+w/2,y-.02,'X',corner,right);
            Dim("Height",height,x-.02,0,'Y',corner,up);
        });
        Finish("Plate",depth);
    }
    internal void Round(string name,double diameter,double depth,double inner=0){
        New(false);
        var outer=sk.CreateCircleByRadius(0,0,0,diameter/2);
        object bore=inner>0?sk.CreateCircleByRadius(0,0,0,inner/2):null;
        sk.AddToDB=false;
        Relation("sgFIXED",Center(outer));
        if(bore!=null)Relation("sgCONCENTRIC",outer,bore);
        WithDims(()=>{
            Dim("OD",diameter,diameter*.7,diameter*.7,'D',outer);
            if(bore!=null)Dim("ID",inner,-diameter*.7,diameter*.7,'D',bore);
        });
        Finish(name,depth);
    }
    internal void CheckVolume(double expected){
        Require(Math.Abs(Volume()-expected)<Math.Max(.001,expected*1e-6),"Volume mismatch");
    }
    // Stock section local origin is the bottom left outside corner, extrusion along +Z.
    internal void Stock(string name,double width,double height,double depth,double wall){
        New(false);
        double w=width/1000,h=height/1000,t=wall/1000;
        Func<double,ISketchPoint[]> rectangle=inset=>{
            object[] lines=sk.CreateCornerRectangle(inset,inset,0,w-inset,h-inset,0) as object[];
            Require(lines!=null&&lines.Length==4,"No profile "+name);
            var pts=lines.SelectMany(l=>new[]{((ISketchLine)l).GetStartPoint2(),((ISketchLine)l).GetEndPoint2()}).Cast<ISketchPoint>().ToArray();
            Func<double,double,ISketchPoint> at=(x,y)=>pts.First(pt=>Math.Abs(pt.X-x)+Math.Abs(pt.Y-y)<1e-6);
            return new[]{at(inset,inset),at(w-inset,inset),at(inset,h-inset)};
        };
        var outer=rectangle(0);
        var inner=t>0?rectangle(t):null;
        sk.AddToDB=false;
        Relation("sgFIXED",outer[0]);
        WithDims(()=>{
            Dim("Width",w,w/2,-.02,'X',outer[0],outer[1]);
            Dim("Height",h,-.02,h/2,'Y',outer[0],outer[2]);
            if(inner!=null){
                Dim("LeftWall",t,0,-.01,'X',outer[0],inner[0]);
                Dim("BaseWall",t,-.01,0,'Y',outer[0],inner[0]);
                Dim("RightWall",t,w,-.01,'X',inner[1],outer[1]);
                Dim("TopWall",t,-.01,h,'Y',inner[2],outer[2]);
            }
        });
        Finish(name,depth/1000);
    }
    internal void CheckPitch(double mm,double bore){
        var body=(IBody2)((object[])((IPartDoc)doc).GetBodies2(0,false))[0];
        var holes=new List<double[]>();
        foreach(IFace2 face in (object[])body.GetFaces()){
            var surface=(ISurface)face.GetSurface();
            if(surface.IsCylinder()){
                var data=(double[])surface.CylinderParams;
                Require(Math.Abs(data[6]*2000-bore)<.0001,"Bore size mismatch");
                holes.Add(data);
            }
        }
        Require(holes.Count==2&&holes.All(h=>Math.Abs(h[1])<1e-7)&&
            Math.Abs(holes.Min(h=>h[0]))<1e-7&&Math.Abs(holes.Max(h=>h[0])*1000-mm)<.0001,"Bore locations incorrect");
    }
    internal void EditPitch(double mm){
        Guard();
        var dim=doc.Parameter("Pitch@Layout") as IDimension;
        Require(dim!=null&&dim.SetSystemValue3(mm/1000,1,null)==0&&doc.EditRebuild3(),"Pitch edit failed");
    }
    void Finish(string name,double depth){
        Guard();
        var sketch=sk.ActiveSketch as ISketch;
        int status=sketch.GetConstrainedStatus();
        Require(status==3,name+" sketch status "+status);
        ((IFeature)sketch).Name="Layout";
        doc.ClearSelection2(true);
        var f=doc.FeatureManager.FeatureExtrusion2(true,false,false,0,0,depth,depth,false,false,false,false,0,0,false,false,false,false,true,true,true,0,0,false) as IFeature;
        Require(f!=null,"Extrusion failed");
        f.Name=name;
        var color=name=="Plate"||name=="Deck"?new[]{.02,.28,.47}:
            name=="Wheel"||name=="BatteryEnvelope"?new[]{.07,.09,.12}:
            name=="Roller"||name=="ControlEnvelope"?new[]{.95,.37,.06}:
            name=="Rail"||name=="Crossbar"?new[]{.29,.37,.44}:new[]{.69,.74,.79};
        doc.MaterialPropertyValues=new[]{color[0],color[1],color[2],.35,.75,.3,.25,0,0};
        Require(doc.EditRebuild3()&&doc.Extension.NeedsRebuild2==0,"Rebuild failed");
        doc.ViewZoomtofit2();
    }
    internal double Volume(){
        var bodies=((IPartDoc)doc).GetBodies2(0,false) as object[];
        Require(bodies!=null&&bodies.Length==1,"Expected one solid");
        return ((double[])((IBody2)bodies[0]).GetMassProperties(1))[3]*1e9;
    }
    internal string Save(string name){
        Guard();
        string path=Path.Combine(folder,name+(doc.GetType()==1?".SLDPRT":".SLDASM"));
        Require(!File.Exists(path),"File exists");
        int err=0,warn=0;
        bool ok=doc.Extension.SaveAs3(path,0,1,null,null,ref err,ref warn);
        Require(ok&&err==0&&File.Exists(path),"SaveAs failed "+err+" warnings "+warn);
        return path;
    }
    internal void Reopen(string path){
        Guard(); int err=0,warn=0; int kind=doc.GetType();
        app.CloseDoc(doc.GetTitle());
        Require(app.GetOpenDocumentByName(path)==null,"Document did not close");
        doc=app.OpenDoc6(path,kind,1,"",ref err,ref warn) as IModelDoc2;
        Require(err==0&&doc!=null,"Reopen failed "+err);
        owned.Add(doc);Guard();
        Require(doc.ForceRebuild3(false)&&doc.Extension.NeedsRebuild2==0,"Reopen rebuild failed");
    }
}
