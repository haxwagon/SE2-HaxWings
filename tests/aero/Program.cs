using static HaxWings.Airfoil;
using HaxWings;
using static HaxWings.FlightMath;
#if SE2
using HaxWings.Game;
using Keen.VRage.Library.Mathematics;
#endif
int count=0;
void Check(bool ok,string what){if(!ok)throw new Exception(what);count++;}
Check(Project(400,0,0,20,3440,1440,out var straightAhead) && straightAhead==(1720,720,false),"HUD on flight path");
Check(Project(400,5,-2,20,3440,1440,out var toRight) && toRight==(2150,792,false),"ultrawide right descending marker");
Check(Project(400,-30,40,20,1920,1080,out var edge) && edge.Edge && edge.X>0 && edge.X<960 && edge.Y>0 && edge.Y<540,"edge cue preserves direction");
Check(!Project(.25,0,0,1,1920,1080,out _) && !Project(100,0,0,-10,1920,1080,out _) &&
    !Project(100,double.NaN,0,1,1920,1080,out _),"hide stopped, behind camera and invalid velocity");
Check(TireDepth(.1,.03,0,.12,1)==0 && TireDepth(.1,.03,0,0,.5)==0,"air and vertical obstacle rejection");
Check(Math.Abs(TireDepth(.1,.03,0,.08,1)-.02)<1e-6,"cast projection to suspension travel");
Check(Math.Abs(TireDepth(.1,.03,.6,.082,.8)-.02)<1e-6,"cambered contact uses tire width");
Check(Shock(0,.09f,1f/60)==.09f && Shock(.09f,0,1f/60)>.06f,"immediate compression and damped rebound");
Check(Force(0,5,false,70,0)==default,"vacuum");
Check(Force(1,5,false,0,0)==default,"no airflow");
float servo=0;
for(int tick=0;tick<60;tick++){
    var next=Servo(servo,.48f,1f/60);
    Check(next>=servo&&next<=.48f&&next-servo<=2f/60+1e-6,"bounded smooth control surface");
    servo=next;
}
Check(servo==.48f,"full pilot authority");
for(int tick=0;tick<60;tick++)servo=Servo(servo,0,1f/60);
Check(servo==0,"exact neutral unlocks telescoping");
for(int tick=0;tick<60;tick++)servo=Servo(servo,tick%2==0?.025f:-.025f,1f/60);
Check(Math.Abs(servo)<.004f,"filter high-frequency pilot input chatter");
Check(Force(1,5,true,70,0).Up==0,"symmetric tail at zero");
var normal=Force(1,5,false,70,0);
Check(normal.Up>0 && normal.Forward<0,"level flight");
Check(Force(1,5,true,140,-8).Up==4*Force(1,5,true,70,-4).Up,"dynamic pressure at fixed coefficient");
Check(Force(1,10,false,70,0).Up==2*normal.Up,"area");
Check(Force(1,5,true,70,10).Up<0,"tail response");
Check(Force(1,5,false,70,-15).Up>Force(1,5,false,70,-39).Up,"stall");
var support=new WingSupport(0,10,0,1000);
Check(support.CoversDeficit(0,-10,0,0,1,1000),"level lift replaces missing vertical thrust in warning");
Check(!support.CoversDeficit(0,-10,0,0,1.1,1010),"stock recovery margin");
Check(support.CoversDeficit(0,-10,0,.11,1.1,1010),"engine plus wing support clears warning");
Check(!support.CoversDeficit(0,-10,0,0,1,1251),"stale sample cannot silence cockpit");
Check(!support.CoversDeficit(0,-10,0,0,1,999),"out of order sample");
Check(!support.CoversDeficit(0,-20,0,0,1,1010),"stronger gravity");
Check(!support.CoversDeficit(0,10,0,0,1,1010),"inverted lift");
Check(!support.CoversDeficit(0,0,0,0,1,1010),"no gravity");
Check(!support.CoversDeficit(-10,0,0,0,1,1010),"knife edge");
Check(!support.CoversDeficit(6,-8,0,.19,1,1010),"bank costs vertical support");
Check(support.CoversDeficit(6,-8,0,.21,1,1010),"bank uses available engine reserve");
Check(!new WingSupport(double.NaN,10,0,1000).CoversDeficit(0,-10,0,0,1,1010),"invalid data");
var falling=Force(1,5,false,0,-70,out var fallingLift);
Check(falling.Up>0 && fallingLift.Up==0,"vertical drag cannot mask an overload");
Check(Force(1,5,false,70,0,out var levelLift)==normal && levelLift.Up==normal.Up,"reporting lift preserves force");
Force(1,5,false,0,0,out var stoppedLift);
Check(stoppedLift==default,"no lift at rest");
foreach(bool tail in new[]{false,true})
for(int i=-180;i<=180;i++){
    double angle=i*Math.PI/180;
    double u=80*Math.Cos(angle),v=80*Math.Sin(angle);
    var f=Force(1.2,5,tail,u,v);
    Check(f.Forward*u+f.Up*v<0,"aerodynamic forces cannot add energy in still air");
}
foreach(bool large in new[]{false,true})
foreach(bool sweep in new[]{false,true}){
    double last=0;
    for(int i=0;i<=100;i++){
        var right=Enumerable.Range(0,large?21:13).Select(j=>Panel(large,sweep,1,j,i/100d)).ToArray();
        var left=Enumerable.Range(0,large?21:13).Select(j=>Panel(large,sweep,-1,j,i/100d)).ToArray();
        double area=right.Sum(r=>r.Area);
        Check(area>=last,"deployed area monotonically increases");
        Check(right[0].Area==0&&right[0].Span==.5,"housing footprint");
        Check(i!=0||right[1].Area+right[2].Area==0,"no hidden lift");
        Check(right.Zip(left,(r,l)=>r.Area==l.Area&&r.Center==-l.Center&&r.Quarter==l.Quarter).All(s=>s),"mirror torques");
        Check(right.All(r=>r.Area>=0 && Math.Abs(r.Center)<=Math.Abs(r.Offset)+r.Span*.5),"force inside panel");
        Check(Force(1,area,false,60,-5).Up>=Force(1,last,false,60,-5).Up,"lift grows with extension");
        last=area;
    }
    Check(last>(large?5:2),"deployed wing exposes meaningful area");
}
Check(!Deploy(0,30,50,60,1),"manual-only ignores ground");
Check(!Deploy(100,100.1,50,60,1),"above threshold");
Check(Deploy(100,100,50,60,1),"descending through threshold");
Check(!Deploy(500,10,-1,60,1),"climb");
Check(!Deploy(500,10,0,60,1),"level flight");
Check(!Deploy(500,10,40,60,0),"vacuum");
var auto=new AutoChute().Command(10500);
var pack=new ChuteStatus(true,false,false,false);
Check(pack.PackAvailable && !pack.AutoReady,"packed before climbing above the setting");
var armedPack=pack with { Armed=true };
Check(armedPack.AutoReady,"packed and altitude armed");
Check(!(armedPack with { Blocked=true }).AutoReady && !(armedPack with { Packed=false }).AutoReady,
      "blocked or empty hatches turn off the ready light");
var openPack=armedPack with { Open=true };
Check(openPack.Open && !openPack.AutoReady && !openPack.PackAvailable,"deployment reports open even with unlimited supplies");
Check(!default(ChuteStatus).Open && !default(ChuteStatus).AutoReady && !default(ChuteStatus).PackAvailable,
      "empty stowed hatch has no active signals");
Check(!auto.Sample(300).Deploy(200,40,60,1),"setting below 500 m cannot open a chute");
Check(!auto.Sample(500).Armed && !auto.Sample(double.PositiveInfinity).Armed &&
      !auto.Sample(double.NaN).Armed,"equality or missing terrain cannot arm");
auto=auto.Sample(501);
Check(auto.Armed && !auto.Deploy(501,40,60,1) && !auto.Deploy(500,-40,60,1),"arm above on ascent");
Check(auto.Sample(500).Deploy(500,40,60,1),"armed descent reaches 500 m");
Check(auto.Sample(double.PositiveInfinity).Armed && !auto.Deploy(double.PositiveInfinity,40,60,1),
      "temporary loss of ground reading preserves arming without firing");
Check(!auto.Command(10750).Armed && auto.Command(10750).Height==750,"height change needs new clearance");
auto=auto.Command(3);
Check(auto.Height==500 && !auto.Armed && !auto.Sample(490).Deploy(480,40,60,1),"repack below target preserves 500 m without reopening");
var repacked=new ChuteStatus(true,auto.Armed,false,false);
Check(repacked.ManualReady && !repacked.AutoReady,"manual deployment immediately after cut below 500 m");
Check(!(repacked with { Blocked=true }).ManualReady && !(repacked with { Packed=false }).ManualReady &&
      !(repacked with { Open=true }).ManualReady,"manual deployment respects the hatch and uses only one pack");
Check(auto.Sample(600).Sample(490).Deploy(490,40,60,1),"fresh climb above 500 m restores automatic deployment");
Check(auto.Command(10).Sample(900)==default,"explicit Off clears the setting");
Check(DeviceState.Read(new DeviceState(0,0,500,AutoChute.ArmedCode).Encode()) is {Altitude:500,Mode:AutoChute.ArmedCode},
      "armed height survives a world save");
Check(Canopy.Small.Drag(1,50,0)==0&&Canopy.Large.Drag(0,50,1)==0,"stowed and vacuum");
Check(Canopy.Large.Drag(1,50,1)>Canopy.Small.Drag(1,50,1),"canopy area");
Check(Canopy.Large.Drag(1,50,.5)*4==Canopy.Large.Drag(1,50,1),"inflation");
Check(Canopy.Small.Drag(1,50,1)*4==Canopy.Small.Drag(1,100,1),"quadratic chute drag");
var state=new DeviceState(.436f,-1,500,3);
Check(DeviceState.Read("frame"+state.Encode())==state,"save restore");
Check(DeviceState.Read("frame|HaxWings1=NaN,0,0,0")==null,"invalid stroke");
Check(DeviceState.Strip("frame"+state.Encode())=="frame","strip blueprint state");
#if SE2
FlightChecks.Run(Check);
Check(Hardware.All.Count==59,"active hardware count");
// Balance the exposed body and neutral blade areas. Project
// onto world up for level travel so that drag is never counted as lift.
double SupportSpeed(string family,string size,double kg,double degrees,double density=.87,double stroke=1,int pairs=1){
    var item=Hardware.All.Single(h=>h.Value.Name==family && h.Value.Size==size);
    var wing=item.Value;
    double bodyArea=0, bladeArea=0;
    if(wing.Glider){
        for(int j=1;j<=wing.Sections;j++){
            bodyArea+=wing.Panel(j,(float)stroke).Area;
            bladeArea+=wing.BladeArea(j,(float)stroke);
        }
    }else{
        bodyArea=Profile.All[item.Key].Area;
        bladeArea=wing.BladeDepth*wing.BladeSpan;
    }
    double a=degrees*Math.PI/180,u=Math.Cos(a),v=-Math.Sin(a);
    double Vertical(double area,bool symmetric,double speed){
        var f=Force(density,area,symmetric,u*speed,v*speed);
        return f.Up*u-f.Forward*v;
    }
    if(bodyArea+bladeArea==0)return double.PositiveInfinity;
    double lo=0,hi=600;
    for(int i=0;i<48;i++){
        double speed=(lo+hi)*.5;
        double pair=2*pairs*(Vertical(bodyArea,false,speed)+Vertical(bladeArea,true,speed));
        if(pair<kg*9.81)lo=speed;else hi=speed;
    }
    return hi*3.6;
}
double straight=SupportSpeed("Straight","medium",5000,8);
double levelSpeed=SupportSpeed("Straight","medium",5000,0);
Check(levelSpeed is >170 and <180,"camber helps but rotation still matters");
double heavier=SupportSpeed("Straight","medium",10000,8);
Check(Math.Abs(heavier-straight*Math.Sqrt(2))<1e-6,"speed follows square root of wing loading");
Check(Math.Abs(SupportSpeed("Straight","medium",5000,8,.87/2)-heavier)<1e-6,"half density matches double weight");
Console.WriteLine($"Level / 5 degrees, medium straight pair: {levelSpeed:F2} / {SupportSpeed("Straight","medium",5000,5):F2} km/h");
foreach(var family in new[]{"Straight","TipL","SweepL","GlideL","DeltaL"}){
    double small=SupportSpeed(family,"small",5000,8),medium=SupportSpeed(family,"medium",5000,8),large=SupportSpeed(family,"large",5000,8);
    Check(large>0 && large<medium && medium<small && double.IsFinite(small),"larger wings support weight sooner");
    Check(SupportSpeed(family,"medium",5500,8)<=130,"medium pair supports 5 t plus cockpit recovery margin");
    double twoPairs=SupportSpeed(family,"medium",10000,8,pairs:2);
    Check(twoPairs<=125 && Math.Abs(twoPairs-medium)<1e-6,"two medium pairs support 10 t");
    Check(SupportSpeed(family,"large",20000,8)<=120,"large pair supports 20 t");
    if(family is "GlideL" or "DeltaL"){
        Check(double.IsPositiveInfinity(SupportSpeed(family,"large",5000,8,stroke:0)),"stowed cannot support weight");
        Check(SupportSpeed(family,"large",5000,8,stroke:.6)>large,"partial extension needs more speed");
    }
    Console.WriteLine($"{family} pair at 5 t, 8 degrees, km/h: {small:F1} / {medium:F1} / {large:F1}. 20 t large: {SupportSpeed(family,"large",20000,8):F1}");
}
var rolling=Contact(.033,1,0,30,-6,false,1d/60);
Check(rolling.Support>9&&rolling.Support<11&&rolling.Side>0&&rolling.Longitudinal<0,"rolling spring support and friction");
Check(Contact(.033,1,0,30,0,true,1d/60).Longitudinal<rolling.Longitudinal,"brake torque");
Check(Contact(0,1,-20,20,0,true,1d/60)==default,"no ground force in flight");
Check(Device.Mix(Vector3.UnitZ,Vector3.Zero,0)==0,"neutral wing");
Check(Device.Mix(Vector3.UnitZ,Vector3.UnitZ,0)==1&&Device.Mix(-Vector3.UnitZ,Vector3.UnitZ,0)==-1,"opposed ailerons");
Check(Device.Mix(Vector3.UnitX,Vector3.UnitX,0)>0&&Device.Mix(Vector3.UnitY,Vector3.UnitY,0)>0,"pilot pitch and yaw");
Check(Device.Mix(Vector3.UnitZ,Vector3.UnitZ,4)==0,"neutral override");
Check(Device.Mix(Vector3.UnitZ,-Vector3.UnitZ,5)<0,"flaps retain control");
foreach(var device in Hardware.All.Values){
    if(device.Mate is {} other){
        var mirror=Hardware.All.Values.Single(d=>d.Size==device.Size&&d.Name==other);
        Check(mirror.Mate==device.Name,"handed partner round trip");
        for(int step=0;step<=40;step++){
            float t=step/40f;
            if(device.Gear){
                for(int part=0;part<device.Parts;part++){
                    var a=device.GearPose(part,t,0,.035f);
                    var b=mirror.GearPose(part,t,0,.035f);
                    Check(Math.Abs(a.Offset.X+b.Offset.X-.25f)<1e-5&&Math.Abs(a.Offset.Y-b.Offset.Y)<1e-5&&Math.Abs(a.Offset.Z-b.Offset.Z)<1e-5,"mirror gear travel");
                }
                var r=Vector3.Transform(Vector3.UnitZ,device.GearPose(0,t,.3f).Rotation);
                var l=Vector3.Transform(Vector3.UnitZ,mirror.GearPose(0,t,.3f).Rotation);
                Check((r-l).Length()<1e-5,"paired wheels steer together");
            }
            if(device.Glider)for(int i=1;i<=device.Sections;i++){
                var a=device.Panel(i,t);var b=mirror.Panel(i,t);
                Check(a.Center==-b.Center&&a.Quarter==b.Quarter&&a.Area==b.Area,"mirrored exposed planform");
            }
        }
    }
    if(device.Chute){
        Check(device.Models.Length==3,"three inflation stages");
        int width=device.Large?6:2,depth=device.Mini?2:6;
        var origin=new Vector3I(-7,9,-12);
        Vector3I[] axes=[new(1,0,0),new(0,1,0),new(0,0,1)];
        foreach(var outward in axes)
        foreach(var across in axes.Where(a=>a!=outward))
        foreach(int sign in new[]{-1,1}){
            var along=axes.Single(a=>a!=outward&&a!=across);
            var corner=origin+outward+across*(width-1)+along*(depth-1);
            var (minCell,maxCell)=Device.HatchLayer(origin,corner,outward*sign);
            var first=origin+outward*(sign>0?2:-1);
            Check(minCell==first && maxCell==first+across*(width-1)+along*(depth-1),
                "only adjacent cells directly over the rotated hatch face count");
        }
        foreach(var trail in new[]{Vector3.UnitX,-Vector3.UnitY,Vector3.UnitY,-Vector3.UnitZ}){
            var launch=Vector3.Transform(Vector3.UnitY,Device.CanopyRotation(trail,.39f));
            Check(launch==Vector3.UnitY,"reefed canopy launches straight out even in crossflow");
            var full=Vector3.Transform(Vector3.UnitY,Device.CanopyRotation(trail,1));
            Check(full.Y>.519f && MathF.Abs(full.Length()-1)<1e-5f,"inflated canopy stays on exposed side");
            if(trail.Y==0){
                var filling=Vector3.Transform(Vector3.UnitY,Device.CanopyRotation(trail,.6f));
                Check(filling.Y<1 && filling.Y>full.Y && Vector3.Dot(full,trail)>.8f,"smooth transition to trailing canopy");
            }
        }
        continue;
    }
    if(device.Gear){
        int on=device.GearSetting(1,31),off=device.GearSetting(on,32);
        Check(device.Steering(1,0,on)==Device.SteeringLimit&&device.Steering(1,0,off)==0,"optional steering");
        Check((on&off&1)==1&&device.Steers(device.GearSetting(on,30)),"brake independent");
        foreach(var initial in new[]{0,1,2,3,4,5}){
            Check((device.GearSetting(initial,33)&1)==1&&(device.GearSetting(initial,34)&1)==0,"explicit brakes for mixed selection");
            Check(device.Steers(device.GearSetting(initial,31))&&!device.Steers(device.GearSetting(initial,32)),"mixed steering setting");
        }
        Check(device.Steers(0)==device.LegacyGear,"legacy default");
        foreach(int m in new[]{on,off})Check(DeviceState.Read(new DeviceState(1,0,0,m).Encode())?.Mode==m,"save steering");
        Check(device.Steering(1,90,on)<.14f,"high speed steering reduction");
        var start=device.Hub(0);
        var finish=device.Hub(1);
        Check(device.Wheels==(device.Mini?1:device.Large?4:2),"bogie size");
        float maximum=device.Mini?1.33f:device.Large?4:2;
        Check(Math.Abs(device.DeployedLength(100)-maximum)<1e-5,"maximum pivot to axle");
        Check(Math.Abs(device.DeployedLength(0)-device.RadiusToAxle*device.Scale)<1e-5,"unchanged short reach");
        Check(device.VerticalGear==device.Name.StartsWith("Down"),"angle control only on vertical blocks");
        Check(device.ForwardYaw(.79f,90)==0,"no forward offset inside the bay");
        foreach(int degrees in new[]{-180,-135,-90,-1,0,1,90,135,180}){
            var savedGear=new DeviceState(1,0,0,2,LengthPercent:83,GearVersion:4,ForwardDegrees:degrees);
            Check(DeviceState.Read(savedGear.Encode())==savedGear,"signed wheel angle and reach persist together");
            var yaw=device.ForwardYaw(1,degrees);
            if(!device.VerticalGear){Check(yaw==0,"other gear unaffected");continue;}
            float oriented=degrees*(MathF.PI/180);
            var axis=Vector3.Transform(-Vector3.UnitZ,device.GearPose(0,1,yaw).Rotation);
            Check((axis-new Vector3(MathF.Sin(oriented),0,-MathF.Cos(oriented))).Length()<1e-5f,"deployed wheel forward axis");
            var steered=device.GearPose(0,1,yaw+device.Steering(1,0,on));
            var right=Vector3.Transform(Vector3.UnitX,steered.Rotation);
            Check(Math.Abs(Vector3.Dot(axis,right)-MathF.Sin(Device.SteeringLimit))<1e-5,"steering relative to chosen neutral");
            float current=yaw;
            for(int tick=0;tick<100;tick++)current=Device.TurnToward(current,0,1f/60);
            Check(current==0,"centers before stowage");
            foreach(var tread in Enumerable.Range(0,device.Wheels)){
                var wheel=device.GearPose(tread,1,yaw,.085f);
                Check(Math.Abs(device.Hub(1,.085f).Y-wheel.Offset.Y)<1e-5,"yaw preserves contact height");
            }
        }
        Check(Math.Abs(Device.YawDelta(-179*MathF.PI/180,179*MathF.PI/180)+2*MathF.PI/180)<1e-5,"short path across signed endpoints");
        Check(DeviceState.Read("|HaxWings4=1,0,0,2,100,-181,0")==null && DeviceState.Read("|HaxWings4=1,0,0,2,100,181,0")==null,"invalid steering center");
        var stoppedTurn=new DeviceState(.93f,0,0,0,GearVersion:4,ForwardDegrees:170,WheelYaw:-.738f);
        Check(DeviceState.Read(stoppedTurn.Encode())==stoppedTurn,"save actual blocked orientation separately from target");
        Check(DeviceState.Read("|HaxWings4=1,0,0,2,100,90,NaN")==null,"reject invalid saved wheel poses");
        Check(DeviceState.Read("|HaxWings3=1,0,0,2") is { ForwardDegrees:0,GearVersion:3 },"previous wheels face forward");
        if(device.Raked){
            var side=Hardware.All.Values.Single(d=>d.Name==device.Name.Replace("Rake","Side")&&d.Size==device.Size);
            Check(device.TireRadius==side.TireRadius && device.HalfTread==side.HalfTread &&
                device.Hull(0).SequenceEqual(side.Hull(0)),"same wheels and collision dimensions as side gear");
            for(int n=0;n<=500;n++){
                float t=.25f+n*.55f/500;
                for(int i=0;i<device.Wheels;i++){
                    var pose=device.GearPose(i,t);
                    var axle=Vector3.Transform(Vector3.UnitX,pose.Rotation);
                    var p=(pose.Offset-new Vector3(.125f,.125f,.125f))/device.Scale;
                    float r=device.TireRadius/device.Scale;
                    float extent(float component)=>.046f*Math.Abs(component)+r*MathF.Sqrt(Math.Max(0,1-component*component));
                    float wall=.464f*device.WidthFactor;
                    Check(p.Y+extent(axle.Y)<wall && -p.X*device.Hand+extent(axle.X)<wall,$"case clearance {device.Size} {n} {p}");
                    if(t<.45f)Check(Math.Abs(p.Z)+r<.714f,$"end cap clearance {device.Size} {n} {p}");
                    if(n==0)Check((p.Y-p.X*device.Hand)*.70710678f>.046f+.05f*device.WidthFactor,"flat doors clear rim");
                    for(int j=0;j<i;j++){
                        var delta=(pose.Offset-device.GearPose(j,t).Offset)/device.Scale;
                        float parallel=Vector3.Dot(delta,axle);
                        Check(Math.Abs(parallel)>.092f||(delta-parallel*axle).Length()>2*r,"tires separated throughout folding");
                    }
                    var a=device.GearPose(device.InnerTube+1+2*i,t);
                    var b=device.GearPose(device.InnerTube+2+2*i,t);
                    var half=Vector3.UnitY*(device.Scale*.0925f);
                    Check((a.Offset-Vector3.Transform(half,a.Rotation)-b.Offset-Vector3.Transform(half,b.Rotation)).Length()<.0001f &&
                        (b.Offset-Vector3.Transform(half,b.Rotation)-pose.Offset).Length()<.0001f,$"wheel stays pinned {device.Size} {n} {i}");
                }
            }
        }
        float shortStroke=device.FixedGear?0:Device.Deployed;
        foreach(int length in Enumerable.Range(0,101)){
            var savedLength=new DeviceState(.6f,1,0,2,LengthPercent:length);
            Check(DeviceState.Read(savedLength.Encode())==savedLength,"saved reach");
            var goal=device.LowerLimit(length);
            Check(Math.Abs(device.Reach(goal)-device.Travel*length/100f)<.00001f,"linear reach slider");
            Check(device.Fold(goal)>.999f,"changing reach cannot fold gear");
        }
        Check(DeviceState.Read("|HaxWings2=1,0,0,2,101")==null,"invalid length");
        var oldSave=DeviceState.Read("gear|HaxWings1=1,0,0,2")!;
        Check(DeviceState.Read(oldSave.Encode())==oldSave,"preserve legacy stroke before first simulation");
        Check(Math.Abs(device.SavedStroke(oldSave)-shortStroke)<1e-5,"deployed save keeps short strut");
        Check(device.SavedStroke(DeviceState.Read(new DeviceState(1,0,0,2,GearVersion:4).Encode())!)==1,"new extension persists");
        foreach(float stroke in new[]{shortStroke,(shortStroke+1)/2,1}){
            var v3=new DeviceState(stroke,0,0,2,GearVersion:3);
            var previous=device.SavedStroke(DeviceState.Read(v3.Encode())!);
            Check(Math.Abs(device.Reach(previous)-device.Reach(stroke)*.60f/device.Travel)<1e-5,"preserve parked v3 axle");
            if(stroke==1)Check(device.AtLength(previous,device.SavedLength(v3)),"migrate v3 setpoint to nearest tick");
            var old=new DeviceState(stroke,0,0,2);
            var restored=device.SavedStroke(DeviceState.Read(old.Encode())!);
            if(stroke==1)Check(device.AtLength(restored,device.SavedLength(old)),"slider tracks migrated height");
            double oldRadius=device.TireRadius*device.WidthFactor/device.Scale;
            double oldLeg=.875-oldRadius+(device.Raked?.08*device.WidthFactor:0)+device.Reach(stroke)*.375/device.Travel;
            double previousFloor=device.Bearing(1).Y-oldLeg*(device.SwingOut?Math.Cos(Math.PI/6):1)-oldRadius;
            Check(Math.Abs(device.Hub(restored).Y-device.TireRadius-(.125+previousFloor*device.Scale))<.00001,"parked height preserved");
        }
        var change=finish-device.Hub(shortStroke);
        Check(Math.Abs(change.Length()-device.Scale*device.Travel)<1e-5,"telescoping travel");
        Check(device.Hull(device.Sleeve).Count()==40,"sleeve collision");
        if(device.SwingOut){
            Check(Math.Abs(change.X*device.Hand-.5*device.Scale*device.Travel)<1e-5,"sloped travel");
            Check(Math.Abs(change.Y+device.Scale*device.Travel*Math.Cos(Math.PI/6))<.0001,"angled wheel contact");
        }else Check(Math.Abs(finish.Y-device.TireRadius-(.125-(.875+device.Travel)*device.Scale))<.0001,"upright ground clearance");
        Check(device.Hub(1,.08f).Y>finish.Y,"live shock travel");
        foreach(float setting in new[]{shortStroke,device.LowerLimit(50),1f})
        foreach(float yaw in new[]{0f,.42f,-.42f}){
            for(int link=8;link<=9;link++){
                Vector3? lastPoint=null;
                for(int q=0;q<=900;q++){
                    float shock=q/10000f;
                    var pose=device.GearPose(device.Wheels+link,setting,yaw,shock);
                    var tip=pose.Offset+Vector3.Transform(Vector3.UnitY*.077f*device.Scale,pose.Rotation);
                    Check(float.IsFinite(tip.LengthSquared()),$"{device.Name} {device.Size} finite shock at {shock}");
                    if(lastPoint is {} prior)Check((prior-tip).Length()<.001f,$"{device.Name} {device.Size} shock flip at {shock}");
                    lastPoint=tip;
                }
            }
        }
        // All moving rigid parts must clear the road throughout the spring
        // stroke. A protruding axle would catch even with a free-rolling tread.
        foreach(float compression in new[]{0f,.035f,.065f,.09f}){
            double runway=device.Hub(1,compression).Y-device.TireRadius;
            for(int part=0;part<device.Parts;part++){
                var pose=device.GearPose(part,1,0,compression);
                var hull=part<device.Wheels?device.TireEnvelope(device.HubRadius):device.Hull(part);
                double gap=hull.Min(p=>(pose.Offset+Vector3.Transform(p,pose.Rotation)).Y)-runway;
                Check(gap>.008,$"{device.Name} {device.Size} part {part} rigid road clearance {gap}");
            }
        }
        // Single supported share of aircraft mass at 60 Hz. Step the normal
        // load from 1 g to 2.2 g and apply a 300 kN thrust ramp on 7.53 t.
        double sinkRate=0,depth=.0327*device.Scale,speed=0;
        for(int tick=0;tick<240;tick++){
            double dt=1d/60,load=tick is >=15 and <120?2.2*9.81:9.81;
            var reaction=Contact(depth,device.Scale,sinkRate,speed,0,false,dt);
            Check(reaction.Longitudinal<=0 && Math.Abs(reaction.Longitudinal)<=.012*reaction.Support+.0001,"rolling resistance bounded by load");
            sinkRate+=(reaction.Support-load)*dt;
            speed+=((tick<120?300000d/7533:0)+reaction.Longitudinal)*dt;
            depth-=sinkRate*dt;
            Check(depth>0 && depth<.09*device.Scale*(device.SwingOut?.866:1),"suspension within stroke at 2.2g");
        }
        Check(speed>77 && Math.Abs(depth/device.Scale-.0327)<.0001,"high-speed run and settled rebound");
        Check(device.Parts==(device.Wheels+device.LegParts+(device.FixedGear?0:device.Raked?4:2)),"paired doors only on retractables");
        for(int k=0;k<=100;k++){
            float t=k/100f;
            var hub=device.Hub(t);
            Check(device.Fold(t)>.9999f||device.Reach(t)==0,"telescope only after fold");
            float tipOfTube=device.Raked?.60f:.51f;
            for(int n=0;n<3;n++){
                var tube=device.GearPose(device.Sleeve+n,t);
                float center=device.TubeCenter(n,t);
                Check(tipOfTube-center+Device.TubeHalf(n)>.09f,"nested tubes remain engaged");
                tipOfTube=center+Device.TubeHalf(n);
                Check(tube.Offset==device.GearPose(device.Sleeve+n,t,0,.09f).Offset,"spring independent of reach");
                Check(device.Hull(device.Sleeve+n).Count()==40,"tube hull");
            }
            float ramStart=device.RadiusToAxle+device.Reach(t)-(device.Mini?.201f*device.WidthFactor+.23312f:device.Raked?.45f:.376f);
            Check(tipOfTube-ramStart>.1f,"shock ram engaged at full reach");
            if(k<=25&&!device.FixedGear)Check(hub==start,"doors clear before wheel travel");
            for(int j=0;j<device.Parts;j++){
                var part=device.GearPose(j,t);
                var axis=Vector3.Transform(-Vector3.UnitY,part.Rotation);
                Check(float.IsFinite(part.Offset.Length())&&Math.Abs(axis.Length()-1)<1e-5,"finite gear transform");
                Check(device.Model(j)!=Guid.Empty,"gear asset");
                int stage=j-device.Wheels;
                if(stage==0){
                    if(!device.SwingOut)Check(Math.Abs(axis.X)<1e-5,"straight column");
                    if(k>=80)Check(device.SwingOut?Math.Abs(axis.X*device.Hand-.5)<.00001&&Math.Abs(axis.Y+.8660254)<1e-5:axis.Y<-.99999,"loaded leg angle");
                    if(!device.FixedGear&&k<=25)Check(axis.Z>.99999,"rigid leg stows fore and aft");
                    var pivot=new Vector3(.125f,.125f,.125f)+device.Bearing(t)*device.Scale;
                    if(!device.Raked||k>=56)Check(Math.Abs((hub-pivot).Length()-(device.RadiusToAxle+device.Reach(t))*device.Scale)<1e-5,"leg reach follows the slider");
                    Check((part.Offset-pivot-axis*(device.Raked?.30f:.255f)*device.Scale).Length()<1e-5,"trunnion");
                }
                if(stage is 4 or 6 or 8){
                    foreach(float shock in new[]{0f,.09f}){
                        var first=device.GearPose(j,t,0,shock);
                        var second=device.GearPose(j+1,t,0,shock);
                        float half=(stage==8?.154f:.185f)*device.Scale*.5f;
                        var p=first.Offset+Vector3.Transform(-Vector3.UnitY,first.Rotation)*half;
                        var q=second.Offset+Vector3.Transform(Vector3.UnitY,second.Rotation)*half;
                        Check((p-q).Length()<.0001f,"stay or shock knee remains pinned");
                    }
                }
                if(device.Door(j)){
                    if(k==0)Check(Math.Abs(axis.X*device.Hand-(device.SideGear?1:device.Raked?Math.Sqrt(.5):0))<1e-5,"closed door plane");
                    if(k>=25)Check(device.SideGear?Math.Abs(axis.Z)>.9999:device.Raked||Math.Abs(axis.X)>.5,"open doors");
                    foreach(var vertex in device.Hull(j)){
                        var world=part.Offset+Vector3.Transform(vertex,part.Rotation);
                        Check((world.Y-.125f)/device.Scale>-.785f,"compressed wheel ground clearance");
                    }
                }
                if(j<device.Wheels){
                    foreach(var point in device.TireEnvelope(device.TireRadius)){
                        var rotated=Vector3.Transform(point,part.Rotation);var p=(part.Offset+rotated-new Vector3(.125f,.125f,.125f))/device.Scale;
                        if(device.FixedGear)continue;
                        if(k==0)Check(Math.Abs(p.Z)<.714&&(device.Raked?device.Hand*p.X-p.Y<-.04*device.WidthFactor:Math.Max(Math.Abs(p.X),Math.Abs(p.Y))<.21),"stowed tire containment");
                        if(device.SideGear&&device.Hand*p.X<.25*device.CaseFactor)Check(Math.Abs(p.Y)<.214*device.CaseFactor,"side sill clearance");
                        for(int d=device.Parts-device.Doors;d<device.Parts;d++){
                            var leaf=device.GearPose(d,t);
                            var local=Vector3.Transform(part.Offset+rotated-leaf.Offset,Quaternion.Conjugate(leaf.Rotation))/device.Scale;
                            float width=device.SideGear?.421f:device.Raked?.319f:.21f;
                            bool hit=Math.Abs(local.Y)<.027*device.WidthFactor&&Math.Abs(local.X)<width*.5*device.CaseFactor+.01&&Math.Abs(local.Z)<(device.SideGear?.364f:.718f);
                            Check(!hit,$"door collision {device.Name} {device.Size} {k} {p}");
                        }
                    }
                }
            }
        }
        Check(device.Obstruction(0,1,(i,t)=>i!=device.Sleeve||t<.91f)==device.Sleeve,"blocked slider");
        if(!device.FixedGear){
            int door=device.Parts-1;
            Check(device.Obstruction(0,1,(i,t)=>i!=door||Math.Abs(t-.13f)>.03f)==door,"blocked door");
            Check(device.Obstruction(0,1,(i,t)=>i!=0||Math.Abs(t-.54f)>.03f)==0,"blocked tire");
            Check(device.Obstruction(1,0,(i,t)=>i!=device.Wheels||Math.Abs(t-.42f)>.03f)==device.Wheels,"blocked strut");
        }
        continue;
    }
    Check(device.Parts==(device.Glider?device.Sections*2+2:1),"integrated surfaces");
    for(int i=0;i<device.Parts;i++){
        var hull=device.Hull(i).ToArray();
        Check(hull.Length==(device.Shutter(i)?8:i<device.Sections?24:2*(device.NoseSegments+3)),"complete airfoil");
        Check(device.Model(i)!=Guid.Empty,"airfoil asset");
        for(int k=0;k<=100;k++){
            float t=k/100f;
            var at=device.Pose(i,t);
            var points=hull.Select(p=>Vector3.Transform(p,at.Rotation)+at.Offset).ToArray();
            Check(points.All(p=>float.IsFinite(p.Length())),"finite shape");
            if(device.Shutter(i)){
                Check(Vector3.Distance(Vector3.Transform(-Vector3.UnitZ,at.Rotation),-Vector3.UnitZ)<.00001f,
                    "both door arrow halves face forward at every angle");
                Check(points.All(p=>(p.X-.125)*device.Side>.23999 && Math.Abs(p.Z-.125)<device.Chord/2-.039),"shutter clears folded stack");
                if(k==0) Check(points.All(p=>Math.Abs(p.X-.125)<=.25001),"shutter inside closed box");
                if(k>=18)Check(points.All(p=>Math.Abs(p.Y-.125)>.204),"shutter clear before extension");
                continue;
            }
            if(device.Glider&&k<=18)Check(points.All(p=>Math.Abs(p.X-.125)<.24&&Math.Abs(p.Y-.125)<.204&&Math.Abs(p.Z-.125)<device.Chord/2-.036),"fully inside housing");
            if(i<device.Sections){
                var panel=device.Panel(i+1,t);
                Check(Math.Abs((points.Max(p=>p.X)+points.Min(p=>p.X))*.5-.125-panel.Offset)<1e-5,"collider and lift alignment");
                Check(Math.Abs((points.Max(p=>p.X)-points.Min(p=>p.X))-panel.Span)<1e-5,"rigid span");
                if(k<=18)Check(panel.Area==0&&device.BladeArea(i+1,t)==0,"no lift from a hidden blade");
            }else{
                var rotated=device.Pose(i,1,(t-.5f)*.96f);
                var hinge=new Vector3(rotated.Offset.X,.125f,.125f+device.Hinge);
                Check(Math.Abs((rotated.Offset-hinge).Length()-device.BladeDepth*.5f)<.00001f,"hinge radius");
                if(k==100)Check(rotated.Offset.Y<.125f,"positive flap lowers trailing edge");
            }
        }
    }
    if(device.Glider){
        var limits=new WingLimits(0,device.SpanMm);
        Check(device.LengthMetres(.18f)==0&&device.LengthMetres(1)==device.SpanMm/1000f,"distance excludes shutters");
        for(int mm=0;mm<=device.SpanMm;mm++)
            Check(device.LengthMetres(device.StrokeAt(mm))==mm/1000f,"span and stroke round trip");
        limits=limits.Edit(1200,2500,device.SpanMm);
        var saved=new DeviceState(.8f,1,0,4,Limits:limits);
        Check(DeviceState.Read(saved.Encode())==saved,"save flight limits");
        Check(DeviceState.Read("|HaxWings2=1,0,0,0")?.Limits==null,"legacy wings default to full range");
        Check(DeviceState.Read("|HaxWings2=1,0,0,0,100,2000,1000")==null,"reject crossed saved limits");
        Check(device.LengthMetres(device.Destination(limits,0,0))==1.2f,"minimum edit drives out");
        Check(device.LengthMetres(device.Destination(limits,1,0))==2.5f,"maximum edit drives in");
        Check(device.Destination(limits,device.StrokeAt(1600),0)==device.StrokeAt(1600),"no motion inside bounds");
        Check(device.LengthMetres(device.Destination(limits,1,-1))==1.2f,"high speed retract to minimum");
        Check(device.LengthMetres(device.Destination(limits,0,1))==2.5f,"low speed extend to maximum");
        Check(limits.Edit(3000,-1,device.SpanMm)==new WingLimits(2500,2500),"minimum capped at maximum");
        Check(limits.Edit(-1,0,device.SpanMm)==new WingLimits(1200,1200),"maximum capped at minimum");
        for(int i=0;i<=100;i++){
            float stroke=i/100f;
            foreach(int direction in new[]{-1,1}){
                var blade=device.Pose(device.Sections,stroke,direction*device.SurfaceLimit(stroke));
                foreach(var vertex in device.Hull(device.Sections)){
                    var point=blade.Offset+Vector3.Transform(vertex,blade.Rotation);
                    if((point.X-.125)*device.Side<.25)
                        Check(Math.Abs(point.Y-.125)<.204,"partly exposed surface clears wing case");
                }
            }
        }
        var walls=device.CaseWalls().ToArray();
        Check(walls.Length==5,"five live housing walls");
        var back=walls.Last();
        Check(back.Count(p=>Math.Abs((p.X-.125)*device.Side+.25)<.00001)==4,"full flush opposite face");
        foreach(var p in walls.SelectMany(w=>w))Check(Math.Abs(p.X-.125)<=.25001&&Math.Abs(p.Y-.125)<=.25001&&Math.Abs(p.Z-.125)<=device.Chord*.5+.00001,"case inside footprint");
        foreach(var (a,b) in new[]{(0f,1f),(1f,0f)})
            Check(device.Obstruction(a,b,(i,t)=>!device.Shutter(i)||Math.Abs(t-.09f)>.01f)==device.Sections*2,"door stops on obstacle");
        Check(device.Obstruction(0,1,(_,t)=>Math.Abs(t-.46f)>.05f)>=0,"outbound sweep");
        Check(device.Obstruction(1,0,(_,t)=>Math.Abs(t-.46f)>.05f)>=0,"inbound sweep");
        Check(device.Obstruction(0,1,(_,_)=>true)==-1,"free deployment");
    }
}
#endif
Console.WriteLine($"{count} flight checks passed.");
