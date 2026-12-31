using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using SolidWorks.Interop.sldworks;

internal sealed partial class Builder {
    // Only for native parts created by this builder in its private folder.
    static string Fingerprint(string path){
        using(var input=File.OpenRead(path))
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
    }
    void UnloadSample(){
        Guard();
        var list=(object[])app.GetDocuments();
        Require(list.Length==app.GetDocumentCount()&&list.Cast<IModelDoc2>().All(d=>
            String.Equals(Path.GetDirectoryName(d.GetPathName()),folder,StringComparison.OrdinalIgnoreCase)),
            "Unexpected document before drawing");
        app.CloseAllDocuments(true);
        Require(!app.Visible&&app.GetDocumentCount()==0,"Could not release sample");
        doc=null;sk=null;list=null;owned.Clear();
        GC.Collect();GC.WaitForPendingFinalizers();
    }
    string MakeDrawings(double radius,TransmissionSpec drive=null){
        FuelLog("Preparing native drawings");
        UnloadSample();
        var model=Path.Combine(folder,"FRC_VehicleSweep.STEP");
        string fingerprint=Fingerprint(model),rev=fingerprint.Substring(0,12).ToUpperInvariant();
        var names=drive==null?new[]{"G_Panel","V_Pad","G_Hood"}:new[]{"G_Panel","V_Pad","G_Hood","D_Shaft"};
        var inputs=Directory.GetFiles(folder).Where(p=>new[]{".SLDPRT",".SLDASM",".STEP"}.Contains(Path.GetExtension(p).ToUpperInvariant())).ToDictionary(p=>Path.GetFileName(p),p=>Fingerprint(p));
        var sheets=new List<object>();
        var files=new Dictionary<string,string>();
        foreach(string name in names){
            var item=new NativeSheet(this,name,rev,radius,drive==null?0:480+drive.extension).Create();
            sheets.Add(item);
            UnloadSample();
            foreach(var ext in new[]{".SLDDRW",".pdf"}){
                var key=name+"-"+rev+ext;files.Add(key,Fingerprint(Path.Combine(folder,key)));
            }
            FuelLog("Native drawing checked "+name);
        }
        Require(inputs.All(pair=>Fingerprint(Path.Combine(folder,pair.Key))==pair.Value),"Model bytes changed while drawing");
        string output=Path.Combine(folder,"drawings.json");
        File.WriteAllText(output,DetailJson.Serialize(new {revision=rev,step_sha256=fingerprint,inputs,files,sheets,
            fabrication_ready=false,scope="A3 review drawings. Verify material, fits, forming allowance, fasteners and tolerances before manufacture."}));
        FuelLog("Verified");
        return output;
    }
    sealed class NativeSheet {
        readonly Builder owner;
        readonly string name,path,rev;
        readonly bool panel,hood,shaft;
        readonly double length;
        readonly double radius;
        IModelDoc2 part;
        IModelDoc2 drawing;
        IEdge[] edges;
        readonly List<double> angular=new List<double>();
        readonly List<double> expected=new List<double>();
        readonly List<object> stages=new List<object>();
        IDrawingDoc Draw{get{return (IDrawingDoc)drawing;}}
        internal NativeSheet(Builder b,string id,string revision,double inner,double axle){
            shaft=id=="D_Shaft";length=axle;
            owner=b;name=id;rev=revision;panel=id=="G_Panel";hood=id=="G_Hood";
            path=Path.Combine(owner.folder,name+".SLDPRT");radius=inner;
        }
        static double[] Point(object v){return (double[])((IVertex)v).GetPoint();}
        static bool Eq(double x,double y){return Math.Abs(x-y)<.00001;}
        IEdge Ring(double x,double y,double r,double z=0){
            return edges.Single(e=>{
                var c=e.IGetCurve();
                if(!c.IsCircle())return false;
                var p=(double[])c.CircleParams;
                return Eq(p[0]*1000,x)&&Eq(p[1]*1000,y)&&Eq(p[2]*1000,z)&&Eq(p[6]*1000,r);
            });
        }
        IEdge Line(int axis,double value,double z=0){
            return edges.Single(e=>{
                if(!e.IGetCurve().IsLine())return false;
                var a=Point(e.GetStartVertex());var b=Point(e.GetEndVertex());
                return Eq(a[axis]*1000,value)&&Eq(b[axis]*1000,value)&&Eq(a[2]*1000,z)&&Eq(b[2]*1000,z);
            });
        }
        void Measure(IView v,char type,double mm,double x,double y,IEdge first,IEdge second=null,int digits=2){
            owner.Guard();
            drawing.ClearSelection2(true);
            Require(v.SelectEntity(first,false)&&(second==null||v.SelectEntity(second,true)),"Drawing selection "+mm);
            x/=1000;y/=1000;
            var dd=(type=='D'?drawing.AddDiameterDimension2(x,y,0):
                    type=='R'?drawing.AddRadialDimension2(x,y,0):
                    type=='H'?drawing.AddHorizontalDimension2(x,y,0):drawing.AddVerticalDimension2(x,y,0)) as IDisplayDimension;
            Require(dd!=null,"Missing dimension "+mm);
            var actual=dd.GetDimension2(0).SystemValue*1000;
            Require(Eq(mm,actual),"Expected "+mm+" drawing returned "+actual);
            if(digits==3){
                dd.SetPrecision3(3,3,3,3);
                Require(dd.GetPrimaryPrecision2()==3,"Expected three decimal places");
            }
            expected.Add(mm);
            drawing.ClearSelection2(true);
        }
        IView ViewAt(int direction,double x,double y,double scale){
            string viewName=((string[])part.GetModelViewNames())[direction];
            var v=Draw.CreateDrawViewFromModelView3(path,viewName,x/1000,y/1000,0);
            Require(v!=null,"View "+viewName);
            v.ScaleDecimal=scale;
            return v;
        }
        void Note(double x,double y,double height,string text){
            var n=(INote)drawing.InsertNote(text);
            Require(n!=null,"Note "+text);
            n.SetHeight(height/1000);
            Require(n.IGetAnnotation().SetPosition2(x/1000,y/1000,0),"Note placement");
            drawing.ClearSelection2(true);
        }
        void HoodAngle(IView v){
            drawing.ClearSelection2(true);
            var ends=edges.Where(e=>e.IGetCurve().IsLine()&&Eq(Point(e.GetStartVertex())[2],0)&&Eq(Point(e.GetEndVertex())[2],0)).ToArray();
            Require(ends.Length==2&&v.SelectEntity(ends[0],false)&&v.SelectEntity(ends[1],true),"Hood angle edges");
            var dd=drawing.AddDimension2(.137,.186,0) as IDisplayDimension;
            Require(dd!=null&&Eq(dd.GetDimension2(0).SystemValue/Rad,86),"Hood opening angle");
            angular.Add(86);drawing.ClearSelection2(true);
        }
        void Title(){
            drawing.ClearSelection2(true);
            Require(Draw.ActivateView(""),"Sheet focus");
            Action<double,double,double,double> rule=(x,y,u,v)=>Require(
                drawing.ICreateLine2(x/1000,y/1000,0,u/1000,v/1000,0)!=null,"Border");
            rule(10,10,410,10);rule(410,10,410,287);rule(410,287,10,287);rule(10,287,10,10);
            rule(10,42,410,42);rule(10,261,410,261);
            foreach(double x in new[]{155.0,246,309,353})rule(x,10,x,42);
            drawing.ClearSelection2(true);
            Note(20,279,6,"FRC    /    "+(shaft?"ROLLER DRIVE SHAFT":hood?"CYLINDRICAL GUIDE":panel?"ROLLER SIDE PANEL":"PIVOT MOUNT PLATE"));
            Note(273,278,4,"DESIGN REVIEW    /    NOT FOR FABRICATION");
            Note(20,36,3.5,"PART   /   "+name);Note(20,24,4,"MATERIAL AND TOLERANCES TBD");
            Note(163,36,3.5,"STEP REVISION");Note(163,24,5,rev);
            Note(253,36,3.5,"UNITS");Note(253,24,5,"mm");
            Note(316,36,3.5,"SHEET");Note(316,24,5,"A3");
            Note(360,36,3.5,"QUANTITY");Note(360,24,5,(panel||shaft)?"2":"1");
            if(shaft){
                Note(25,245,4,"END PROFILE   /   5 : 1");
                Note(25,133,4,"SIDE   /   1 : 2");
                Note(202,228,4,"ROUNDED HEX   /   6 FLATS");
                Note(202,210,3.5,"Stock diameter 13.70 mm. Retain original corner arcs.");
                Note(202,195,3.5,"Opposing faces 12.70 mm apart at three orientations.");
                Note(202,180,3.5,"Verify actual pulley and bearing fits before cutting.");
                Note(202,165,3.5,"Axial retention hardware and tolerances TBD.");
            }else if(hood){
                Note(25,242,4,"END PROFILE   /   1 : 1");
                Note(25,143,4,"SIDE   /   1 : 2");
                Note(274,223,4,"FORMED SHEET   /   3.175 mm");
                Note(274,208,3.5,"Neutral axis and springback TBD.");
                Note(274,197,3.5,"Verify fit in both panel grooves.");
                Note(274,186,3.5,"Do not use arc length as cut length.");
            }else{
                Note(22,254,3.5,panel?"GROOVED FACE   /   1 : 1":"FACE   /   1 : 1");
                Note(267,249,3.5,"EDGE   /   1 : 1");
                Note(303,119,4,"REVIEW NOTES");
                Note(303,105,3.5,panel?"Bearing bores   2X   /   Tie holes   2X":"Mount holes   4X   /   through");
                Note(303,94,3.5,panel?"Blind groove   /   depth 2 mm":"Check riser alignment.");
                if(panel)Note(303,75,3.5,"Groove width 3.675   /   arc 88 deg");
                Note(303,83,3.5,panel?"Three windows   /   through":"Check fastener clearance.");
                Note(303,60,3.5,"Check DXF revision before cutting.");
            }
        }
        void Layout(){
            owner.Guard();
            drawing=owner.app.NewDocument(templates+"a3.drwdot",8,0,0) as IModelDoc2;
            Require(drawing!=null,"New A3 drawing");
            owner.owned.Add(drawing);owner.doc=drawing;owner.Guard();
            var sheet=Draw.IGetCurrentSheet();
            Require(Draw.SetupSheet6(sheet.GetName(),8,13,1,1,true,"",.42,.297,"",true,0,0,0,0,0,0),"Setup A3");
            sheet=Draw.IGetCurrentSheet();
            sheet.SheetFormatVisible=false;
            Draw.AutomaticViewUpdate=true;
            var main=shaft?ViewAt(2,105,194,5):ViewAt(2,137,hood?211:149,1);
            var side=shaft?ViewAt(4,210,100,.5):ViewAt(4,hood?145:277,hood?80:149,hood?.5:1);
            if(!hood&&!shaft)ViewAt(7,351,187,.32);
            sheet=Draw.IGetCurrentSheet();
            Require(sheet.SetScale(1,1,false,false),"Set sheet scale");
            drawing.ForceRebuild3(false);
            owner.WithDims(()=>{
                if(shaft){
                    Measure(main,'V',12.7,47,194,Line(1,-6.35),Line(1,6.35));
                    var arc=edges.First(e=>{
                        var c=e.IGetCurve();
                        if(!c.IsCircle()||!Eq(((double[])c.CircleParams)[2],0))return false;
                        var a=Point(e.GetStartVertex());var b=Point(e.GetEndVertex());
                        return a[0]+b[0]<-.012;
                    });
                    Measure(main,'R',6.85,154,237,arc);
                    var rail=edges.Where(e=>e.IGetCurve().IsLine()&&
                        Eq(Math.Abs(Point(e.GetStartVertex())[2]-Point(e.GetEndVertex())[2])*1000,length))
                        .OrderByDescending(e=>Point(e.GetStartVertex())[0]).ThenBy(e=>Point(e.GetStartVertex())[1]).First();
                    Measure(side,'H',length,210,69,rail);
                }else if(hood){
                    HoodAngle(main);
                    Measure(main,'R',radius,115,149,Ring(0,0,radius));
                    Measure(main,'R',radius+3.175,216,242,Ring(0,0,radius+3.175),null,3);
                    Measure(side,'H',453.5,145,55,edges.Single(e=>e.IGetCurve().IsLine()&&Eq(Point(e.GetStartVertex())[0]*1000,(radius+3.175)*Math.Sin(43*Rad))&&Eq(Point(e.GetEndVertex())[0]*1000,(radius+3.175)*Math.Sin(43*Rad))));
                }else{
                    double a=panel?91.5:80,b=panel?0:-80,t=panel?132:80;
                    var left=Line(0,a);var right=Line(0,-a);var bottom=Line(1,b);
                    Measure(main,'H',2*a,137,51,left,right);
                    Measure(main,'V',t-b,22,149,bottom,Line(1,t));
                    Measure(side,'H',6.35,290,233,left,Line(0,a,6.35));
                    if(panel){
                        var u=Ring(57.5,30,14.2875);var v=Ring(-57.5,30,14.2875);
                        var s=Ring(50,117,2.75);var q=Ring(-50,117,2.75);
                        Measure(main,'H',115,137,67,u,v);
                        Measure(main,'H',100,137,238,s,q);
                        Measure(main,'V',30,244,97,bottom,v);
                        Measure(main,'V',117,258,151,bottom,q);
                        Measure(main,'D',28.575,218,135,v,null,3);
                        Measure(main,'D',5.5,213,229,q);
                        Measure(main,'R',radius-.25,123,171,Ring(0,0,radius-.25));
                    }else{
                        var a1=Ring(60,-60,3.3);var a2=Ring(-60,-60,3.3);
                        var a3=Ring(-60,60,3.3);
                        Measure(main,'H',120,137,60,a1,a2);
                        Measure(main,'V',120,235,149,a2,a3);
                        Measure(main,'H',20,65,235,left,Ring(60,60,3.3));
                        Measure(main,'V',20,246,80,bottom,a2);
                        Measure(main,'D',6.6,221,236,a3);
                        Measure(main,'R',10,39,237,Ring(70,70,10));
                    }
                }
            });
            Title();drawing.ViewZoomtofit2();drawing.ForceRebuild3(false);
        }
        void Change(string key,double value){
            owner.Guard();
            Require(Object.ReferenceEquals(part,Draw.IGetFirstView().IGetNextView().ReferencedDocument)&&part.GetPathName()==path,"Wrong reference before edit");
            var d=part.Parameter(key) as IDimension;
            Require(d!=null&&d.DrivenState==2&&d.SetSystemValue3(value/1000,1,null)==0,"Cannot change "+key);
            Require(part.ForceRebuild3(false)&&Eq(d.SystemValue*1000,value),"Referenced model rebuild "+key);
            owner.Guard();
        }
        void Inspect(string state,double delta){
            owner.Guard();Draw.ForceRebuild();
            Require(drawing.ForceRebuild3(false),"Rebuild sheet");
            double w=0,h=0;Draw.IGetCurrentSheet().GetSize(ref w,ref h);
            Require(Eq(w,.42)&&Eq(h,.297),"A3 size");
            var angles=new List<double>();var numbers=new List<double>();var views=new List<object>();
            for(var v=Draw.IGetFirstView().IGetNextView();v!=null;v=v.IGetNextView()){
                var source=v.ReferencedDocument;
                Require(source!=null&&String.Equals(source.GetPathName(),path,StringComparison.OrdinalIgnoreCase),"Wrong drawing reference");
                var extent=(double[])v.GetOutline();
                Require(extent[0]>0&&extent[2]<.42&&extent[1]>0&&extent[3]<.297,"Off page");
                views.Add(new {orientation=v.GetOrientationName(),scale=v.ScaleDecimal,extent_m=extent});
                var dims=(object[])v.GetDisplayDimensions()??new object[0];
                foreach(IDisplayDimension dd in dims){
                    var an=dd.IGetAnnotation();
                    Require(!an.IsDangling()&&!dd.GetOverride(),"Dangling or overridden dimension");
                    if(dd.Type2==3)angles.Add(dd.GetDimension2(0).SystemValue/Rad);
                    else numbers.Add(dd.GetDimension2(0).SystemValue*1000);
                }
            }
            var goal=expected.Select(x=>x+(hood&&x<200||panel&&Eq(x,radius-.25)||(shaft&&Eq(x,length))||(!shaft&&!panel&&!hood&&Eq(x,6.35))?delta:0)).OrderBy(x=>x).ToArray();
            numbers.Sort();
            Require(views.Count==(hood||shaft?2:3)&&numbers.Count==goal.Length&&numbers.Zip(goal,Eq).All(x=>x),
                state+" dimension mismatch "+string.Join(",",numbers)+" vs "+string.Join(",",goal));
            Require(angular.Count==angles.Count&&angular.Zip(angles,Eq).All(x=>x),"Angular dimension mismatch "+string.Join(",",numbers));
            stages.Add(new {state,views,dimensions_mm=numbers,angles_deg=angles});
        }
        void Write(string p){
            int e=0,w=0;owner.Guard();
            Require(!File.Exists(p)&&drawing.Extension.SaveAs3(p,0,1,null,null,ref e,ref w)&&e==0&&File.Exists(p),"Drawing export "+e+" / "+w);
        }
        internal object Create(){
            int e=0,w=0;
            part=owner.app.OpenDoc6(path,1,1,"",ref e,ref w) as IModelDoc2;
            Require(e==0&&part!=null&&part.GetPathName()==path,"Local part "+name);
            owner.owned.Add(part);owner.doc=part;owner.Guard();
            var body=owner.Solid();
            edges=((object[])body.GetEdges()).Cast<IEdge>().ToArray();
            Layout();
            var prefix=Path.Combine(owner.folder,name+"-"+rev);
            var native=prefix+".SLDDRW";
            Write(native);Write(prefix+".pdf");
            owner.Reopen(native);drawing=owner.doc;
            Inspect("reopened",0);
            part=Draw.IGetFirstView().IGetNextView().ReferencedDocument;owner.owned.Add(part);
            string key=shaft?"D1@Shaft":panel?"Curve0@SK_Seat":hood?"Curve0@Layout":"D1@Pad";
            double changed=hood||panel?(radius>=113?-1:1):.5;
            double start=shaft?length:panel?2*(radius-.25):hood?2*radius:6.35;
            Change(key,start+(hood||panel?2:1)*changed);
            Inspect("changed",changed);
            Change(key,start);
            Inspect("restored",0);
            return new {name,key,stages};
        }
    }
}
