using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using J=System.Collections.Generic.Dictionary<string,object>;

internal sealed class Envelope {
    internal struct V {
        public double x,y;
        internal V(double a,double b){x=a;y=b;}
        public static V operator+(V a,V b){return new V(a.x+b.x,a.y+b.y);}
        public static V operator-(V a,V b){return new V(a.x-b.x,a.y-b.y);}
        public static V operator*(V a,double k){return new V(a.x*k,a.y*k);}
        internal double Dot(V b){return x*b.x+y*b.y;}
        internal double Cross(V b){return x*b.y-y*b.x;}
        internal double Len(){return Math.Sqrt(Dot(this));}
        internal V Unit(){return this*(1/Len());}
        internal V Left(){return new V(-y,x);}
        internal double[] XY(){return new[]{x,y};}
    }
    internal sealed class Site {
        public V center;
        public double diameter_mm,rim_mm;
        public double radius_mm{get{return diameter_mm/2+rim_mm;}}
    }
    internal sealed class Arc {
        public int hole;
        public double angle_rad,sweep_rad;
        public V start,mid,end;
    }
    internal sealed class Window {
        public int[] hole_indices;
        public V[] corners;
        public double area_mm2;
        internal V[] triangle;
    }
    internal readonly Site[] holes;
    internal readonly double t,web,fillet,depth;
    internal List<Arc> arcs=new List<Arc>();
    internal List<Window> windows=new List<Window>();
    internal double area,net,width,height,gap=double.MaxValue;
    internal double Left{get{return holes.Min(h=>h.center.x-h.radius_mm);}}
    internal double Bottom{get{return holes.Min(h=>h.center.y-h.radius_mm);}}
    const double tau=2*Math.PI;
    static V Polar(double a){return new V(Math.Cos(a),Math.Sin(a));}
    static double Angle(double a){return (a%tau+tau)%tau;}
    static void Check(bool ok,string msg){if(!ok)throw new ArgumentException(msg);}
    static Site Parse(object obj){
        var h=obj as J;
        Check(h!=null&&h.Count==4&&new[]{"x_mm","y_mm","diameter_mm","rim_mm"}.All(h.ContainsKey),"Each hole needs x_mm, y_mm, diameter_mm and rim_mm");
        return new Site{center=new V(Precise.Read(h,"x",0,-400,400),Precise.Read(h,"y",0,-400,400)),
          diameter_mm=Precise.Read(h,"diameter",0,3,80),rim_mm=Precise.Read(h,"rim",0,2,30)};
    }
    internal Envelope(J a,List<Window> sameWindows=null){
        object val;
        var inputs=a.TryGetValue("holes_mm",out val)?val as object[]:null;
        Check(inputs!=null&&inputs.Length>=2&&inputs.Length<=12,"Provide 2 to 12 mounting holes");
        holes=inputs.Select(Parse).ToArray();
        t=Precise.Read(a,"thickness",6.35,3,12);
        web=Precise.Read(a,"web",6,4,18);
        fillet=Precise.Read(a,"fillet",3,1.5,6);
        depth=Precise.Read(a,"pocket_depth",0,0,t-1.5);
        Check(depth==0||depth>=1,"0 for through or depth >= 1 mm");
        width=holes.Max(h=>h.center.x+h.radius_mm)-Left;
        height=holes.Max(h=>h.center.y+h.radius_mm)-Bottom;
        Outline();
        net=area-holes.Sum(h=>Math.PI*h.diameter_mm*h.diameter_mm/4);
        if(a.ContainsKey("windows")&&(!(a["windows"] is string)||!new[]{"auto","none"}.Contains((string)a["windows"])))throw new ArgumentException("Unknown windows mode");
        if(sameWindows!=null)windows=sameWindows;
        else if(!a.ContainsKey("windows")||(string)a["windows"]=="auto")Lighten();
        else Check(depth==0,"Cannot specify depth with no windows");
        Check(depth==0||windows.Count!=0,"No feasible window for requested depth");
        Check(net>0&&Expected(t)>0,"Nonpositive area");
    }
    internal double Expected(double thickness){
        return net*thickness-windows.Sum(w=>w.area_mm2)*(depth==0?thickness:depth);
    }
    // Sweep the support normal. At each change of the supporting disk we have
    // an exact external tangent, including the case of a non-extreme hole.
    void Outline(){
        var events=new List<double>{0,tau};
        for(int i=0;i<holes.Length;i++)for(int j=0;j<i;j++){
            var a=holes[i];var b=holes[j];V d=b.center-a.center;
            double sep=d.Len()-(a.diameter_mm+b.diameter_mm)/2;
            Check(sep>=Math.Max(a.rim_mm,b.rim_mm)-1e-8,"Insufficient material between holes "+j+" and "+i);
            gap=Math.Min(gap,sep);
            double s=(a.radius_mm-b.radius_mm)/d.Len();
            if(Math.Abs(s)>=1)continue;
            double q=Math.Atan2(d.y,d.x),u=Math.Acos(s);
            events.Add(Angle(q+u));events.Add(Angle(q-u));
        }
        events.Sort();
        for(int k=1;k<events.Count;k++){
            double a=events[k-1],b=events[k];
            if(b-a<1e-10)continue;
            var n=Polar((a+b)/2);
            int j=Enumerable.Range(0,holes.Length).OrderByDescending(i=>holes[i].center.Dot(n)+holes[i].radius_mm).First();
            if(arcs.Count>0&&arcs.Last().hole==j)arcs.Last().sweep_rad+=b-a;
            else arcs.Add(new Arc{angle_rad=a,sweep_rad=b-a,hole=j});
        }
        if(arcs.Count>1&&arcs[0].hole==arcs.Last().hole){
            arcs.Last().sweep_rad+=arcs[0].sweep_rad;arcs.RemoveAt(0);
        }
        Check(arcs.Count>=2,"Use distinct exterior supports");
        foreach(var a in arcs){
            var h=holes[a.hole];double r=h.radius_mm;
            Check(r*a.sweep_rad>=.4,"Near-degenerate external arc at hole "+a.hole);
            a.start=h.center+Polar(a.angle_rad)*r;
            a.end=h.center+Polar(a.angle_rad+a.sweep_rad)*r;
            a.mid=h.center+Polar(a.angle_rad+a.sweep_rad/2)*r;
            area+=(h.center.Cross(a.end-a.start)+r*r*a.sweep_rad)/2;
        }
        for(int i=0;i<arcs.Count;i++){
            V p=arcs[i].end,q=arcs[(i+1)%arcs.Count].start;
            V normal=Polar(arcs[i].angle_rad+arcs[i].sweep_rad);
            Check((q-p).Dot(normal.Left())>.4&&Math.Abs((q-p).Dot(normal))<1e-5,"Invalid tangent");
            area+=p.Cross(q)/2;
        }
    }
    static List<V> Clip(List<V> poly,V o,V n,double offset){
        var result=new List<V>();
        for(int i=0;i<poly.Count;i++){
            var p=poly[i];var q=poly[(i+1)%poly.Count];
            double a=(p-o).Dot(n)-offset,b=(q-o).Dot(n)-offset;
            if(a>=0)result.Add(p);
            if((a>=0)!=(b>=0))result.Add(p+(q-p)*(a/(a-b)));
        }
        return result;
    }
    static bool Separate(V[] a,V[] b){
        for(int i=0;i<3;i++){
            var n=(a[(i+1)%3]-a[i]).Left();
            if(b.All(v=>(v-a[i]).Dot(n)<=1e-7))return true;
        }
        return false;
    }
    Window Candidate(int i,int j,int k){
        var tri=new[]{holes[i].center,holes[j].center,holes[k].center};
        double cross=(tri[1]-tri[0]).Cross(tri[2]-tri[0]);
        if(Math.Abs(cross)<1)return null;
        if(cross<0)Array.Reverse(tri);
        var poly=tri.ToList();
        var centroid=(tri[0]+tri[1]+tri[2])*(1.0/3);
        for(int m=0;m<3;m++){
            var edge=(tri[(m+1)%3]-tri[m]).Unit();
            poly=Clip(poly,tri[m],edge.Left(),web/2);
        }
        foreach(var h in holes){
            var d=centroid-h.center;
            if(d.Len()<h.radius_mm)return null;
            poly=Clip(poly,h.center,d.Unit(),h.radius_mm);
        }
        int count=poly.Count;
        if(count<3)return null;
        var trims=new double[count];double area=0;
        for(int m=0;m<count;m++){
            V p=poly[m],next=poly[(m+1)%count],prev=poly[(m+count-1)%count];
            if((p-next).Len()<.5)return null;
            V u=(p-prev).Unit(),v=(next-p).Unit();
            double turn=Math.Atan2(u.Cross(v),u.Dot(v));
            if(!(turn>.08&&turn<3))return null;
            trims[m]=fillet*Math.Tan(turn/2);
            area+=p.Cross(next)/2-fillet*(trims[m]-fillet*turn/2);
        }
        for(int m=0;m<count;m++){
            int n=(m+1)%count;
            if((poly[n]-poly[m]).Len()-trims[m]-trims[n]<.7)return null;
        }
        if(area<50)return null;
        return new Window{hole_indices=new[]{i,j,k},triangle=tri,corners=poly.ToArray(),area_mm2=area};
    }
    void Lighten(){
        var candidates=new List<Window>();
        for(int i=0;i<holes.Length;i++)for(int j=i+1;j<holes.Length;j++)for(int k=j+1;k<holes.Length;k++){
            var w=Candidate(i,j,k);if(w!=null)candidates.Add(w);
        }
        // A large opening can block several shorter spans. Compare independent
        // non-overlapping selections. This is a heuristic, not a global optimum.
        Func<Window,double> span=z=>Enumerable.Range(0,3).Max(i=>(z.triangle[i]-z.triangle[(i+1)%3]).Len());
        Func<Window,double> ratio=z=>z.area_mm2/Math.Abs((z.triangle[1]-z.triangle[0]).Cross(z.triangle[2]-z.triangle[0]));
        foreach(var order in new[]{candidates.OrderByDescending(v=>v.area_mm2),
              candidates.OrderBy(span).ThenByDescending(ratio),candidates.OrderByDescending(ratio)}){
            var picked=new List<Window>();
            foreach(var w in order){
                if(picked.Any(v=>!Separate(v.triangle,w.triangle)&&!Separate(w.triangle,v.triangle)))continue;
                picked.Add(w);
                if(picked.Count==6)break;
            }
            if(picked.Sum(w=>w.area_mm2)>windows.Sum(w=>w.area_mm2))windows=picked;
        }
    }
    internal object Summary(){
        return new{profile="envelope_plate",holes,arcs,windows,thickness_mm=t,web_mm=web,fillet_mm=fillet,pocket_depth_mm=depth,
          width_mm=width,height_mm=height,left_mm=Left,bottom_mm=Bottom,outer_area_mm2=area,minimum_hole_gap_mm=gap,
          solid_before_relief_mm3=net*t,expected_volume_mm3=Expected(t),saved_percent=100*(1-Expected(t)/(net*t))};
    }
}
