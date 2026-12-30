using System;

internal static class Edits {
    sealed class Change {
        internal string revision,token,name,unit;
        internal double from,to;
        internal DateTime until;
        internal Change(string rev,string key,string u,double before,double after){
            revision=rev;name=key;unit=u;from=before;to=after;
            token=Guid.NewGuid().ToString("N");until=DateTime.UtcNow.AddMinutes(5);
        }
    }
    static Change pending,undo;
    static bool Equal(double x,double y){return Math.Abs(x-y)<=1e-7+Math.Abs(y)*1e-10;}
    static Cad Check(string rev){
        var c=Cad.Active();
        if(rev!=c.Revision)throw new Exception("Stale document, configuration or revision. Read dimensions again.");
        return c;
    }
    internal static object Plan(string revision,string name,string unit,double value){
        pending=null;
        var c=Check(revision);
        double old=c.Validate(name,unit);
        if(old<=0||value<=0||Equal(old,value))throw new Exception("Requires distinct positive old and new values.");
        var model=c.Info();
        Check(revision);
        pending=new Change(revision,name,unit,old,value);
        return new {model,name,unit,before=old,after=value,scope="current configuration",saved=false,
                    token=pending.token,expires_utc=pending.until.ToString("o")};
    }
    internal static object Apply(bool restore,string token){
        Change p=restore?undo:pending;
        if(p==null||p.token!=token)throw new Exception("Invalid or used token.");
        if(restore)undo=null;else pending=null;
        if(!restore&&DateTime.UtcNow>p.until)throw new Exception("Plan expired.");
        var c=Check(p.revision);
        if(!Equal(c.Validate(p.name,p.unit),p.from))throw new Exception("Dimension changed. Read again.");
        Check(p.revision);
        pending=undo=null;
        try{
            c.Set(p.name,p.unit,p.to);
            c.ConfirmActive();
            var after=Cad.Active();
            c.ConfirmActive();
            double actual=c.Read(p.name);
            if(!Equal(actual,p.to))throw new Exception("Value did not match after rebuild.");
            var model=after.Info();
            Check(after.Revision);
            if(!restore)undo=new Change(after.Revision,p.name,p.unit,actual,p.from);
            return new {model,p.name,p.unit,before=p.from,after=actual,rebuild_ok=true,saved=false,
                        restore_token=undo==null?null:undo.token};
        }catch(Exception e){
            string recovery;
            try{
                c.ConfirmActive();
                double current=c.Read(p.name);
                if(Equal(current,p.to)){
                    c.Set(p.name,p.unit,p.from);
                    if(!Equal(c.Read(p.name),p.from))throw new Exception("Original value not confirmed.");
                    recovery="Original dimension restored after failure.";
                }else if(Equal(current,p.from)) recovery="Original dimension value observed.";
                else recovery="Unexpected value. No further write attempted.";
            }catch(Exception r){recovery="Restoration unconfirmed: "+r.Message;}
            throw new Exception(e.Message+" "+recovery+" No save requested. Inspect model before saving.");
        }
    }
}
