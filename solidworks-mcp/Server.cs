using System;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Threading;
using System.Globalization;
using J = System.Collections.Generic.Dictionary<string,object>;

internal static class Server {
    const string Version="1.20.0";
    static JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=16000000,RecursionLimit=40};
    static readonly Dictionary<string,J> catalog=new Dictionary<string,J>();
    static object S(string description) { return new { type="string",minLength=1,maxLength=512,description }; }
    static void Tool(string name,string description,bool read,J properties,params string[] required) {
        catalog.Add(name,new J {
            {"name",name},{"description",description},
            {"inputSchema",new {type="object",properties,required,additionalProperties=false}},
            {"annotations",new {readOnlyHint=read,destructiveHint=!read,openWorldHint=false,idempotentHint=read}}
        });
    }
    static void Define() {
        var axisCoord=new {type="number",minimum=-100000,maximum=100000};
        var meshTolerance=new {type="number",minimum=0,maximum=5};
        var overlap=new {type="number",minimum=.001,maximum=100};
        Tool("sw_frc_spur_select","Rank historical VEXpro 20 DP gear pairs for a repeated reduction stage. Specify whole-train target ratio, per-stage center distance and tooth face midplane offset. Assumes hex downstream of a Falcon adapter. Adapter stack is required hex engagement including gear and driven accessories, window is available overall adapter length. Does not verify stock or load capacity.",true,
            new J{{"shaft_profile",new{type="string",@enum=new[]{"hex","rounded_hex","round","unknown","falcon_spline"}}},
                {"shaft_nominal_mm",new{type="number",minimum=.1,maximum=100}},
                {"adapter_window_mm",new{type="number",minimum=0,maximum=500}},{"adapter_stack_mm",new{type="number",minimum=0,maximum=500}},
                {"driver_material",new{type="string",@enum=new[]{"steel","aluminum","any"}}},
                {"stage_count",new{type="integer",minimum=1,maximum=5}},{"target_ratio",new{type="number",minimum=1,maximum=3000}},
                {"ratio_error_pct",new{type="number",minimum=0,maximum=100}},{"center_mm",new{type="number",minimum=1,maximum=2000}},
                {"center_tolerance_mm",meshTolerance},{"max_od_mm",new{type="number",minimum=1,maximum=500}},
                {"face_offset_mm",new{type="number",minimum=-500,maximum=500}},{"min_overlap_mm",overlap}},
            "shaft_profile","driver_material","stage_count","target_ratio","ratio_error_pct","center_mm","center_tolerance_mm","max_od_mm","face_offset_mm","min_overlap_mm");
        Tool("sw_frc_spur_audit","Check 1-5 successive parallel-axis spur stages. Supply alternating driver/driven pairs. U,V are shaft centers in one transverse plane, axial is the tooth midplane along the common axis. Optional body width assumes a symmetric hub. Input coordinates are an independent motor/shaft datum. Millimeters.",true,
            new J{{"input_u_mm",axisCoord},{"input_v_mm",axisCoord},{"center_tolerance_mm",meshTolerance},
                {"coax_tolerance_mm",meshTolerance},{"min_overlap_mm",overlap},
                {"placements",new{type="array",minItems=2,maxItems=10,items=new{type="object",additionalProperties=false,
                    properties=new J{{"sku",S("VEXpro historical SKU")},{"u_mm",axisCoord},{"v_mm",axisCoord},{"axial_mm",axisCoord},{"body_width_mm",new{type="number",minimum=.001,maximum=500}}},
                    required=new[]{"sku","u_mm","v_mm","axial_mm"}}}}},
            "input_u_mm","input_v_mm","center_tolerance_mm","coax_tolerance_mm","min_overlap_mm","placements");
        Tool("sw_frc_ball_surface_check","Sweep one FRC ball along XYZ centers against one fixed mesh in mm. Triangles are flat [ax,ay,az,bx,by,bz,cx,cy,cz] rows. Max 500000 segment-triangle pairs. Returns minimum gap and witness. No CAD changes.",true,
            new J{{"diameter_mm",new{type="number",minimum=1,maximum=1000}},
            {"centers_mm",new{type="array",minItems=1,maxItems=256,items=new{type="array",minItems=3,maxItems=3,items=new{type="number",minimum=-100000,maximum=100000}}}},
            {"triangles_mm",new{type="array",minItems=1,maxItems=10000,items=new{type="array",minItems=9,maxItems=9,items=new{type="number",minimum=-100000,maximum=100000}}}}},"diameter_mm","centers_mm","triangles_mm");
        Tool("sw_frc_ball_path_check","Screen FRC ball pairs at and between synchronized frames. Each row contains x0,y0,z0,x1,y1,z1,... in mm with fixed ball order. One row for a static pose. Linear motion only. Optional minimum surface clearance defaults to zero.",true,
            new J{{"diameters_mm",new{type="array",minItems=2,maxItems=24,items=new{type="number",minimum=1,maximum=1000}}},
            {"frames_mm",new{type="array",minItems=1,maxItems=256,items=new{type="array",minItems=6,maxItems=72,items=new{type="number",minimum=-100000,maximum=100000}}}},
            {"clearance_mm",new{type="number",minimum=0,maximum=1000}}},"diameters_mm","frames_mm");
        Tool("sw_frc_transmission_plan","Plan a NEW 20-component FRC roller station with 1:1 shaft synchronization, 24T pulley and 70T belt envelopes. Shaft extension applies to one end only. No existing assembly edits.",true,
          new J{{"extension_mm",new{type="number",minimum=10,maximum=20}},{"inner_radius_mm",new{type="number",minimum=108,maximum=114}}});
        Tool("sw_frc_belt_select","Screen real FRC HTD 5 mm belts and 1/2 hex pulleys. Open drive. Travel is symmetric ±mm, ends measured beyond bearing faces. Flange space is maximum diameter. Separate shaft screens only, not a purchase authorization.",true,
          new J{{"driver_teeth",new{type="integer",minimum=1,maximum=500}},{"driven_teeth",new{type="integer",minimum=1,maximum=500}},
            {"shaft_profile",new{type="string",@enum=new[]{"hex","rounded_hex","round"}}},
            {"shaft_nominal_mm",new{type="number",minimum=1,maximum=100}},{"belt_width_mm",new{type="number",minimum=1,maximum=100}},
            {"center_mm",new{type="number",minimum=.1,maximum=2000}},{"center_travel_mm",new{type="number",minimum=0,maximum=2000}},
            {"driver_end_mm",new{type="number",minimum=0,maximum=1000}},{"driven_end_mm",new{type="number",minimum=0,maximum=1000}},
            {"spacer_mm",new{type="number",minimum=0,maximum=500}},{"retainer_mm",new{type="number",minimum=0,maximum=500}},
            {"flange_space_mm",new{type="number",minimum=1,maximum=1000}}},
            "driver_teeth","driven_teeth","shaft_profile","shaft_nominal_mm","belt_width_mm","center_mm");
        Tool("sw_frc_integrated_plan","Plan a NEW 60-instance FRC vehicle with synchronized dual rollers, dual-axis pivot and four review drawings. Driver tested within chassis. Full vehicle uses rigid chassis. No existing edits. Allow up to 15 minutes.",true,
          new J{{"extension_mm",new{type="number",minimum=10,maximum=20}},{"inner_radius_mm",new{type="number",minimum=108,maximum=114}},{"standoff_mm",new{type="number",minimum=102,maximum=155}},{"mast_y_mm",new{type="number",minimum=105,maximum=155}}});
        Tool("sw_frc_drawing_plan","Plan a NEW guarded FRC vehicle with native A3 SLDDRW and PDF for the side panel, pivot pad and hood. Checks attached dimensions on reopen, edit and restore. No external paths or production release. Allow several minutes.",true,
          new J{{"inner_radius_mm",new{type="number",minimum=108,maximum=114}},{"standoff_mm",new{type="number",minimum=102,maximum=155}},{"mast_y_mm",new{type="number",minimum=105,maximum=155}}});
        Tool("sw_frc_guard_plan","Plan a 53-part FRC demonstrator. Lightweight side panels, cylindrical guide and blind grooves, four simplified REV bearing envelopes, roller drive and sensor sweep. New sample only. Requires several minutes.",true,
          new J{{"inner_radius_mm",new{type="number",minimum=108,maximum=114}},{"standoff_mm",new{type="number",minimum=102,maximum=155}},{"mast_y_mm",new{type="number",minimum=105,maximum=155}}});
        Tool("sw_frc_vehicle_plan","Plan a 50-instance FRC chassis and pivot sweep. Two-stage path, intermediate mast collision control, continuous conservative arm bounds and 21 CAD poses after relocation. Several minutes to build.",true,
          new J{{"standoff_mm",new{type="number",minimum=102,maximum=155}},{"mast_y_mm",new{type="number",minimum=105,maximum=155}}});
        Tool("sw_frc_mk5n_plan","Plan an FRC frame for two SDS MK5n A and two B references. Report local revision status. Build requires the specified Parasolid files. No motors, encoder or physical validation.",true,
            new J{{"length_mm",new{type="number",minimum=560,maximum=840}},{"width_mm",new{type="number",minimum=560,maximum=840}}});
        Tool("sw_frc_perimeter_plan","Plan a fixed FRC swerve chassis frame with drilled hollow rails, crossmember, gussets and sleeves. Does not include modules or fasteners.",true,
            new J{{"length_mm",new{type="number",minimum=560,maximum=840}},{"width_mm",new{type="number",minimum=560,maximum=840}}});
        Tool("sw_frc_compound_plan","Plan an FRC 4:1 two-stage gear train with a common intermediate shaft, 20 DP and two identical external pairs. Study only.",true,
            new J{{"pinion_teeth",new{type="integer",@enum=new[]{20,24,26}}},{"backlash_mm",new{type="number",minimum=.08,maximum=.20}}});
        Tool("sw_frc_lift_plan","Plan a NEW dual-column FRC telescoping lift with equal relative stage travel. Fixed 1:2 displacement ratio to ground. Kinematic study only.",true,
            new J{{"rail_spacing_mm",new{type="number",minimum=260,maximum=520}},{"stage_travel_mm",new{type="number",minimum=160,maximum=360}}});
        Tool("sw_frc_pivot_plan","Plan an FRC sensor yaw and tilt bracket. Two moving assemblies with physical stop geometry. Build checks 20 poses and 4 intentional overruns. No actuation or continuous collision analysis.",true,
          new J{{"arm_length_mm",new{type="number",minimum=132,maximum=165}}});
        Tool("sw_frc_bearing_select","Screen FRC bearings offline. All dimensions in mm, shaft nominal is diameter or hex across flats. Use 12.7 for 1/2 rounded hex, 4.826 for #10. Outer space is available diameter including flange. Missing geometry stays in review. Does not order.",true,
          new J{{"shaft_profile",new{type="string",@enum=BearingSelection.Profiles}},
                {"shaft_nominal_mm",new{type="number",minimum=.01,maximum=500}},
                {"seat_od_mm",new{type="number",minimum=.01,maximum=500}},
                {"axial_space_mm",new{type="number",minimum=.01,maximum=500}},
                {"outer_space_mm",new{type="number",minimum=.01,maximum=500}},
                {"quantity",new{type="integer",minimum=1,maximum=100000}}},"shaft_profile","shaft_nominal_mm","seat_od_mm");
        Tool("sw_frc_fuel_plan","Plan a nested 2026 FRC foam FUEL module, mm. Opposed wheels and feed stage, simplified drive. Static CAD and rotation checks only. Building creates a new assembly with all parts and can take several minutes.",true,
          new J{{"inside_width_mm",new{type="number",minimum=178,maximum=220}},{"compression_mm",new{type="number",minimum=4,maximum=10}}});
        Tool("sw_frc_envelope_plan","Compute a convex tangent plate around 2-12 circular hole keep-outs in mm. Enter centers in the same frame, bore diameter and radial material per hole. Optional automatic rounded windows between holes. Zero depth means through. Indices start at zero. Review all interfaces before sw_frc_build.",true,
          new J{{"holes_mm",new{type="array",minItems=2,maxItems=12,items=new{type="object",additionalProperties=false,
              required=new[]{"x_mm","y_mm","diameter_mm","rim_mm"},properties=new{
                x_mm=new{type="number",minimum=-400,maximum=400},y_mm=new{type="number",minimum=-400,maximum=400},
                diameter_mm=new{type="number",minimum=3,maximum=80},rim_mm=new{type="number",minimum=2,maximum=30}}}}},
            {"thickness_mm",new{type="number",minimum=3,maximum=12}},
            {"web_mm",new{type="number",minimum=4,maximum=18}},
            {"fillet_mm",new{type="number",minimum=1.5,maximum=6}},
            {"pocket_depth_mm",new{type="number",minimum=0,maximum=10.5}},
            {"windows",new{type="string",@enum=new[]{"auto","none"}}}},"holes_mm");
        Tool("sw_frc_corner_plan","Plan an independent FRC corner plate study in mm, with a tangent opening, concentric reliefs, five counterbores and six pockets. Not an OEM replacement. Use sw_frc_build to make a new part.",true,
          new J{{"leg_mm",new{type="number",minimum=158.75,maximum=190.5}},
            {"thickness_mm",new{type="number",minimum=6.35,maximum=10}},
            {"clearance_radius_mm",new{type="number",minimum=59.2,maximum=60}},
            {"radial_wall_mm",new{type="number",minimum=3.5,maximum=4.2}},
            {"pocket_depth_mm",new{type="number",minimum=2,maximum=8.5}}});
        Tool("sw_frc_detail_plan","Plan a machined FRC part, mm. rib_plate has two bearing bores, front spotfaces and two diagonal-web reliefs. pocket_depth_mm=0 cuts through. hex_hub has a stepped pilot, internal hex and six counterbored holes. thickness_mm sets plate thickness or hub flange thickness. Omit irrelevant fields. Returns dimensions and a build token, no CAD changes.",true,
          new J{{"profile",new{type="string",@enum=new[]{"rib_plate","hex_hub"}}},
            {"thickness_mm",new{type="number",minimum=5,maximum=12}},
            {"seat_depth_mm",new{type="number",minimum=1,maximum=10}},
            {"pitch_mm",new{type="number",minimum=100,maximum=240}},
            {"bore_mm",new{type="number",minimum=20,maximum=30}},
            {"outer_radius_mm",new{type="number",minimum=3,maximum=10}},
            {"web_mm",new{type="number",minimum=7,maximum=14}},
            {"window_radius_mm",new{type="number",minimum=3,maximum=6}},
            {"pocket_depth_mm",new{type="number",minimum=0,maximum=10.5}},
            {"hex_af_mm",new{type="number",minimum=9.5,maximum=16}},
            {"bolt_circle_mm",new{type="number",minimum=44,maximum=49}},
            {"flange_od_mm",new{type="number",minimum=62,maximum=68}},
            {"pilot_mm",new{type="number",minimum=23,maximum=29}},
            {"rise_mm",new{type="number",minimum=4,maximum=22}}},"profile");
        Tool("sw_frc_compare","Rank robot template shaft spacing options by minimum frame length for two identical open timing pulleys. Assumes no idler and ideal pitch lines. Check physical clearance and take-up separately.",true,
            new J{{"belt_pitch_mm",new{type="number",minimum=1,maximum=20}},{"pulley_teeth",new{type="integer",minimum=5,maximum=300}},
            {"belt_teeth",new{type="array",items=new{type="integer",minimum=5,maximum=2000},minItems=1,maxItems=64}},
            {"roller_od_mm",new{type="number",minimum=20,maximum=56}},{"gap_min_mm",new{type="number",minimum=0,maximum=230}},
            {"gap_max_mm",new{type="number",minimum=0,maximum=230}}},"belt_pitch_mm","pulley_teeth","belt_teeth","roller_od_mm","gap_min_mm","gap_max_mm");
        Tool("sw_frc_plan","Plan a new FRC sideplate or twin roller module or robot concept (span 300..600, pitch 40..250, roller OD 20..56). Units mm. span_mm is the roller body length. For plate only, span and roller OD are ignored. Inspect clearances before building.",true,
          new J{{"model",new{type="string",@enum=new[]{"plate","twin_roller","robot"}}},{"pitch_mm",new{type="number",minimum=40,maximum=500}},{"span_mm",new{type="number",minimum=50,maximum=900}},{"roller_od_mm",new{type="number",minimum=20,maximum=200}}},"model","pitch_mm","span_mm","roller_od_mm");
        Tool("sw_frc_build","Create user-requested NEW FRC native files only. Starts a separate hidden SOLIDWORKS 2026 process. Builds, saves to a new directory, reopens and measures the generated model. Does not change existing projects. Allow several minutes.",false,new J{{"token",S("Single-use token from sw_frc_plan, sw_frc_detail_plan, sw_frc_corner_plan, sw_frc_envelope_plan, sw_frc_fuel_plan, sw_frc_mk5n_plan, sw_frc_perimeter_plan, sw_frc_compound_plan, sw_frc_lift_plan, sw_frc_pivot_plan, sw_frc_transmission_plan, sw_frc_integrated_plan, sw_frc_drawing_plan, sw_frc_guard_plan or sw_frc_vehicle_plan")}},"token");
        Tool("sw_status","Attach to a running local SOLIDWORKS instance only. Inspect active document, configuration, revision, selection and edit state. Does not launch SOLIDWORKS.",true,new J());
        Tool("sw_view","Return a PNG of the current active SOLIDWORKS model viewport, not the desktop. No camera changes. Use only for the user's requested model review.",true,new J());
        Tool("sw_watch","Wait up to 15 seconds for a document, configuration or model revision change. Pass the previous revision string. Does not monitor the screen or run continuously.",true,
          new J{{"revision",S("revision from sw_status")},{"seconds",new { type="integer",minimum=1,maximum=15}}},"revision");
        foreach(string type in new[]{"features","dimensions","components","sketches"}) {
            string desc=type=="sketches"?"Inspect 2D and 3D sketch constraint status without entering sketch edit mode. Unknown is inconclusive.":type=="features"?"Inspect feature names, type and rebuild errors including nested sketches.":type=="dimensions"?"Inspect model dimensions in mm or degrees by feature or dimension name. Only part driving dimensions can be edited.":"Inspect component names, referenced configurations and suppression in the active assembly.";
            Tool("sw_"+type,desc+" Optional substring filter and zero-based offset into matching rows.",true,new J{
                {"filter",S("Case insensitive substring")},{"offset",new {type="integer",minimum=0,maximum=100000}},{"limit",new {type="integer",minimum=1,maximum=100}}});
        }
        Tool("sw_plan_dimension","Read and validate a single driving dimension in the active part. Use exact name and revision from sw_dimensions. No model changes. A plan expires in 5 minutes and supersedes any previous plan.",true,
          new J{{"revision",S("revision from sw_dimensions")},{"name",S("Exact dimension e.g. D1@Sketch1")},{"unit",new {type="string",@enum=new[]{"mm","deg"}}},{"value",new {type="number",exclusiveMinimum=0}}},"revision","name","unit","value");
        Tool("sw_apply_dimension","Apply a previously planned change to the active PART in the current configuration only, then rebuild and verify. Requires a user-requested edit. Never saves. May affect dependent geometry.",false,
          new J{{"token",S("Single-use token from sw_plan_dimension")}},"token");
        Tool("sw_restore_dimension","Restore the last MCP dimension value in this session only if the part, configuration and revision have not changed. Rebuilds without saving. Not a full CAD undo.",false,
          new J{{"token",S("restore_token from sw_apply_dimension")}},"token");
    }
    static int Integer(J a,string k,int fallback,int min,int max) {
        if(!a.ContainsKey(k))return fallback;
        if(!(a[k] is int)||(int)a[k]<min||(int)a[k]>max)throw new ArgumentException("Invalid "+k);
        return (int)a[k];
    }
    static object Text(object data) { return new {type="text",text=json.Serialize(data)}; }
    static object Call(J p) {
        string name=(string)p["name"];
        if(!catalog.ContainsKey(name))throw new ArgumentException("Unknown tool");
        var a=p.ContainsKey("arguments")?(J)p["arguments"]:new J();
        dynamic schema=catalog[name]["inputSchema"];
        if(a==null || a.Keys.Except(((J)schema.properties).Keys).Any() || ((string[])schema.required).Except(a.Keys).Any())throw new ArgumentException("Invalid argument names");
        foreach(var k in a.Keys)if(!(name=="sw_frc_spur_audit"&&k=="placements")&&!(name=="sw_frc_spur_select"&&(k=="stage_count"||k=="target_ratio"||k=="ratio_error_pct"))&&!k.EndsWith("_mm")&&!k.EndsWith("_teeth")&&k!="value"&&k!="limit"&&k!="offset"&&k!="seconds"&&k!="quantity"&&(!(a[k] is string)||String.IsNullOrWhiteSpace((string)a[k])||((string)a[k]).Length>512))throw new ArgumentException("Invalid "+k);
        int limit=Integer(a,"limit",40,1,100),offset=Integer(a,"offset",0,0,100000);
        string filter=a.ContainsKey("filter")?(string)a["filter"]:"";
        var content=new List<object>();
        if(name=="sw_frc_spur_select")content.Add(Text(Spur.Select(a)));
        else if(name=="sw_frc_spur_audit")content.Add(Text(Spur.Audit(a)));
        else if(name=="sw_frc_ball_surface_check")content.Add(Text(new BallSweep().Check(a)));
        else if(name=="sw_frc_ball_path_check")content.Add(Text(BallPath.Check(a)));
        else if(name=="sw_frc_transmission_plan")content.Add(Text(Design.TransmissionPlan(a)));
        else if(name=="sw_frc_belt_select")content.Add(Text(BeltSelection.Select(a,Integer(a,"driver_teeth",0,1,500),Integer(a,"driven_teeth",0,1,500))));
        else if(name=="sw_frc_integrated_plan")content.Add(Text(Design.VehiclePlan(a,true,true,true)));
        else if(name=="sw_frc_drawing_plan")content.Add(Text(Design.VehiclePlan(a,true,true)));
        else if(name=="sw_frc_guard_plan")content.Add(Text(Design.VehiclePlan(a,true)));
        else if(name=="sw_frc_vehicle_plan")content.Add(Text(Design.VehiclePlan(a)));
        else if(name=="sw_frc_mk5n_plan")content.Add(Text(Design.Mk5nPlan(a)));
        else if(name=="sw_frc_perimeter_plan")content.Add(Text(Design.PerimeterPlan(a)));
        else if(name=="sw_frc_compound_plan")content.Add(Text(Design.CompoundPlan(a)));
        else if(name=="sw_frc_lift_plan")content.Add(Text(Design.LiftPlan(a)));
        else if(name=="sw_frc_pivot_plan")content.Add(Text(Design.PivotPlan(a)));
        else if(name=="sw_frc_bearing_select")content.Add(Text(BearingSelection.Select(a,Integer(a,"quantity",1,1,100000))));
        else if(name=="sw_frc_fuel_plan")content.Add(Text(Design.FuelPlan(a)));
        else if(name=="sw_frc_envelope_plan")content.Add(Text(Design.EnvelopePlan(a)));
        else if(name=="sw_frc_corner_plan")content.Add(Text(Design.CornerPlan(a)));
        else if(name=="sw_frc_detail_plan")content.Add(Text(Design.DetailPlan(a)));
        else if(name=="sw_frc_compare")content.Add(Text(Design.Compare(a)));
        else if(name=="sw_frc_plan")content.Add(Text(Design.Plan(a)));
        else if(name=="sw_frc_build"){
            string root=Environment.GetEnvironmentVariable("FRC_SW_OUTPUT_DIR")??System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Codex","FRC-Models");
            if(!System.IO.Path.IsPathRooted(root)||root.StartsWith(@"\\"))throw new Exception("A local absolute output directory is required");
            content.Add(Text(Design.Build((string)a["token"],root)));
        }
        else if(name=="sw_status")content.Add(Text(Cad.Status()));
        else if(name=="sw_watch"){
            int n=2*Integer(a,"seconds",8,1,15);
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(timer.ElapsedMilliseconds<n*500){
                try {if(Cad.Active().Revision!=(string)a["revision"])break;}
                catch(Exception){break;}
                Thread.Sleep(500);
            }
            J state=Cad.Status();
            state["changed"]=!state.ContainsKey("revision")||!Object.Equals(state["revision"],a["revision"]);
            content.Add(Text(state));
        } else if(name=="sw_view"){
            Cad c=Cad.Active();
            byte[] png=c.View();
            content.Add(Text(c.Info()));
            content.Add(new {type="image",mimeType="image/png",data=Convert.ToBase64String(png)});
        } else if(name=="sw_plan_dimension"){
            object v=a["value"];
            if(!(v is int||v is long||v is decimal||v is double))throw new ArgumentException("Numeric value required");
            double value=Convert.ToDouble(v,CultureInfo.InvariantCulture);
            if(value<=0||Double.IsInfinity(value)||Double.IsNaN(value))throw new ArgumentException("Positive finite value required");
            content.Add(Text(Edits.Plan((string)a["revision"],(string)a["name"],(string)a["unit"],value)));
        } else if(name=="sw_apply_dimension"||name=="sw_restore_dimension"){
            content.Add(Text(Edits.Apply(name=="sw_restore_dimension",(string)a["token"])));
        } else {
            content.Add(Text(Cad.Active().Page(name,filter,offset,limit)));
        }
        return new {content,isError=false};
    }
    static void Error(object id,int code,string message) {Send(new {jsonrpc="2.0",id,error=new {code,message}});}
    static void Send(object response) {Console.WriteLine(json.Serialize(response));Console.Out.Flush();}
    static void Handle(string line) {
        J req;
        try { req=json.DeserializeObject(line) as J; }
        catch {Error(null,-32700,"Parse error");return;}
        if(req==null||!req.ContainsKey("jsonrpc")||!Object.Equals(req["jsonrpc"],"2.0")||!req.ContainsKey("method")||!(req["method"] is string)){Error(null,-32600,"Invalid request");return;}
        if(!req.ContainsKey("id"))return;
        object id=req["id"],result;
        J p=req.ContainsKey("params")?req["params"] as J:null;
        switch((string)req["method"]){
          case "initialize":
            string ver=p!=null&&p.ContainsKey("protocolVersion")?p["protocolVersion"] as string:null;
            if(!new[]{"2024-11-05","2025-03-26","2025-06-18","2025-11-25"}.Contains(ver))ver="2025-11-25";
            result=new {protocolVersion=ver,capabilities=new {tools=new {listChanged=false}},serverInfo=new {name="solidworks",version=Version}};break;
          case "ping":result=new J();break;
          case "tools/list":result=new {tools=catalog.Values.ToArray()};break;
          case "tools/call":
            if(p==null||!p.ContainsKey("name")||!(p["name"] is string)||!catalog.ContainsKey((string)p["name"])){Error(id,-32602,"Unknown tool");return;}
            try{result=Call(p);}catch(Exception e){result=new {isError=true,content=new[]{Text(new {error=e.Message})}};}
            break;
          default:Error(id,-32601,"Method not found");return;
        }
        Send(new {jsonrpc="2.0",id,result});
    }
    [STAThread] public static void Main() {
        Console.InputEncoding=new UTF8Encoding(false);Console.OutputEncoding=new UTF8Encoding(false);
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        Define();
        string line;
        while((line=Console.ReadLine())!=null){
            try{if(line.Length>0)Handle(line);}catch(Exception e){Error(null,-32603,e.Message);}
            GC.Collect();GC.WaitForPendingFinalizers();
        }
    }
}

