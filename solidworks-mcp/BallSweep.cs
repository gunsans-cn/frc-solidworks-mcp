using System;
using System.Collections;
using J = System.Collections.Generic.Dictionary<string,object>;

// Minimum distance from a piecewise linear center path to one fixed triangle soup.
// Geometry in mm. Test all edge features, plus the face wherever the orthogonal
// projection of the segment lies inside the triangle (clip against 3 half planes).
internal sealed class BallSweep {
    struct V {
        public double x,y,z;
        public V(double x,double y,double z){this.x=x;this.y=y;this.z=z;}
        public static V operator +(V a,V b){return new V(a.x+b.x,a.y+b.y,a.z+b.z);}
        public static V operator -(V a,V b){return new V(a.x-b.x,a.y-b.y,a.z-b.z);}
        public static V operator *(V a,double b){return new V(a.x*b,a.y*b,a.z*b);}
        public double Dot(V b){return x*b.x+y*b.y+z*b.z;}
        public V Cross(V b){return new V(y*b.z-z*b.y,z*b.x-x*b.z,x*b.y-y*b.x);}
        public double Sq{get{return Dot(this);}}
        public double[] XYZ(){return new[]{x,y,z};}
    }
    double best=double.PositiveInfinity, fraction;
    int seg,tri,segment,triangle;
    V center,witness,start,move;
    void Consider(double t,V pt){
        V c=start+move*t;
        double d=(c-pt).Sq;
        if(d>=best)return;
        best=d;fraction=t;center=c;witness=pt;seg=segment;tri=triangle;
    }
    static double Clamp(double t){return Math.Max(0,Math.Min(1,t));}
    void Edge(V a,V b){
        V u=b-a,r=start-a;
        double uu=u.Sq,vv=move.Sq;
        Consider(vv==0?0:Clamp(-r.Dot(move)/vv),a);
        Consider(vv==0?0:Clamp((b-start).Dot(move)/vv),b);
        if(uu==0)return;
        Consider(0,a+u*Clamp(r.Dot(u)/uu));
        Consider(1,a+u*Clamp((r+move).Dot(u)/uu));
        // For two nonparallel supporting lines the interior extremum is unique.
        V n=move.Cross(u);
        if(n.Sq==0)return;
        double t=u.Cross(r).Dot(n)/n.Sq,s=move.Cross(r).Dot(n)/n.Sq;
        if(t>=0&&t<=1&&s>=0&&s<=1)Consider(t,a+u*s);
    }
    bool Clip(V a,V b,V normal,ref double lo,ref double hi){
        V inward=normal.Cross(b-a);
        double at=inward.Dot(start-a),rate=inward.Dot(move);
        if(rate==0)return at>=0;
        if(rate>0)lo=Math.Max(lo,-at/rate);
        else hi=Math.Min(hi,-at/rate);
        return lo<=hi;
    }
    void Face(V a,V b,V c){
        Edge(a,b);Edge(b,c);Edge(c,a);
        V n=(b-a).Cross(c-a);
        if(n.Sq==0)return;
        double lo=0,hi=1;
        if(!Clip(a,b,n,ref lo,ref hi)||!Clip(b,c,n,ref lo,ref hi)||!Clip(c,a,n,ref lo,ref hi))return;
        double rate=n.Dot(move);
        double t=rate==0?lo:Math.Max(lo,Math.Min(hi,n.Dot(a-start)/rate));
        V p=start+move*t;
        Consider(t,p-n*(n.Dot(p-a)/n.Sq));
    }
    static V Read(IList row,int j){
        return new V(BallPath.Number(row[j],-100000,100000),BallPath.Number(row[j+1],-100000,100000),BallPath.Number(row[j+2],-100000,100000));
    }
    internal object Check(J input){
        double radius=BallPath.Number(input["diameter_mm"],1,1000)*0.5;
        var pts=BallPath.List(input["centers_mm"],1,256,"Center");
        var faces=BallPath.List(input["triangles_mm"],1,10000,"Triangle");
        int count=Math.Max(1,pts.Count-1);
        if(count*faces.Count>500000)throw new ArgumentException("Split the mesh or path into batches of at most 500000 segment-triangle pairs");
        var p=new V[pts.Count];
        for(int i=0;i<p.Length;i++)p[i]=Read(BallPath.List(pts[i],3,3,"XYZ"),0);
        int degenerate=0;
        for(triangle=0;triangle<faces.Count;triangle++){
            var row=BallPath.List(faces[triangle],9,9,"Triangle coordinates");
            V a=Read(row,0),b=Read(row,3),c=Read(row,6);
            if((b-a).Cross(c-a).Sq==0)degenerate++;
            for(segment=0;segment<count;segment++){
                start=p[segment];move=p[Math.Min(segment+1,p.Length-1)]-start;
                Face(a,b,c);
            }
        }
        double gap=Math.Sqrt(best)-radius;
        return new {scope="Rigid sphere vs supplied static surface only. No solid containment, deformation or curved path guarantee. Zero-based indices.",
            triangles=faces.Count,degenerate_triangles=degenerate,frames=p.Length,segment_triangle_checks=count*faces.Count,
            frame_from=seg,frame_to=Math.Min(seg+1,p.Length-1),fraction,triangle_index=tri,
            center_mm=center.XYZ(),surface_point_mm=witness.XYZ(),surface_gap_mm=gap,overlap=gap < -1e-8,tolerance_mm=1e-8};
    }
}
