using System;
using System.Linq;
using SolidWorks.Interop.sldworks;
internal sealed partial class Builder {
    // Front plane is Z=0. The spigot projects towards the viewer at this face.
    void Shoulder(double boss,double rise){
        BeginCut();var a=sk.CreateCircleByRadius(0,0,0,boss/2000);
        var b=sk.CreateCircleByRadius(0,0,0,.035);
        sk.AddToDB=false;
        Relation("sgFIXED",Center(a));Relation("sgCONCENTRIC",a,b);
        WithDims(()=>{
            Dim("Pilot",boss/1000,.015,.015,'D',a);
            Dim("ClearBlank",.07,.032,.032,'D',b);
        });
        Cut("Shoulder",rise);
    }
    void KeyHex(double flat){
        BeginCut();var p=Datum();sk.AddToDB=false;Relation("sgFIXED",p);
        double r=flat/Math.Sqrt(3.0),h=flat/2;
        Polygon(new[]{XY(r,0),XY(r/2,h),XY(-r/2,h),XY(-r,0),XY(-r/2,-h),XY(r/2,-h)},p,"H");
        Cut("HexDrive",0);
        const string suffix="@SK_HexDrive";
        string half=Ref("YH2"+suffix);
        Link("XH1"+suffix,half+" * 1.15470053837925");
        Link("XH4"+suffix,Ref("XH1"+suffix));
        foreach(int i in new[]{2,3,5,6}){
            Link("XH"+i+suffix,Ref("XH1"+suffix)+" / 2");
            if(i!=2)Link("YH"+i+suffix,half);
        }
        Health("Hex drive equations");
    }
    void BoltPattern(string name,double pcd,double diameter,double depth){
        BeginCut();var p=Datum();
        double r=pcd/2,h=r*Math.Sqrt(3)/2;
        var points=new[]{XY(r,0),XY(r/2,h),XY(-r/2,h),XY(-r,0),XY(-r/2,-h),XY(r/2,-h)};
        var circles=points.Select(v=>(object)sk.CreateCircleByRadius(v[0]/1000,v[1]/1000,0,diameter/2000)).ToArray();
        sk.AddToDB=false;Relation("sgFIXED",p);
        WithDims(()=>{
            for(int i=0;i<6;i++){
                Locate(p,Center(circles[i]),points[i][0],points[i][1],"B"+(i+1));
                if(i==0)Dim("Diameter",diameter/1000,.028,.009,'D',circles[i]);
                else Relation("sgSAMELENGTH",circles[0],circles[i]);
            }
        });
        Cut(name,depth);
        string suffix="@SK_"+name,radius=Ref("XB1"+suffix);
        if(depth>0)Link("XB1"+suffix,Ref("XB1@SK_BoltCircle"));
        Link("XB4"+suffix,radius);
        foreach(int i in new[]{2,3,5,6}){
            Link("XB"+i+suffix,radius+" / 2");
            Link("YB"+i+suffix,radius+" * 0.866025403784439");
        }
        Health(name+" equations");
    }
    internal void FineHub(double flat,double pcd,double boss,double height,double flange,double sink,double od){
        Round("FlangeBlank",od/1000,(height+flange)/1000);
        Shoulder(boss,height);
        KeyHex(flat);
        BoltPattern("BoltCircle",pcd,5.2,0);
        BoltPattern("BoltSeats",pcd,9.5,height+sink);
        Link("D1@BoltSeats",Ref("D1@Shoulder")+" + "+N(sink)+"mm");
        BreakEdges("FlangeChamfer",od,.5,2,(x,y,z)=>Near(x,0)&&Near(y,0));
        BreakEdges("PilotChamfer",boss,.4,1,(x,y,z)=>Near(z,0));
        doc.ViewZoomtofit2();
    }
}
