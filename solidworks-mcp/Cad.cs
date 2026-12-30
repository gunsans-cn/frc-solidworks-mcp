using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed class Cad {
    static IModelDoc2 last;
    static string identity;
    readonly ISldWorks app;
    readonly IModelDoc2 doc;
    readonly int kind;
    readonly string config;
    internal readonly string Revision;

    static ISldWorks Running(){
        try {return (ISldWorks)Marshal.GetActiveObject("SldWorks.Application");}
        catch(COMException e){
            if(e.ErrorCode==unchecked((int)0x800401E3))return null;
            throw;
        }
    }
    Cad(ISldWorks a,IModelDoc2 d){
        app=a; doc=d;kind=d.GetType();
        if(!Object.ReferenceEquals(last,d)){identity=Guid.NewGuid().ToString("N");last=d;}
        config=kind==1||kind==2 ? d.ConfigurationManager.ActiveConfiguration.Name:"";
        Revision=identity+"-"+d.GetUpdateStamp().ToString()+"-"+config;
    }
    internal static Cad Active(){
        ISldWorks a=Running();
        if(a==null)throw new Exception("No running SOLIDWORKS in this Windows session. Start it normally with the same privilege level.");
        var d=a.ActiveDoc as IModelDoc2;
        if(d==null){last=null;throw new Exception("No active model. Open a part or assembly.");}
        return new Cad(a,d);
    }
    internal static J Status(){
        var a=Running();
        if(a==null){last=null;return new J{{"connected",false},{"message","SOLIDWORKS is not running or not visible to this session."}};}
        var d=a.ActiveDoc as IModelDoc2;
        if(d==null){last=null;return new J{{"connected",true},{"pid",a.GetProcessID()},{"version",a.RevisionNumber()},{"document",null}};}
        return new Cad(a,d).Info();
    }
    internal J Info(){
        var info=new J{{"connected",true},{"pid",app.GetProcessID()},{"version",app.RevisionNumber()},
            {"document",doc.GetTitle()},{"type",kind==1?"part":kind==2?"assembly":kind==3?"drawing":"other"},
            {"configuration",config},{"revision",Revision},{"dirty",doc.GetSaveFlag()},{"read_only",doc.IsOpenedReadOnly()}};
        if(kind==1||kind==2){
            info["sketch_active"]=doc.GetActiveSketch2()!=null;
            info["rebuild_status"]=doc.Extension.NeedsRebuild2;
            try{
                double[] box=(kind==1?((IPartDoc)doc).GetPartBox(true):((IAssemblyDoc)doc).GetBox(0)) as double[];
                if(box!=null && box.Length==6)info["approx_box_mm"]=box.Select(v=>Math.Round(v*1000,4)).ToArray();
            }catch(COMException){info["approx_box_mm"]=null;}
        }
        try{
            ISelectionMgr s=(ISelectionMgr)doc.SelectionManager;
            int count=s.GetSelectedObjectCount2(-1);info["selection_count"]=count;
            var rows=new List<object>();
            for(int i=1;i<=Math.Min(count,12);i++){
                object o=s.GetSelectedObject6(i,-1);
                var dd=o as IDisplayDimension;var f=o as IFeature;var c=o as IComponent2;
                rows.Add(new {type_code=s.GetSelectedObjectType3(i,-1),name=dd!=null?dd.GetNameForSelection():f!=null?f.Name:c!=null?c.Name2:null});
            }
            info["selection"]=rows;
        }catch(COMException){info["selection_unavailable"]=true;}
        return info;
    }
    internal byte[] View(){
        string path=Path.Combine(Path.GetTempPath(),"sw-"+Guid.NewGuid().ToString("N")+".bmp");
        try{
            if(!doc.SaveBMP(path,0,0)||!File.Exists(path))throw new Exception("No rendered view available. Open a visible model viewport in SOLIDWORKS.");
            using(var img=Image.FromFile(path)){
                double k=Math.Min(1,1600.0/Math.Max(img.Width,img.Height));
                using(var result=new Bitmap(img,Math.Max(1,(int)(img.Width*k)),Math.Max(1,(int)(img.Height*k))))
                using(var stream=new MemoryStream()){
                    result.Save(stream,ImageFormat.Png);
                    if(stream.Length>9000000)throw new Exception("Image too large");
                    if(Active().Revision!=Revision)throw new Exception("Model changed during capture. Retry.");
                    return stream.ToArray();
                }
            }
        }finally{if(File.Exists(path))File.Delete(path);}
    }

    IEnumerable<IFeature> Walk(IFeature f,bool sub,int depth,HashSet<IFeature> seen){
        int traversed=0;
        while(f!=null){
            if(++traversed>10000||seen.Count>10000)throw new Exception("Feature traversal limit reached");
            if(seen.Add(f)){
                yield return f;
                if(depth<6 && (kind==1||f.GetTypeName2()!="Reference")){
                    foreach(var child in Walk(f.GetFirstSubFeature() as IFeature,true,depth+1,seen))yield return child;
                }
            }
            f=(sub?f.GetNextSubFeature():f.GetNextFeature()) as IFeature;
        }
    }
    IEnumerable<IFeature> Features(){return Walk(doc.FirstFeature() as IFeature,false,0,new HashSet<IFeature>());}
    static IEnumerable<IDisplayDimension> Display(IFeature f){
        var dd=f.GetFirstDisplayDimension() as IDisplayDimension;int count=0;
        while(dd!=null){
            if(++count>5000)throw new Exception("Dimension traversal limit reached");
            yield return dd;
            dd=f.GetNextDisplayDimension(dd) as IDisplayDimension;
        }
    }
    static string Key(IDimension d){
        string[] terms=d.FullName.Split('@');
        return terms.Length>=2?terms[0]+"@"+terms[1]:d.FullName;
    }
    static string Unit(IDimension d){int k=d.GetType();return k==0?"mm":k==1?"deg":k==2?"count":"unknown";}
    static double Scale(string unit){return unit=="mm"?1000.0:unit=="deg"?180.0/Math.PI:1.0;}
    static double Value(IDimension d){
        double[] v=d.GetSystemValue3(1,null) as double[];
        if(v==null||v.Length!=1||Double.IsNaN(v[0])||Double.IsInfinity(v[0]))throw new Exception("Dimension value unavailable");
        return v[0]*Scale(Unit(d));
    }
    static bool Match(string s,string filter){return (s??"").IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0;}
    IEnumerable<object> Rows(string name,string filter){
        if(name=="sw_components"){
            if(kind!=2)throw new Exception("Requires an active assembly");
            object[] list=((IAssemblyDoc)doc).GetComponents(false) as object[];
            if(list!=null)foreach(IComponent2 c in list)
                if(Match(c.Name2,filter))yield return new {name=c.Name2,configuration=c.ReferencedConfiguration,suppression_code=c.GetSuppression2()};
            yield break;
        }
        if(kind!=1&&kind!=2)throw new Exception("Requires an active part or assembly");
        var keys=new HashSet<string>();
        foreach(IFeature f in Features()){
            if(name=="sw_sketches"){
                string type=f.GetTypeName2();
                if((type!="ProfileFeature"&&type!="3DProfileFeature")||!Match(f.Name,filter))continue;
                object row;
                try{
                    var sketch=f.GetSpecificFeature2() as ISketch;
                    if(sketch==null)throw new Exception("Sketch unavailable");
                    int code=sketch.GetConstrainedStatus();
                    var labels=new[]{"unknown","unknown","under_defined","fully_defined","over_defined","no_solution","invalid_solution","auto_solve_off"};
                    row=new {name=f.Name,is_3d=sketch.Is3D(),constraint_status=code>=0&&code<labels.Length?labels[code]:"unknown",status_code=code};
                }catch(Exception e){row=new {name=f.Name,error=e.Message};}
                yield return row;
            }else if(name=="sw_features"){
                string type=f.GetTypeName2();
                if(!Match(f.Name,filter)&&!Match(type,filter))continue;
                bool warning;int err=f.GetErrorCode2(out warning);
                yield return new {name=f.Name,type,error_code=err,warning};
            }else{
                foreach(var dd in Display(f)){
                    IDimension d=dd.GetDimension2(0);
                    if(d==null||!Match(d.FullName,filter)||!keys.Add(d.FullName))continue;
                    object row;
                    try{row=new {name=Key(d),full_name=d.FullName,feature=f.Name,unit=Unit(d),value=Value(d),driving=d.DrivenState==2,read_only=d.ReadOnly,linked=dd.IsLinked};}
                    catch(Exception e){row=new {full_name=d.FullName,error=e.Message};}
                    yield return row;
                }
            }
        }
    }
    internal object Page(string name,string filter,int offset,int limit){
        var rows=Rows(name,filter).Skip(offset).Take(limit+1).ToList();
        int? next=rows.Count>limit?(int?)(offset+limit):null;
        if(Active().Revision!=Revision)throw new Exception("Model changed during read. Retry.");
        return new {model=Info(),rows=rows.Take(limit).ToArray(),next_offset=next};
    }

    IDimension Find(string key){
        if(kind!=1||key.Split('@').Length!=2)throw new Exception("Only named part dimensions such as D1@Sketch1 are supported");
        var d=doc.Parameter(key) as IDimension;
        if(d==null||Key(d)!=key)throw new Exception("Dimension not found. Use sw_dimensions to get the exact case-sensitive name.");
        return d;
    }
    internal double Validate(string key,string unit){
        if(kind!=1||doc.IsOpenedReadOnly()||doc.IsOpenedViewOnly()||doc.GetActiveSketch2()!=null||doc.Extension.NeedsRebuild2!=0)
            throw new Exception("Use a writable fully rebuilt part outside sketch editing");
        var d=Find(key);
        if(Unit(d)!=unit||(unit!="mm"&&unit!="deg"))throw new Exception("Use the matching unit mm or deg");
        if(d.ReadOnly||d.DrivenState!=2||d.IsReference()||d.IsDesignTableDimension())throw new Exception("Dimension is not an independent driving dimension");
        IFeature owner=d.GetFeatureOwner();
        if(owner==null||owner.IsFrozen()||!Display(owner).Any(dd=>{IDimension other=dd.GetDimension2(0);return other!=null&&other.FullName==d.FullName&&!dd.IsLinked;}))
            throw new Exception("Cannot verify an unlinked dimension on an unfrozen feature");
        IEquationMgr mgr=doc.GetEquationMgr();
        if(mgr!=null)for(int i=0;i<mgr.GetCount();i++){
            string lhs=(mgr.get_Equation(i)??"").Split('=')[0].Trim().Trim('"');
            if(String.Equals(lhs,key,StringComparison.OrdinalIgnoreCase)||lhs.StartsWith(key+"@",StringComparison.OrdinalIgnoreCase))
                throw new Exception("Equation-controlled dimension; edit its source instead");
        }
        string error=Fault();
        if(error!=null)throw new Exception("Existing rebuild error: "+error);
        return Value(d);
    }
    string Fault(){
        foreach(var f in Features()){bool warn;int code=f.GetErrorCode2(out warn);if(code!=0&&!warn)return f.Name+" ("+code+")";}
        return null;
    }
    internal double Read(string key){return Value(Find(key));}
    internal void ConfirmActive(){
        if(!Object.ReferenceEquals(doc,app.ActiveDoc)||doc.ConfigurationManager.ActiveConfiguration.Name!=config)
            throw new Exception("Active part or configuration changed");
    }
    internal void Set(string key,string unit,double value){
        ConfirmActive();
        var d=Find(key);
        int status=d.SetSystemValue3(value/Scale(unit),1,null);
        if(status!=0)throw new Exception("SOLIDWORKS rejected dimension, status "+status);
        if(!doc.EditRebuild3())throw new Exception("Rebuild failed");
        string problem=Fault();
        if(problem!=null||doc.Extension.NeedsRebuild2!=0)throw new Exception("Rebuild error: "+problem);
        ConfirmActive();
    }
}
