using static HaxWings.Airfoil;
using HaxWings;
using static HaxWings.FlightMath;
#if SE2
using HaxWings.Game;
using Keen.VRage.Library.Mathematics;
#endif
int count=0;
void Check(bool ok,string what){if(!ok)throw new Exception(what);count++;}
Check(Force(0,5,false,70,0)==default,"vacuum");
Check(Force(1,5,false,0,0)==default,"no airflow");
Check(Force(1,5,true,70,0).Up==0,"symmetric tail at zero");
var normal=Force(1,5,false,70,0);
Check(normal.Up>0 && normal.Forward<0,"level flight");
Check(Force(1,5,false,140,0).Up==4*normal.Up,"dynamic pressure");
Check(Force(1,10,false,70,0).Up==2*normal.Up,"area");
Check(Force(1,5,true,70,10).Up<0,"tail response");
Check(Force(1,5,false,70,-15).Up>Force(1,5,false,70,-39).Up,"stall");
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
        var right=Enumerable.Range(0,large?13:9).Select(j=>Panel(large,sweep,1,j,i/100d)).ToArray();
        var left=Enumerable.Range(0,large?13:9).Select(j=>Panel(large,sweep,-1,j,i/100d)).ToArray();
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
Check(Drag(1,50,false,0)==0&&Drag(0,50,true,1)==0,"stowed and vacuum");
Check(Drag(1,50,true,1)>Drag(1,50,false,1),"canopy area");
Check(Drag(1,50,true,.5)*4==Drag(1,50,true,1),"inflation");
Check(Drag(1,50,false,1)*4==Drag(1,100,false,1),"quadratic chute drag");
var state=new DeviceState(.436f,-1,500,3);
Check(DeviceState.Read("frame"+state.Encode())==state,"save restore");
Check(DeviceState.Read("frame|HaxWings1=NaN,0,0,0")==null,"invalid stroke");
Check(DeviceState.Strip("frame"+state.Encode())=="frame","strip blueprint state");
#if SE2
Check(Hardware.All.Count==58,"active hardware count");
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
    if(device.Chute){Check(device.Models.Length==3,"three inflation stages");continue;}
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
        float shortStroke=device.FixedGear?0:Device.Deployed;
        foreach(int length in Enumerable.Range(0,101)){
            var savedLength=new DeviceState(.6f,1,0,2,LengthPercent:length);
            Check(DeviceState.Read(savedLength.Encode())==savedLength,"saved reach");
            var goal=device.LowerLimit(length);
            Check(Math.Abs(device.Reach(goal)-Device.Travel*length/100f)<.00001f,"linear reach slider");
            Check(device.Fold(goal)>.999f,"changing reach cannot fold gear");
        }
        Check(DeviceState.Read("|HaxWings2=1,0,0,2,101")==null,"invalid length");
        var oldSave=DeviceState.Read("gear|HaxWings1=1,0,0,2")!;
        Check(DeviceState.Read(oldSave.Encode())==oldSave,"preserve legacy stroke before first simulation");
        Check(Math.Abs(device.SavedStroke(oldSave)-shortStroke)<1e-5,"deployed save keeps short strut");
        Check(device.SavedStroke(DeviceState.Read(new DeviceState(1,0,0,2).Encode())!)==1,"new extension persists");
        var change=finish-device.Hub(shortStroke);
        Check(Math.Abs(change.Length()-device.Scale*Device.Travel)<1e-5,"telescoping travel");
        Check(device.Hull(device.Sleeve).Count()==40,"sleeve collision");
        if(device.SwingOut){
            Check(Math.Abs(change.X*device.Hand-.5*device.Scale*Device.Travel)<1e-5,"sloped travel");
            Check(Math.Abs(change.Y+device.Scale*Device.Travel*Math.Cos(Math.PI/6))<.0001,"angled wheel contact");
        }else Check(Math.Abs(finish.Y-device.TireRadius-(.125-1.25*device.Scale))<.0001,"upright ground clearance");
        Check(device.Hub(1,.08f).Y>finish.Y,"live shock travel");
        Check(device.Parts==(device.Wheels+device.LegParts+(device.FixedGear?0:device.Raked?4:2)),"paired doors only on retractables");
        for(int k=0;k<=100;k++){
            float t=k/100f;
            var hub=device.Hub(t);
            Check(device.Fold(t)>.9999f||device.Reach(t)==0,"telescope only after fold");
            var tube=device.GearPose(device.Sleeve,t);
            float overlap=(device.Raked?.60f:.51f)-(device.Raked?.29f-.253f:.25f-.216f)-device.Reach(t);
            Check(overlap>.09f,"sleeve remains engaged");
            Check(tube.Offset==device.GearPose(device.Sleeve,t,0,.09f).Offset,"spring independent of reach");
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
                    Check(Math.Abs((hub-pivot).Length()-(device.RadiusToAxle+device.Reach(t))*device.Scale)<1e-5,"leg reach follows the slider");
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
                    foreach(var point in device.Hull(j)){
                        var p=(part.Offset+point-new Vector3(.125f,.125f,.125f))/device.Scale;
                        if(device.FixedGear)continue;
                        if(k==0)Check(Math.Abs(p.Z)<.714&&(device.Raked?device.Hand*p.X-p.Y<-.04*device.WidthFactor:Math.Max(Math.Abs(p.X),Math.Abs(p.Y))<.21),"stowed tire containment");
                        if(device.SideGear&&device.Hand*p.X<.25*device.CaseFactor)Check(Math.Abs(p.Y)<.214*device.CaseFactor,"side sill clearance");
                        for(int d=device.Parts-device.Doors;d<device.Parts;d++){
                            var leaf=device.GearPose(d,t);
                            var local=Vector3.Transform(part.Offset+point-leaf.Offset,Quaternion.Conjugate(leaf.Rotation))/device.Scale;
                            float width=device.SideGear?.421f:device.Raked?.319f:.21f;
                            bool hit=Math.Abs(local.Y)<.027*device.WidthFactor&&Math.Abs(local.X)<width*.5*device.CaseFactor+.01&&Math.Abs(local.Z)<(device.SideGear?.364f:.718f);
                            Check(!hit,$"door collision {device.Name} {k} {p}");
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
