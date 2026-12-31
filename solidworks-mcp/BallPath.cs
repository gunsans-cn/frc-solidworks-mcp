using System;
using System.Collections;
using System.Collections.Generic;
using J = System.Collections.Generic.Dictionary<string,object>;

// Synchronised samples. Between frames each centre follows a straight segment.
internal static class BallPath {
    internal static IList List(object value,int min,int max,string label) {
        var list=value as IList;
        if(list==null||list.Count<min||list.Count>max)throw new ArgumentException(label+" count must be "+min+".."+max);
        return list;
    }
    internal static double Number(object v,double lo,double hi) {
        if(!(v is int||v is long||v is decimal||v is double))throw new ArgumentException("Expected numeric millimetres");
        double x=Convert.ToDouble(v);
        if(!(x>=lo&&x<=hi))throw new ArgumentException("Value outside permitted mm range");
        return x;
    }
    static double[] At(double[] a,double[] b,int i,double t) {
        var p=new double[3];
        for(int k=0;k<3;k++)p[k]=a[3*i+k]+t*(b[3*i+k]-a[3*i+k]);
        return p;
    }
    internal static object Check(J input) {
        var ds=List(input["diameters_mm"],2,24,"Ball");
        var frames=List(input["frames_mm"],1,256,"Frame");
        double gap=input.ContainsKey("clearance_mm")?Number(input["clearance_mm"],0,1000):0;
        var d=new double[ds.Count];
        for(int i=0;i<d.Length;i++)d[i]=Number(ds[i],1,1000);
        var p=new double[frames.Count][];
        for(int f=0;f<p.Length;f++){
            var coords=List(frames[f],3*d.Length,3*d.Length,"XYZ values per frame");
            p[f]=new double[coords.Count];
            for(int k=0;k<coords.Count;k++)p[f][k]=Number(coords[k],-100000,100000);
        }
        var pairs=new List<object>();
        int overlaps=0,below=0;
        for(int i=0;i<d.Length;i++)for(int j=i+1;j<d.Length;j++){
            double best=double.PositiveInfinity,t=0;
            int start=0;
            for(int f=0;f<Math.Max(1,p.Length-1);f++){
                double[] a=p[f],b=p[Math.Min(f+1,p.Length-1)];
                double dot=0,speed2=0;
                for(int k=0;k<3;k++){
                    double r=a[3*i+k]-a[3*j+k],v=b[3*i+k]-b[3*j+k]-r;
                    dot+=r*v; speed2+=v*v;
                }
                double u=speed2==0?0:Math.Max(0,Math.Min(1,-dot/speed2)),dist2=0;
                for(int k=0;k<3;k++){
                    double r=(1-u)*(a[3*i+k]-a[3*j+k])+u*(b[3*i+k]-b[3*j+k]);
                    dist2+=r*r;
                }
                if(dist2<best){best=dist2;t=u;start=f;}
            }
            double distance=Math.Sqrt(best),margin=distance-(d[i]+d[j])/2;
            if(margin < -1e-8)overlaps++;
            if(margin < gap-1e-8)below++;
            var end=Math.Min(start+1,p.Length-1);
            pairs.Add(new {balls=new[]{i,j},frame_from=start,frame_to=end,fraction=t,
                centers_mm=new[]{At(p[start],p[end],i,t),At(p[start],p[end],j,t)},
                distance_mm=distance,surface_gap_mm=margin,below_target=margin<gap-1e-8});
        }
        return new {scope="Ball pairs only. Rigid spheres, synchronized linear segments, zero-based indices. No walls, compression or capacity validation.",
            frames=p.Length,balls=d.Length,clearance_mm=gap,tolerance_mm=1e-8,overlapping_pairs=overlaps,below_target_pairs=below,pairs};
    }
}
