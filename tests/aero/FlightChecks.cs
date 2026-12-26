#if SE2
using HaxWings;
using HaxWings.Game;
using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics.Data;

static class FlightChecks
{
    const double Rad=Math.PI/180;
    static readonly Vector3D Center=new(120451.25,-17161.5,-279032.125);
    static readonly Vector3D Cruise=new(0,0,-25);
    static readonly WingFlow flow=new();
    static Quaternion Pitch(double deg)=>Quaternion.CreateFromAxisAngle(Vector3.UnitX,(float)(deg*Rad));
    static Quaternion Bank(double deg)=>Quaternion.CreateFromAxisAngle(Vector3.UnitZ,(float)(-deg*Rad));
    static (Vector3D Lift,Vector3D Drag,Vector3D Torque) Solve(Quaternion attitude,Vector3D airframe,
        string name="Straight",string size="medium",double spacing=2.5,double rho=.87,float stroke=1,
        Vector3D wind=default,Vector3D omega=default,float deflection=0,int pairs=1,
        Quaternion? orientation=null,bool differential=false,Vector3 com=default,Airframe? assembly=null)
    {
        flow.Begin(GridPose(attitude,com),assembly?.Center??Center,airframe,omega,wind,rho,assembly);
        for(int side=-1;side<=1;side+=2){
            var family=name is "Straight" or "Tail"?name:name+(side<0?"L":"R");
            var h=Hardware.All.Single(h=>h.Value.Name==family && h.Value.Size==size);
            Profile.All.TryGetValue(h.Key,out var profile);
            for(int j=0;j<pairs;j++){
                var q=orientation??Quaternion.Identity;
                var mount=new RelativeTransform(Vector3.Transform(new Vector3((float)(side*spacing)-.125f,-.125f,5*j-.125f),q),q);
                flow.Add(mount,profile,h.Value,stroke,differential?side*deflection:deflection,assembly==null?0:side<0?1:2);
            }
        }
        Vector3D lift=default,drag=default,moment=default;
        for(int i=0;i<flow.Count;i++){
            var load=flow[i];
            lift+=load.Lift;
            drag+=load.Drag;
            moment+=Vector3D.Cross(load.At-Center,load.Force);
        }
        return (lift,drag,moment);
    }

    static WorldTransform GridPose(Quaternion attitude,Vector3 com)=>
        new(Center-(Vector3D)Vector3.Transform(com,attitude),attitude);

    internal static void Run(Action<bool,string> check)
    {
        static bool Near(double x,double y,double tol=1e-5)=>Math.Abs(x-y)<=tol*Math.Max(1,Math.Abs(y));
        var hud=new FlightHud();
        void Display(Vector3D up,Vector3D nose,int width=1920){
            var projection=new MatrixD{M11=1080d/width,M22=1,M34=-1};
            hud.Build(width,1080,projection,up,nose,Vector3D.UnitY);
            check(hud.Lines.All(l=>float.IsFinite(l.A.X+l.A.Y+l.B.X+l.B.Y)),"HUD finite vertices");
        }
        FlightHud.Line[] Horizon()=>hud.Lines.Where(l=>l.Color==FlightHud.Ink.Horizon &&
            (l.A-l.B).LengthSquared()>400).ToArray();
        Display(Vector3D.UnitY,-Vector3D.UnitZ);
        check(hud.Nose==new Vector2(960,540) && Horizon().Length==2 &&
            Horizon().All(l=>l.A.Y==540 && l.B.Y==540),"level at rest under planet gravity");
        check(hud.Lines.All(l=>Math.Abs(l.A.Y-540)<60 && Math.Abs(l.A.X-960)<140),
            "both views show only the zero and adjacent five degree marks");
        var climbUp=new Vector3D(0,Math.Cos(6*Rad),-Math.Sin(6*Rad));
        Display(climbUp,-Vector3D.UnitZ);
        check(Near(Horizon().First().A.Y-540,540*Math.Tan(6*Rad)),"6 degree cockpit pitch");
        Display(Vector3D.UnitX,-Vector3D.UnitZ);
        check(Horizon().All(l=>l.A.X==960 && l.B.X==960) && Horizon().Length==2,"90 degree bank");
        Display(Vector3D.UnitY,new Vector3D(.5,0,-1));
        check(Near(hud.Nose?.X??0,1230) && hud.Lines.All(l=>Math.Abs(l.A.X-1230)<140),
            "free look follows the projected nose horizontally");
        Display(Vector3D.UnitY,new Vector3D(0,.5,-1));
        check(hud.HasLadder && Near(hud.Nose?.Y??0,270) && Horizon().Length==0 &&
            hud.Lines.All(l=>Math.Abs(l.A.Y-270)<100),"vertical free look follows the nose pitch");
        Display(Vector3D.UnitY,new Vector3D(2,0,-1));
        check(hud.Nose==null && !hud.HasLadder && hud.Lines.Count==0,"no ladder with nose outside viewport");
        Display(Vector3D.UnitY,Vector3D.UnitZ);
        check(hud.Lines.Count==0,"no ladder on an empty view");
        Display(-Vector3D.UnitZ,-Vector3D.UnitZ);
        check(hud.Lines.All(l=>l.Color==FlightHud.Ink.Aircraft),"no undefined vertical azimuth");
        Display(default,-Vector3D.UnitZ);
        check(hud.Lines.Count==7 && hud.Lines.All(l=>l.Color==FlightHud.Ink.Aircraft),
            "nose alone without gravity");
        foreach(int width in new[]{1440,1920,2560}){
            foreach(double bank in new[]{-150d,-45,12,65,120}){
                var up=new Vector3D(Math.Sin(bank*Rad)*Math.Cos(4*Rad),
                    Math.Cos(bank*Rad)*Math.Cos(4*Rad),-Math.Sin(4*Rad));
                var heading=new Vector3D(.45*Math.Cos(bank*Rad),-.45*Math.Sin(bank*Rad),-1);
                Display(up,heading,width:width);
                check(Horizon().Length==2,"banked horizon is visible near an off-axis nose");
                foreach(var line in Horizon())foreach(var point in new[]{line.A,line.B}){
                    var ray=new Vector3D((point.X-width*.5)/540,(540-point.Y)/540,-1);
                    check(Math.Abs(Vector3D.Dot(ray,up))<1e-6,"zero line perpendicular to natural gravity");
                }
            }
        }
        var level=Solve(Pitch(8),Cruise);
        check(Near(flow.Area,2*(3.8425+2.494*.46)),"area includes the surface once");
        double a8=8*Rad;
        double attached=1/(1+Math.Pow((1-Math.Cos(a8))/.04,3));
        double symmetric=.72*Math.Sin(2*a8)+3.21*Math.Sin(a8)*attached;
        double expected=.5*.87*625*2*((symmetric+.34*attached)*3.8425+symmetric*2.494*.46);
        check(Near(level.Lift.Y,expected*18.24),"independent SI dynamic pressure estimate and gameplay scale");
        check(Near(flow.EffectiveSpeed,25),"pressure equivalent airspeed");
        check(Near(level.Lift.X,0)&&level.Drag.Z>0,"upright glide");
        var tail=Solve(Pitch(8),Cruise,"Tail");
        var fast=Solve(Pitch(8),Cruise*2,"Tail");
        check(Near(fast.Lift.Y,4*tail.Lift.Y)&&Near(fast.Drag.Z,4*tail.Drag.Z),"fixed CL dynamic pressure");
        check(Near(Solve(Pitch(8),Cruise*2).Lift.Y,4*level.Lift.Y),"dynamic pressure independent of speed regime");
        foreach(double alpha in new[]{0d,3,8,14}){
            double previous=0;
            for(int i=0;i<=400;i++){
                double u=i*.25;
                var lift=Airfoil.Section(.87,1,false,u*Math.Cos(alpha*Rad),-u*Math.Sin(alpha*Rad)).Lift;
                check(lift>=previous,"monotonic pressure response");
                previous=lift;
            }
        }
        // Match the 17.46 m² recorded on the test grid with two medium pairs.
        double Runway(double pitch,double kmh){
            Vector3D v0=new(0,0,-kmh/3.6);
            return (Solve(Pitch(pitch),v0,"Tip").Lift.Y+Solve(Pitch(pitch),v0).Lift.Y)/7533;
        }
        check(Runway(0,130)<9.81 && Runway(2,130)>9.81 && Runway(0,170)>9.81,"runway load at logged mass and area");
        Console.WriteLine($"7533 kg, 17.46 m², 130 km/h. 0° / 2°: {Runway(0,130):F2} / {Runway(2,130):F2} m/s²");
        check(Near(Solve(Pitch(8),Cruise,rho:.435).Lift.Y,.5*level.Lift.Y),"density");
        check(Near(Solve(Pitch(8),Cruise,pairs:2).Lift.Y,2*level.Lift.Y),"two independent wing pairs");
        check(Near(Solve(Pitch(8),Cruise,wind:-Cruise).Lift.Y,Solve(Pitch(8),Cruise*2).Lift.Y),"headwind");
        check(Solve(Pitch(8),Cruise,wind:Cruise).Lift.Length()==0,"zero relative flow");
        check(Solve(Pitch(8),Cruise,rho:0).Lift.Length()==0,"vacuum");
        check(Solve(Pitch(8),new Vector3D(25,0,0)).Lift.Length()==0,"no lift from spanwise flow");
        check(flow.EffectiveSpeed==0,"spanwise flow excluded from pressure");
        check(Solve(Pitch(8),Cruise,spacing:1.25).Drag.Z>level.Drag.Z,"short span increases induced drag");
        check(Solve(Pitch(8),Cruise,spacing:4).Drag.Z<level.Drag.Z,"wide span lowers induced drag");
        check(Solve(Pitch(8),Cruise,omega:new Vector3D(0,0,.5)).Torque.Z<0,"roll damping from local airflow");
        check(Solve(Pitch(0),Cruise,deflection:.2f).Lift.Y>Solve(Pitch(0),Cruise).Lift.Y,"positive flap");
        var roll=Solve(Pitch(0),Cruise,"Tail",deflection:.2f,differential:true);
        var neutral=Solve(Pitch(0),Cruise,"Tail");
        check(Math.Abs(roll.Lift.Y)<.01 && roll.Torque.Z>0 && roll.Drag.Z>neutral.Drag.Z,"opposing ailerons retain induced drag");
        var rotated=Solve(Bank(30)*Pitch(8)*Bank(-90),Cruise,orientation:Bank(90));
        var reference=Solve(Bank(30)*Pitch(8),Cruise);
        check((rotated.Lift-reference.Lift).Length()<.1 && (rotated.Drag-reference.Drag).Length()<.1 &&
            (rotated.Torque-reference.Torque).Length()<.2,"block rotation relative to a turning grid");
        check(Solve(Pitch(27),Cruise).Lift.Y<Solve(Pitch(14),Cruise).Lift.Y,"stall reduces lift");
        check(Solve(Pitch(27),Cruise).Drag.Z>Solve(Pitch(14),Cruise).Drag.Z,"stall raises drag");
        foreach(double bank in new[]{-90d,-60,-45,-30,-10,-5,0,5,10,30,45,60,90,180}){
            var turn=Solve(Bank(bank)*Pitch(8),Cruise);
            check(Near(turn.Lift.X/level.Lift.Y,Math.Sin(bank*Rad)),"side force follows bank");
            check(Near(turn.Lift.Y/level.Lift.Y,Math.Cos(bank*Rad)),"vertical component follows bank");
            check(Math.Abs(turn.Lift.Z)<.1,"lift perpendicular to flight");
            check(Near(turn.Drag.Z,level.Drag.Z),"bank alone preserves drag at matched incidence");
        }
        // Use the actual mixer, hinge arm, pressure center and aerodynamic
        // loads to verify an aft rudder, aft elevators and forward canards.
        var fin=Hardware.All.Single(h=>h.Value.Name=="Tail"&&h.Value.Size=="medium");
        foreach(bool vertical in new[]{false,true})
        foreach(int invert in new[]{1,-1})
        foreach(float aft in new[]{-4f,4f}){
            var q=Bank((vertical?90:0)+(invert<0?180:0));
            var root=new Vector3(-.125f,-.125f,aft-.125f);
            var axis=vertical?Vector3.UnitY:Vector3.UnitX;
            var torque=fin.Value.ControlTorque(root,q,default,1);
            var raw=vertical?new Vector3(0,-1,0):new Vector3(-1,0,0); // left yaw or nose up
            float input=Device.PilotMix(torque,raw,0);
            check(Math.Abs(input)>.99&&Near(input,Device.PilotMix(torque,raw,vertical?3:1)),"automatic and assigned axis agree");
            check(Device.PilotMix(torque,raw,vertical?1:3)==0,"dedicated surface rejects cross axis");
            var cockpit=Bank(90);
            check(Near(input,Device.PilotMix(Vector3.Transform(torque,cockpit),Vector3.Transform(raw,cockpit),
                vertical?3:1,cockpit)),"rotated cockpit uses its own axes");
            flow.Begin(GridPose(Quaternion.Identity,default),Center,Cruise,default,default,.87);
            flow.Add(new RelativeTransform(root,q),Profile.All[fin.Key],fin.Value,1,input*.20f);
            Vector3D moment=default;
            for(int i=0;i<flow.Count;i++)moment+=Vector3D.Cross(flow[i].At-Center,flow[i].Force);
            check(Vector3D.Dot(moment,(Vector3D)axis)>100,"raw cockpit pitch or yaw agrees with gyro torque");
        }
        foreach(int sign in new[]{1,-1}){
            var raw=new Vector3(0,0,sign); // right positive, left negative
            float right=Device.PilotMix(Vector3.UnitZ,raw,0);
            check(Near(right,Device.PilotMix(Vector3.UnitZ,raw,2))&&
                Near(right,-Device.PilotMix(-Vector3.UnitZ,raw,0)),"automatic roll uses opposite ailerons");
            var actual=Solve(Quaternion.Identity,Cruise,"Tail",deflection:right*.2f,differential:true);
            check(sign*actual.Torque.Z<0,"raw cockpit roll agrees with gyro torque");
        }
        foreach(int sign in new[]{-1,1}){
            var slide=new Vector3D(10*sign,0,-75);
            var correction=Solve(Quaternion.Identity,slide);
            check(sign*correction.Drag.X<0&&sign*correction.Torque.Y<0,"passive sideslip resistance and restoring yaw");
            check(Near(correction.Lift.Y,Solve(Quaternion.Identity,new Vector3D(0,0,-75)).Lift.Y),"sideslip adds no artificial lift");
            var slipFin=Solve(Quaternion.Identity,slide,"Tail",orientation:Bank(90),com:new Vector3(0,0,-4));
            check(sign*slipFin.Lift.X<0&&sign*slipFin.Torque.Y<0,"vertical fin opposes drift and weathercocks");
        }
        foreach(string name in new[]{"Glide","Delta"}){
            var spec=Hardware.All.Values.Single(d=>d.Name==name+"L"&&d.Size=="medium");
            var limits=new WingLimits(2000,4500);
            float shorter=spec.Destination(limits,1,-1),longer=spec.Destination(limits,0,1);
            var full=Solve(Pitch(3),Cruise,name,stroke:longer);
            var part=Solve(Pitch(3),Cruise,name,stroke:shorter);
            check(part.Lift.Y>0&&part.Lift.Y<full.Lift.Y&&part.Drag.Z<full.Drag.Z,"partial retract reduces lift and drag in cruise");
            check(Solve(Pitch(3),Cruise,name,stroke:shorter,deflection:spec.SurfaceLimit(shorter)*.5f).Lift.Y>part.Lift.Y,"partly extended control surface");
        }
        foreach(string name in new[]{"Straight","Tip","Sweep","Glide","Delta"}){
            double last=0;
            for(int step=0;step<=40;step++){
                var stage=Solve(Pitch(8),Cruise,name,stroke:step/40f);
                check(stage.Lift.Y+.001>=last,"exposed area monotonic "+name);
                if(step==0 && name is "Glide" or "Delta")check(stage.Lift.Length()==0 && stage.Drag.Length()==0,"hidden panels");
                last=stage.Lift.Y;
            }
            foreach(string size in new[]{"small","medium","large"}){
                var weight=9.81*(size=="large"?20000:5000);
                var full=Solve(Pitch(8),Cruise,name,size);
                if(size!="small")check(Solve(Pitch(8),Cruise*(125d/90),name,size).Lift.Y>weight,"actual mounted pair support "+name);
                if(size=="medium"){
                    var doubled=Solve(Pitch(8),Cruise,name,size,pairs:2);
                    check(Near(doubled.Lift.Y,2*full.Lift.Y),"10 t with two pairs "+name);
                }
            }
        }
        // Bank at the same incidence. Choose speed so L cos(bank) = mg.
        // Lift supplies the centripetal acceleration. Drag still slows the aircraft.
        const double mass=5000,g=9.81,dt=1d/60;
        // Logged Over Modium masses. Each large glider previously ran the
        // 100 m/s² limiter against its own tiny supporting grid.
        const double mountsKg=5374+5351,overModium=135820+mountsKg;
        // Reference flight envelope. No aircraft parameters enter the polar.
        const double weightN=146291*19.62;
        var glider=Hardware.All.Values.Single(w=>w.Name=="GlideL" && w.Large);
        var hullPose=GridPose(Bank(31)*Pitch(14),new(1,2,-3));
        var otherWing=Hardware.All.Values.Single(w=>w.Name=="GlideR" && w.Large);
        foreach(float span in new[]{1f,glider.StrokeAt(2760)}){
            // Two different moving grids, one pilot. The mounts are on
            // opposite sides of the aircraft center, irrespective of grid origins.
            float BladeRoll(Device wing,int mode){
                var local=new RelativeTransform(new Vector3(wing.Side*5,-.125f,0),Quaternion.Identity);
                var mount=WingFlow.OnAirframe(local*hullPose,hullPose);
                var torque=wing.ControlTorque(mount.Position,mount.Orientation,new(0,0,0),span);
                var target=Device.PilotMix(torque,Vector3.UnitZ,mode)*wing.SurfaceLimit(span);
                return wing.BladeTurn(wing.Sections,span,target);
            }
            foreach(int mode in new[]{0,2}){
                float l=BladeRoll(glider,mode),r=BladeRoll(otherWing,mode);
                check(l*r<0 && Math.Min(Math.Abs(l),Math.Abs(r))>.18,"opposed telescoping ailerons on connected grids");
            }
            check(BladeRoll(glider,4)==0 && BladeRoll(otherWing,4)==0,"neutral setting keeps both ailerons centered");
        }
        (double Support,double Drag) Trial(double kmh,double degrees,double span){
            float t=glider.StrokeAt((int)Math.Round(span*glider.SpanMm));
            var f=Solve(Pitch(degrees),new(0,0,-kmh/3.6),"Glide","large",rho:.83,stroke:t);
            return (f.Lift.Y/weightN,f.Drag.Z);
        }
        check(Math.Abs(Trial(300,8,1).Support-1)<.001,"300 km/h full span supports reference aircraft");
        check(Math.Abs(Trial(400,3,1).Support-1)<.02,"400 km/h cruise trim");
        check(Trial(500,3,.325).Support is >.48 and <.55,"stub wings carry about half at cruise incidence");
        foreach(double degrees in new[]{0d,3,8,12}){
            double prevLift=0,prevDrag=0;
            for(int j=1;j<=200;j++){
                var sample=Trial(500,degrees,j/200d);
                check(sample.Support>prevLift && sample.Drag>prevDrag,"more exposed span adds lift and drag");
                prevLift=sample.Support;
                prevDrag=sample.Drag;
            }
        }
        foreach(int kmh in new[]{200,250,300,350,400,450,500,600,700,800,900,1080}){
            double lo=0,hi=1;
            for(int j=0;j<18;j++){
                double mid=(lo+hi)/2;
                if(Trial(kmh,3,mid).Support<1)lo=mid;else hi=mid;
            }
            var target=Trial(kmh,3,hi);
            Console.WriteLine($"Envelope {kmh} km/h, full 8° {Trial(kmh,8,1).Support:P1}, cruise 3° {hi:P1} span, {target.Support:P1} support, {target.Drag/1000:F0} kN drag.");
        }
        check(mountsKg*100<overModium*g,"old wing-grid ceiling below 1 g");

        var hingePose=new RelativeTransform(new(7,-3,2),Pitch(-6)*Bank(17));
        var relative=WingFlow.OnAirframe(hingePose*hullPose,hullPose);
        check((relative.Position-hingePose.Position).Length()<.0001 &&
            (Vector3.Transform(Vector3.UnitY,relative.Orientation)-
             Vector3.Transform(Vector3.UnitY,hingePose.Orientation)).Length()<.0001,"hinged wing position and incidence");
        check(Near(Solve(Pitch(8),Cruise,"Tail").Lift.Y,tail.Lift.Y),"no armor gain on stabilizers");
        check(Solve(Pitch(8),Cruise,"Glide","large",stroke:0).Lift.Length()==0,"retracted armored glider");
        var group=new Airframe();
        void Part(double kg,double x,Vector3D v,Vector3D spin=default){
            group.Add(new(Center+Vector3D.UnitX*x,Quaternion.Identity),
                new(){InvMass=(float)(1/kg),InvInertiaTensor=new Vector3((float)(1/(kg*25))),
                    InertiaMajorAxisRotation=Quaternion.Identity},
                new(){LinearVelocity=(Vector3)v,AngularVelocity=(Vector3)spin},default);
        }
        Part(1000,-5,Cruise);
        Part(1000,5,Cruise);
        check(group.Resolve() && (group.Center-Center).Length()<1e-6,"shared center of mass");
        var spinChange=group.AngularChange(new(50000,0,100000));
        check((spinChange-new Vector3D(1,0,1)).Length()<1e-5,"off-axis impulse uses parallel-axis inertia");
        var left=group.Apply(0,Vector3D.UnitY,spinChange);
        var rightOutput=group.Apply(1,Vector3D.UnitY,spinChange);
        check(Near(left.LinearVelocity.Y,-4) && Near(rightOutput.LinearVelocity.Y,6),"shared acceleration with opposite roll velocities");
        group.Clear();
        Part(1000,-5,Cruise,Vector3D.UnitZ);
        Part(1000,5,Cruise,-Vector3D.UnitZ);
        check(group.Resolve() && Near(group.RelativeFlow(0,Center).Y,5) &&
            Near(group.Apply(1,default,Vector3D.UnitZ).AngularVelocity.Z,0),"preserve relative hinge flow and spin");
        // All designs must use the same load per exposed
        // square metre of airfoil and blade, even at partial extension.
        foreach(string kind in new[]{"Straight","Tip","Sweep","Glide","Delta"}){
            var item=Hardware.All.Single(h=>h.Value.Name==(kind=="Straight"?kind:kind+"L") && h.Value.Large);
            var wing=item.Value;
            foreach(float stroke in wing.Glider?new[]{1f,wing.StrokeAt(5850)}:new[]{1f}){
                const double rho=.83,speedMs=150,angle=5*Rad;
                double u=speedMs*Math.Cos(angle),normalSpeed=-speedMs*Math.Sin(angle);
                double original=0;
                if(!wing.Glider){
                    original+=Airfoil.Section(rho,Profile.All[item.Key].Area,false,u,normalSpeed).Lift;
                    original+=Airfoil.Section(rho,wing.BladeDepth*wing.BladeSpan,true,u,normalSpeed).Lift;
                }
                for(int j=1;j<=wing.Sections;j++){
                    original+=Airfoil.Section(rho,wing.Panel(j,stroke).Area,false,u,normalSpeed).Lift;
                    original+=Airfoil.Section(rho,wing.BladeArea(j,stroke),true,u,normalSpeed).Lift;
                }
                original*=2*Airfoil.GameForceScale;
                var tuned=Solve(Pitch(5),new(0,0,-speedMs),kind,"large",rho:rho,stroke:stroke);
                check(Near(tuned.Lift.Y,original),"shared lift per exposed area "+kind);
            }
        }
        foreach(double kg in new[]{overModium,300000,600000}){
            var speed=new Vector3D(0,0,-300);
            group.Clear();
            Part(kg-mountsKg,0,speed);
            Part(5374,-5,speed);
            Part(5351,5,speed);
            check(group.Resolve() && Near(group.Kg,kg) && Near((group.Center-Center).X,-115/kg),"three-grid aircraft");
            var loads=Solve(Quaternion.Identity,speed,"Glide","large",rho:.908,assembly:group);
            check(Math.Abs(flow.Area-60.18)<.02 && Math.Abs(loads.Torque.Z)<1,"logged pair area and roll balance");
            var bodyHeavy=new RigidBodyData{LinearVelocity=(Vector3)speed};
            AirStep heavy=default;
            check(heavy.Apply(flow,default,GridPose(Quaternion.Identity,default),group.Center,speed,dt,ref bodyHeavy,out _),
                "airframe impulse applied");
            check(heavy.Lift.Y/kg>1.5*g && heavy.Drag<6366297,"vertical margin and logged thrust cover wing drag");
            check(Solve(Pitch(4),speed,"Glide","large",rho:.908).Lift.Y>2*kg*g,"2 g at modest incidence");
            double delivered=0;
            for(int n=0;n<3;n++){
                var output=group.Apply(n,(Vector3D)bodyHeavy.LinearVelocity-speed,(Vector3D)bodyHeavy.AngularVelocity);
                delivered+=group[n].Kg*output.LinearVelocity.Y/dt;
            }
            check(Math.Abs(delivered-heavy.Lift.Y)<.01*heavy.Lift.Y,"distribute the applied impulse exactly once");
            check(bodyHeavy.LinearVelocity.Length()<=300 && bodyHeavy.AngularVelocity.Length()<=15*dt+.0001,
                "flight step remains dissipative and bounded");
            Console.WriteLine($"Large gliders {kg:F0} kg, 1080 km/h, level: {heavy.Lift.Y/kg:F2} m/s² vertical, {heavy.Drag:F0} N drag");
            double approachKmh=225*Math.Sqrt(kg/overModium);
            var approach=Solve(Pitch(8),new(0,0,-approachKmh/3.6),"Glide","large");
            check(approach.Lift.Y>kg*g,"armored pair approach support at 8 degrees");
        }
        // Run the canopy through the same combined impulse and rate limits
        // as the flight tick. No wings, engines, dampeners or stock drag.
        (double Speed,double Distance) Recovery(double kg,int count,Canopy canopy,double gravity,double density){
            var inertia=new RigidBodyMassProperties{InvMass=(float)(1/kg),
                InvInertiaTensor=new Vector3((float)(1/(kg*16))),InertiaMajorAxisRotation=Quaternion.Identity};
            var pose=GridPose(Quaternion.Identity,default);
            float fraction=0;
            bool dropping=gravity>0;
            double v=dropping?300:300/3.6,distance=0;
            for(int tick=0;tick<(dropping?900:3600);tick++){
                var speed=new Vector3D(0,-v,0);
                var body=new RigidBodyData{LinearVelocity=(Vector3)speed};
                flow.Begin(pose,Center,speed,default,default,density);
                fraction=FlightMath.Advance(fraction,1,(float)dt,canopy.Seconds);
                AirStep tow=default,total=default;
                for(int j=0;j<count;j++)
                    tow.Tow(inertia,pose,Center,Center+Vector3D.UnitX*(j-(count-1)*.5),speed,canopy,density,fraction,dt);
                total.AddCanopies(tow,kg);
                total.Apply(flow,inertia,pose,Center,speed,dt,ref body,out _);
                check(body.AngularVelocity.Length()<.0001,"balanced parachute pair");
                if(v>=20)distance+=v*dt;
                v=-body.LinearVelocity.Y+gravity*dt;
                check(v>=0&&double.IsFinite(v),"no canopy reversal");
                if(!dropping && v<20)break;
            }
            Console.WriteLine($"Chutes {count} x {canopy.Radius*2} m, {kg/1000:F1} t, g {gravity}, rho {density}: {v:F2} m/s, {distance:F0} m to below 20 m/s");
            return (v,distance);
        }
        foreach(double dropGravity in new[]{9.81,19.62}){
            foreach(var (kg,count) in new[]{(146459,1),(292918,1),(292918,2),(500000,1),(2000000,4),(10000000,20)}){
                var drop=Recovery(kg,count,Canopy.Large,dropGravity,.83);
                check(drop.Speed<15 && drop.Distance<900,"one large per 500 tonnes");
                double terminal=Math.Sqrt(kg*dropGravity/(count*Canopy.Large.Drag(.83,1,1)));
                check(Math.Abs(drop.Speed-terminal)<.1,"canopy terminal velocity");
            }
        }
        foreach(var chute in new[]{Canopy.Small,Canopy.Medium,Canopy.Large}){
            var empty=Recovery(146459,1,chute,9.81,.83);
            var loaded=Recovery(292918,2,chute,19.62,.83);
            check(empty.Speed<10 && loaded.Speed<15,"full chute on unloaded and paired on loaded Overmodium");
            check(Near(chute.Drag(.83,30,1)/Math.Pow(chute.Radius,2),Canopy.Large.Drag(.83,30,1)/49),
                "consistent full drag per square metre");
            double rating=Math.Floor(500*Math.Pow(chute.Radius/7d,2)/10)*10000;
            var rated=Recovery(rating,1,chute,19.62,.83);
            check(rated.Speed<14 && rated.Distance<900,"area-based emergency load");
        }
        var smallStop=Recovery(146459,2,Canopy.Small,0,.83);
        var mediumStop=Recovery(146459,2,Canopy.Medium,0,.83);
        check(mediumStop.Distance<smallStop.Distance && smallStop.Speed<20 && mediumStop.Speed<20,"runway braking");
        var props=new RigidBodyMassProperties{
            InvMass=1f/(float)mass,InvInertiaTensor=new Vector3(1f/3000,1f/18000,1f/15000),
            InertiaMajorAxisRotation=Quaternion.Identity
        };
        RigidBodyData Step(Quaternion attitude,Vector3D speed,Vector3D spin=default){
            var body=new RigidBodyData{LinearVelocity=(Vector3)speed,AngularVelocity=(Vector3)spin};
            var step=default(AirStep);
            var pose=GridPose(attitude,props.CenterOfMass);
            check(step.Apply(flow,props,pose,Center,speed,dt,ref body,out var scale),"SE2 impulse applied");
            check(Near(scale.Linear,1) && Near(scale.Angular,1),"ordinary flight without clamping");
            return body;
        }
        // Energy comparison in the instantaneous flight frame. Hold bank,
        // retrim incidence for the same vertical support, leave thrust at zero.
        // Reset axes along the new heading after each impulse, preserving speed.
        double Coast(double bank){
            double speed=60;
            for(int tick=0;tick<120;tick++){
                var air=new Vector3D(0,0,-speed);
                double low=-12,high=14;
                for(int j=0;j<24;j++){
                    double alpha=(low+high)*.5;
                    var f=Solve(Bank(bank)*Pitch(alpha),air);
                    if(f.Lift.Y<mass*g)low=alpha;else high=alpha;
                }
                var attitude=Bank(bank)*Pitch(high);
                var load=Solve(attitude,air);
                check(Math.Abs(load.Lift.Y-mass*g)<1,"constant support through unpowered turn");
                var body=new RigidBodyData{LinearVelocity=(Vector3)air};
                var step=default(AirStep);
                bool moved=step.Apply(flow,props,GridPose(attitude,default),Center,air,dt,ref body,out _);
                double nextSpeed=((Vector3D)body.LinearVelocity+new Vector3D(0,-g*dt,0)).Length();
                check(moved&&nextSpeed<speed,"power-off bank and pull loses speed every step");
                speed=nextSpeed;
            }
            return speed*3.6;
        }
        double straight=Coast(0),mediumTurn=Coast(45),tight=Coast(60);
        Console.WriteLine($"216 km/h, no thrust, 2 s at 1 g vertical support. Level {straight:F2}, 45° {mediumTurn:F2}, 60° {tight:F2} km/h.");
        check(straight<216&&mediumTurn<straight&&tight<mediumTurn,"pulling harder in a level turn costs more speed");
        // A wide, light test rig has more than one tick's worth of roll
        // damping at cruise. An explicit full-frame impulse overshoots.
        var light=props;
        light.InvInertiaTensor=new Vector3(1f/10000,1f/25000,1f/5000);
        var fastFlow=new Vector3D(0,0,-60);
        var jitter=new RigidBodyData{LinearVelocity=(Vector3)fastFlow,AngularVelocity=new Vector3(0,0,.025f)};
        int flips=0;
        for(int tick=0;tick<15;tick++){
            var before=jitter.AngularVelocity;
            Solve(Quaternion.Identity,(Vector3D)jitter.LinearVelocity,"Tail",spacing:6,omega:(Vector3D)before);
            var step=default(AirStep);
            step.Apply(flow,light,GridPose(Quaternion.Identity,default),Center,(Vector3D)jitter.LinearVelocity,dt,ref jitter,out _);
            if(before.Z*jitter.AngularVelocity.Z<0&&Math.Abs(before.Z)>.00001)flips++;
        }
        Console.WriteLine($"Wide-tail transient at 216 km/h: {flips} roll reversals in 15 ticks. Final {jitter.AngularVelocity.Z:F6} rad/s.");
        check(flips==0&&Math.Abs(jitter.AngularVelocity.Z)<.0001,"stiff roll response settles without alternating torque");
        // External drag is integrated once across the whole tick. Use a
        // symmetric rig at zero incidence to isolate the added impulse.
        double ExternalDrag(double impulse){
            Solve(Quaternion.Identity,fastFlow,"Tail",spacing:6);
            var step=default(AirStep);
            var pose=GridPose(Quaternion.Identity,default);
            var body=new RigidBodyData{LinearVelocity=(Vector3)fastFlow};
            step.Push(light,pose,Center,Center,new Vector3D(0,0,impulse));
            check(step.Apply(flow,light,pose,Center,fastFlow,dt,ref body,out _)&&step.Steps>1,"substeps engage at zero lift too");
            return body.LinearVelocity.Z;
        }
        check(Math.Abs(ExternalDrag(5000)-ExternalDrag(0)-1)<.01,"canopy impulse is not multiplied across substeps");
        double Balance(Func<Vector3D,Vector3D,double> support){
            double lo=0,hi=70;
            for(int i=0;i<48;i++){
                double mid=(lo+hi)/2;
                var f=Solve(Pitch(8),new Vector3D(0,0,-mid));
                if(support(f.Lift,f.Drag)<mass*g)lo=mid;else hi=mid;
            }
            return hi;
        }
        double v=Balance((l,d)=>l.Y*Math.Cos(30*Rad));
        var banked=Solve(Bank(30)*Pitch(8),new Vector3D(0,0,-v));
        double lateral=banked.Lift.X/mass;
        check(Near(banked.Lift.Y/mass,g)&&Near(lateral,g*Math.Tan(30*Rad)),"30 degree bank equilibrium");
        var turnStep=Step(Bank(30)*Pitch(8),new Vector3D(0,0,-v));
        check(Near(turnStep.LinearVelocity.X/dt,lateral)&&Near(turnStep.LinearVelocity.Y/dt,g)
            && turnStep.LinearVelocity.Z > -v,"banking impulse turns and slows in SE2");
        check(Near(turnStep.AngularVelocity.X/dt,banked.Torque.X/3000) &&
            Near(turnStep.AngularVelocity.Y/dt,banked.Torque.Y/3000),"pitch moment in rotated inertia frame");
        Console.WriteLine($"30 degree bank, 5 t: {3.6*v:F2} km/h, {lateral:F3} m/s² lateral, {v*v/lateral:F1} m instantaneous radius.");

        // A forward-only thruster tilts with the nose. Solve horizontal and
        // vertical equilibrium together, then cut the engine at identical speed.
        double trim=Balance((l,d)=>l.Y+d.Z*Math.Tan(8*Rad));
        var powered=new Vector3D(0,0,-trim);
        var forces=Solve(Pitch(8),powered);
        double throttle=forces.Drag.Z/Math.Cos(8*Rad);
        var thrust=new Vector3D(0,Math.Sin(8*Rad),-Math.Cos(8*Rad))*throttle;
        var gravity=new Vector3D(0,-g,0);
        var coast=(Vector3D)Step(Pitch(8),powered).LinearVelocity+gravity*dt;
        // Roll into a shallow bank over half a second. Hold pitch and
        // heading to isolate the initial turn response at constant throttle.
        var turning=powered;
        for(int i=1;i<=60;i++){
            var angle=Bank(Math.Min(i,30)/3d)*Pitch(8);
            var f=Solve(angle,turning);
            var engine=(Vector3D)Vector3.Transform(-Vector3.UnitZ,angle)*throttle;
            turning+=dt*((f.Lift+f.Drag+engine)/mass+gravity);
        }
        check(turning.X>.75&&turning.Y>-.3&&turning.Y<.1,"shallow bank redirects velocity without sudden sink");
        Console.WriteLine($"10 degree bank after 1 s, 5 t: lateral {turning.X:F3} m/s, vertical {turning.Y:F3} m/s.");
        check((coast+thrust*(dt/mass)-powered).Length()<2e-6,"forward thrust balances drag and contributes vertical support");
        check(coast.Z>powered.Z && coast.Y<0 && coast.Y>-.05*g*dt,"cutting thrust keeps the wing load");
        var next=Solve(Pitch(8),coast);
        check(next.Lift.Y>.99*forces.Lift.Y,"continued lift next tick without thrust");
        Console.WriteLine($"Level 5 t: {3.6*trim:F2} km/h, {throttle:F0} N thrust, {forces.Lift.Y:F0} N wing lift on throttle cut.");

        // Trimmed unpowered glide. Solve L/D for the path angle and force balance
        // for airspeed. Integrate five seconds at 60 Hz with pitch held constant.
        double speed0=Balance((l,d)=>double.Hypot(l.Y,d.Z));
        var glide=Solve(Pitch(8),new Vector3D(0,0,-speed0));
        double gamma=Math.Atan2(glide.Drag.Z,glide.Lift.Y);
        var initial=new Vector3D(0,-speed0*Math.Sin(gamma),-speed0*Math.Cos(gamma));
        var velocity=initial;
        var position=Vector3D.Zero;
        for(int i=0;i<300;i++){
            var attitude=Pitch(8-gamma/Rad);
            Solve(attitude,velocity);
            velocity=(Vector3D)Step(attitude,velocity).LinearVelocity+gravity*dt;
            position+=velocity/60;
        }
        check((initial-velocity).Length()<.001 && position.Y<0,"five-second unpowered glide");
        check(Near(position.Z/position.Y,glide.Lift.Y/glide.Drag.Z,.0001),"glide ratio");
        Console.WriteLine($"Power off, 5 t: {3.6*speed0:F2} km/h, {-position.Z:F1} m forward, {-position.Y:F1} m descent, {position.Z/position.Y:F2} glide ratio.");

        // Locate the line of action in grid coordinates, then release pitch.
        // This symmetric pair starts in trim with no tail, gyro or control input.
        double trimPitch=8-gamma/Rad;
        var trimPose=Pitch(trimPitch);
        var untrimmed=Solve(trimPose,initial);
        var fy=Vector3D.Dot(untrimmed.Lift+untrimmed.Drag,(Vector3D)trimPose.GetUp());
        props.CenterOfMass=new Vector3(0,0,(float)(-untrimmed.Torque.X/fy));
        check(props.CenterOfMass.Z is >-1 and <0 && untrimmed.Torque.X>1000,"center of pressure in forward half");
        velocity=initial;
        double pitch=trimPitch;
        Vector3D rotation=default;
        for(int i=0;i<600;i++){
            var attitude=Pitch(pitch);
            Solve(attitude,velocity,omega:rotation,com:props.CenterOfMass);
            var body=Step(attitude,velocity,rotation);
            velocity=(Vector3D)body.LinearVelocity+gravity*dt;
            rotation=(Vector3D)body.AngularVelocity;
            pitch+=rotation.X*dt/Rad;
            check(Math.Abs(rotation.Y)+Math.Abs(rotation.Z)<1e-5,"mirrored wings stay balanced");
        }
        Console.WriteLine($"Free pitch, 10 s: COM Z {props.CenterOfMass.Z:F3} m, pitch drift {pitch-trimPitch:F4}°, velocity change {(velocity-initial).Length():F5} m/s.");
        check(Math.Abs(pitch-trimPitch)<.05 && (velocity-initial).Length()<.02,"free unpowered glide in pitch trim");
        var scale=WingFlow.Scales(Cruise,default,new(0,500,25),new(10000,0,0),new(0,.1,.005),new(2,0,0),dt);
        check(Near(scale.Linear,1) && scale.Angular<1,"rotation clamp does not cut translation");
        var random=new Random(123);
        double Rand()=>random.NextDouble()*2-1;
        for(int i=0;i<3000;i++){
            Vector3D motion=new(100*Rand(),100*Rand(),100*Rand()),spin=new(Rand(),Rand(),Rand());
            var force=Solve(Bank(180*Rand())*Pitch(90*Rand()),motion,omega:spin);
            Vector3D p=(force.Lift+force.Drag)*dt,t=force.Torque*dt;
            var dv=p/mass;
            var dw=t/3000;
            var factor=WingFlow.Scales(motion,spin,p,t,dv,dw,dt);
            double work=Vector3D.Dot(p*factor.Linear,motion+.5*factor.Linear*dv)+Vector3D.Dot(t*factor.Angular,spin+.5*factor.Angular*dw);
            check(double.IsFinite(work)&&work<=1e-6,"no numerical propulsion");
            check(Vector3D.Dot(motion,p)+Vector3D.Dot(spin,t)<=1e-5,"local airflow passivity");
            check(dv.Length()*factor.Linear<=100*dt+1e-6 && dw.Length()*factor.Angular<=15*dt+1e-6,"step limits");
            if(i<500){
                // Spherical inertia makes the energy independent of the test pose.
                var attitude=Bank(80*Rand())*Pitch(30*Rand());
                var rigid=new RigidBodyData{LinearVelocity=(Vector3)motion,AngularVelocity=(Vector3)spin};
                var inertia=new RigidBodyMassProperties{InvMass=.0002f,InvInertiaTensor=new Vector3(1f/12000),
                    InertiaMajorAxisRotation=Quaternion.Identity};
                var wind=new Vector3D(3,-2,7);
                double Energy(RigidBodyData b)=>5000*((Vector3D)b.LinearVelocity-wind).LengthSquared()+
                    12000*((Vector3D)b.AngularVelocity).LengthSquared();
                double prior=Energy(rigid);
                Solve(attitude,(Vector3D)rigid.LinearVelocity,"Glide",spacing:4,stroke:.75f,wind:wind,
                    omega:(Vector3D)rigid.AngularVelocity,deflection:.18f,differential:true);
                var step=default(AirStep);
                check(step.Apply(flow,inertia,GridPose(attitude,default),Center,(Vector3D)rigid.LinearVelocity-wind,
                    dt,ref rigid,out _)&&step.Steps is >=1 and <=8,"rotating partial wing under load");
                check(Energy(rigid)<=prior*1.000001,"total kinetic energy cannot increase through the substeps");
            }
        }
    }
}
#endif
