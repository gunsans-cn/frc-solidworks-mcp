using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;

internal sealed partial class Builder {
    // X length, Y up, Z roller axis. Units mm. Model a layout, not purchased hardware.
    internal void FrameParts(double pitch,double span,List<string> files,List<string> tests,Action<string,double,double,double> make){
        Action<string,double,double,double,double> stock=(name,w,h,d,t)=>{
            Stock(name,w,h,d,t);
            var path=Save(name);files.Add(path);Reopen(path);
            CheckVolume((w*h-(t>0?(w-2*t)*(h-2*t):0))*d);
            tests.Add(name+": fully defined profile, reopened, section volume");
        };
        stock("Rail",25.4,50.8,pitch+500,1.5875);
        stock("Crossbar",25.4,50.8,span-9.05,1.5875);
        stock("Deck",300,3.175,span+41.75,0);
        stock("BatteryEnvelope",181.102,166.878,75.946,0);
        stock("ControlEnvelope",200,40,125,0);
        make("Wheel",101.6,38.1,12.7);
        make("Spindle",12.7,50,0);
        make("DriveEnvelope",42,95,0);
    }
    void Chassis(double pitch,double span){
        Place("Rail",-160,-80.8,15.875,true,true);
        Place("Rail",-160,-80.8,span+32.225,true,true);
        foreach(double x in new[]{-160.0,pitch+314.6})Place("Crossbar",x,-80.8,15.875,true);
        Place("Deck",pitch+40,-30,-9.525,true);
        Place("BatteryEnvelope",pitch+90,-26.825,25,true);
        Place("ControlEnvelope",pitch+90,-26.825,span-125,true);
        foreach(double z in new[]{15.875,span+6.825-95})Place("DriveEnvelope",pitch+250,-55.4,z,true);
        foreach(double x in new[]{-80.0,pitch+250})
            foreach(double z in new[]{-59.525,span+32.225}){
                var axle=Place("Spindle",x,-55.4,z,true);
                var wheel=Place("Wheel",x,-55.4,z+5.95,false);
                Mate(Face(axle,true,12.7),Face(wheel,true,12.7),true,0,false);
                Mate(Face(axle,false,0),Face(wheel,false,0),false,5.95,false);
                Require(doc.EditRebuild3(),"Wheel rebuild failed");
                CheckPosition(wheel,x,-55.4,z+5.95);
            }
    }
    void VerifyChassis(IComponent2[] list,double pitch,double span){
        Func<string,IComponent2[]> parts=n=>list.Where(c=>Path.GetFileNameWithoutExtension(c.GetPathName())==n).ToArray();
        Require(parts("Rail").Length==2&&parts("Crossbar").Length==2&&parts("Wheel").Length==4&&parts("DriveEnvelope").Length==2,"Missing frame components");
        CheckPosition(parts("BatteryEnvelope").Single(),pitch+90,-26.825,25);
        CheckPosition(parts("ControlEnvelope").Single(),pitch+90,-26.825,span-125);
        foreach(var rail in parts("Rail")){
            var t=Pose(rail);
            Require(Math.Abs(t[6]-1)<1e-7&&Math.Abs(t[10]+.0808)<1e-7,"Rail orientation");
        }
        foreach(double x in new[]{-80.0,pitch+250})
            foreach(double z in new[]{-59.525,span+32.225}){
                var wheel=parts("Wheel").Single(c=>Math.Abs(Pose(c)[9]*1000-x)+Math.Abs(Pose(c)[11]*1000-z-5.95)<.001);
                Require(!wheel.IsFixed(),"Wheel locked");
                foreach(double angle in new[]{.25,0}){
                    Require(wheel.SetTransformAndSolve2(Transform(x,-55.4,z+5.95,angle))&&doc.EditRebuild3(),"Wheel rotation failed");
                    CheckPosition(wheel,x,-55.4,z+5.95);
                    var t=Pose(wheel);
                    Require(Math.Abs(t[1]-Math.Sin(angle))+Math.Abs(t[0]-Math.Cos(angle))<1e-5,"Wheel cannot rotate");
                }
            }
    }
}
