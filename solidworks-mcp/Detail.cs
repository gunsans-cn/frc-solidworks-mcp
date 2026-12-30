using System;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed partial class Builder {
    const string PitchRef="\"Pitch@Layout\"";
    static string N(double x){return x.ToString("0.##########",CultureInfo.InvariantCulture);}
    static string Ref(string id){return "\""+id+"\"";}
    void Link(string target,string expression){
        var eq=(IEquationMgr)doc.GetEquationMgr();
        string rule=Ref(target)+" = "+expression;
        Require(doc.Parameter(target)!=null,"Unknown target: "+target);
        int index=eq.Add2(-1,rule,true);
        Require(index>=0,"Equation failed: "+rule);
    }
    void Health(string step){
        Guard();
        Require(doc.EditRebuild3()&&doc.Extension.NeedsRebuild2==0,"Rebuild failed: "+step);
        for(IFeature f=doc.FirstFeature() as IFeature;f!=null;f=f.GetNextFeature() as IFeature){
            bool warn;int code=f.GetErrorCode2(out warn);
            Require(code==0,"Feature "+f.Name+" code "+code+" at "+step);
        }
    }
    IBody2 Solid(){
        var set=((IPartDoc)doc).GetBodies2(0,false) as object[];
        Require(set!=null&&set.Length==1,"Not a single solid");
        return (IBody2)set[0];
    }
    void Tag(object feature,string name){
        var f=feature as IFeature;
        Require(f!=null,"Feature failed: "+name);
        f.Name=name;doc.ClearSelection2(true);
        Require(f.Name==name,"Feature name taken "+name);
        Health(name);
    }
    void BeginCut(){
        Guard();doc.ClearSelection2(true);
        var plane=doc.FirstFeature() as IFeature;
        while(plane!=null&&plane.GetTypeName2()!="RefPlane")plane=plane.GetNextFeature() as IFeature;
        Require(plane!=null&&plane.Select2(false,0),"Missing sketch plane");
        sk=doc.SketchManager;
        sk.InsertSketch(true);
        Require(sk.ActiveSketch!=null,"No cut sketch");sk.AddToDB=true;
    }
    void Cut(string name,double depth){
        sk.AddToDB=false;
        var sketch=sk.ActiveSketch as ISketch;
        int status=sketch.GetConstrainedStatus();
        Require(status==3,name+" sketch status "+status);
        ((IFeature)sketch).Name="SK_"+name;
        doc.ClearSelection2(true);
        var f=doc.FeatureManager.FeatureCut4(true,false,true,depth==0?1:0,0,depth/1000,.001,
            false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,0,0,false,false);
        Tag(f,name);
    }
    void Edges(string name,int expected,Func<IEdge,bool> filter,Func<object> operation){
        Guard();doc.ClearSelection2(true);
        var sel=((ISelectionMgr)doc.SelectionManager).CreateSelectData();sel.Mark=1;
        int count=0;
        foreach(IEdge e in (object[])Solid().GetEdges()){
            if(!filter(e))continue;
            Require(((IEntity)e).Select4(count>0,sel),"Cannot pick "+name);
            count++;
        }
        Require(count==expected,name+" picked "+count+" edges, expected "+expected);
        Tag(operation(),name);
    }
    static bool Near(double a,double b){return Math.Abs(a-b)<.0001;}
    static bool Upright(IEdge e,out double x,out double y){
        x=y=0;
        var c=(ICurve)e.GetCurve();
        if(!c.IsLine())return false;
        var a=(double[])((IVertex)e.GetStartVertex()).GetPoint();
        var b=(double[])((IVertex)e.GetEndVertex()).GetPoint();
        x=a[0]*1000;y=a[1]*1000;
        return Near(x,b[0]*1000)&&Near(y,b[1]*1000)&&Math.Abs(a[2]-b[2])>.0002;
    }
    void Rounds(string name,double r,int n,Func<double,double,bool> use){
        Edges(name,n,e=>{double x,y;return Upright(e,out x,out y)&&use(x,y);},
            ()=>doc.FeatureManager.FeatureFillet3(2,r/1000,0,0,0,0,0,null,null,null,null,null,null,null));
    }
    void BreakEdges(string name,double diameter,double chamfer,int count,Func<double,double,double,bool> where){
        Edges(name,count,e=>{
            var c=(ICurve)e.GetCurve();if(!c.IsCircle())return false;
            var a=(double[])c.CircleParams;
            return Near(a[6]*2000,diameter)&&where(a[0]*1000,a[1]*1000,a[2]*1000);
        },()=>doc.FeatureManager.InsertFeatureChamfer(0,1,chamfer/1000,Math.PI/4,0,0,0,0));
    }
    // Each coordinate is measured from a fixed origin in the same sketch.
    ISketchPoint Datum(){
        var zero=sk.CreatePoint(0,0,0) as ISketchPoint;
        Require(zero!=null,"No local datum");
        return zero;
    }
    void Locate(ISketchPoint zero,ISketchPoint point,double x,double y,string id){
        if(x==0)Relation("sgVERTICALPOINTS2D",zero,point);
        else Dim("X"+id,Math.Abs(x)/1000,x/2000,(y+8*Math.Sign(y))/1000,'X',zero,point);
        if(y==0)Relation("sgHORIZONTALPOINTS2D",zero,point);
        else Dim("Y"+id,Math.Abs(y)/1000,(x+6*Math.Sign(x))/1000,y/2000,'Y',zero,point);
    }
    void Four(string name,double pitch,double x,double y,double diameter,double depth,string parent){
        BeginCut();
        var zero=Datum();
        var circles=new List<object>();
        double[] xs={-x,-x,pitch+x,pitch+x},ys={y,-y,y,-y};
        for(int i=0;i<4;i++)circles.Add(sk.CreateCircleByRadius(xs[i]/1000,ys[i]/1000,0,diameter/2000));
        sk.AddToDB=false;
        Relation("sgFIXED",zero);
        WithDims(()=>{
            for(int i=0;i<4;i++){
                Locate(zero,Center(circles[i]),xs[i],ys[i],(i+1).ToString());
                if(i==0)Dim("Dia",diameter/1000,(xs[i]-7)/1000,(ys[i]+7)/1000,'D',circles[i]);
                else Relation("sgSAMELENGTH",circles[0],circles[i]);
            }
        });
        Cut(name,depth);
        string suffix="@SK_"+name;
        if(parent==null){
            if(x!=0)Link("X2"+suffix,Ref("X1"+suffix));
            Link("X3"+suffix,PitchRef+(x==0?"":" + "+Ref("X1"+suffix)));
            Link("X4"+suffix,Ref("X3"+suffix));
            for(int i=2;i<=4;i++)Link("Y"+i+suffix,Ref("Y1"+suffix));
        }else{
            foreach(string axis in new[]{"X","Y"})for(int i=1;i<=4;i++)Link(axis+i+suffix,Ref(axis+i+"@SK_"+parent));
        }
        Health(name+" pattern");
    }
    // Bind every vertex to named driving dimensions. Use the same coordinate
    // construction for diagonal plate windows and the broached hexagon.
    void Polygon(double[][] points,ISketchPoint zero,string prefix){
        int n=points.Length;
        var lines=new ISketchLine[n];
        sk.AddToDB=true;
        for(int i=0;i<n;i++){
            var p=points[i];var q=points[(i+1)%n];
            lines[i]=(ISketchLine)sk.CreateLine(p[0]/1000,p[1]/1000,0,q[0]/1000,q[1]/1000,0);
            Require(lines[i]!=null,"Cannot create edge "+prefix+i);
        }
        sk.AddToDB=false;
        for(int i=0;i<n;i++){
            var a=(ISketchPoint)lines[(i+n-1)%n].GetEndPoint2();
            var b=(ISketchPoint)lines[i].GetStartPoint2();
            if(!Object.ReferenceEquals(a,b)&&!((int[])a.GetID()).SequenceEqual((int[])b.GetID()))
                Relation("sgCOINCIDENT",a,b);
        }
        WithDims(()=>{
            for(int i=0;i<n;i++)Locate(zero,(ISketchPoint)lines[i].GetStartPoint2(),points[i][0],points[i][1],prefix+(i+1));
        });
    }
    static double[] XY(double x,double y){return new[]{x,y};}
    void Lighten(double pitch,double web,double depth,double fillet){
        BeginCut();
        var p=Datum();sk.AddToDB=false;Relation("sgFIXED",p);
        double a=(pitch-web)/2,b=(pitch+web)/2;
        Polygon(new[]{XY(21,-22),XY(a-8,-22),XY(a+8,22),XY(21,22)},p,"L");
        Polygon(new[]{XY(b-8,-22),XY(pitch-21,-22),XY(pitch-21,22),XY(b+8,22)},p,"R");
        Cut("Lightening",depth);
        const string suffix="@SK_Lightening";
        string left=Ref("XL1"+suffix);
        Link("XL4"+suffix,left);
        Link("XL2"+suffix,PitchRef+" / 2 - "+N(web/2+8)+"mm");
        Link("XL3"+suffix,Ref("XL2"+suffix)+" + 16mm");
        Link("XR1"+suffix,PitchRef+" - "+Ref("XL3"+suffix));
        Link("XR4"+suffix,PitchRef+" - "+Ref("XL2"+suffix));
        Link("XR2"+suffix,PitchRef+" - "+left);
        Link("XR3"+suffix,Ref("XR2"+suffix));
        foreach(string name in new[]{"L2","L3","L4","R1","R2","R3","R4"})
            Link("Y"+name+suffix,Ref("YL1"+suffix));
        Health("Window constraints");
        Rounds("WindowRadius",fillet,8,(x,y)=>Near(Math.Abs(y),22)&&x>=20.9&&x<=pitch-20.9);
    }
    internal void FinePlate(double pitch,double thickness,double bore,double seatDepth,double outerR,
                            double web=10,double depth=0,double fillet=5){
        Plate(pitch/1000,.025,.060,bore/1000,thickness/1000);
        Link("Width@Layout",PitchRef+" + 50mm");
        Link("BoreB@Layout",Ref("BoreA@Layout"));
        Health("layout");
        Rounds("OuterRadius",outerR,4,(x,y)=>(Near(x,-25)||Near(x,pitch+25))&&Near(Math.Abs(y),30));
        Four("Mount",pitch,12.7,19.05,5.5,0,null);
        Four("Spotface",pitch,12.7,19.05,10,seatDepth,"Mount");
        Four("Retainers",pitch,0,21,4.2,0,null);
        Lighten(pitch,web,depth,fillet);
        BreakEdges("BearingLead",bore,.35,4,(x,y,z)=>Near(y,0));
        doc.ViewZoomtofit2();
    }
}
