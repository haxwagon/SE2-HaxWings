using System.Runtime.CompilerServices;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Atmosphere;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Wind;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.VRage.Core.Game.GameSystems.Gravity;
using Keen.Game2.Simulation.Utils;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.GameTimes;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Multiplayer;
using Keen.VRage.Multiplayer.SecureIds;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Components;
using Keen.VRage.Physics.Data;
using SE2Core;

namespace HaxWings.Game;

[FeatureDeclarations]
internal static class Hooks
{
    static Feature flight=null!;
    static readonly ConditionalWeakTable<Session,Fleet> fleets=new();
    public static void Declare(){
        flight=Feature.Define("Atmospheric wings",f=>
            f.Postfix(typeof(Scene),"Tick",typeof(Hooks),nameof(Simulate),args:[typeof(bool)]));
        LiftWarning.Declare(flight);
        VelocityMarker.Declare();
    }
    public static void Tick(){ }
    static void Simulate(Scene __instance)
    {
        try{
            var s=Sessions.Server;
            if(s==null || Sessions.Client==null || s.Scene!=__instance || !__instance.IsCurrentThreadDCS() ||
                s.IsUnloading || !flight.On || s.TryGet<ILoadingPhase>()?.SyncLoading==true)return;
            var clock=s.Get<IGameTime>();
            if(clock.DeltaTime!=UpdateTime.TIME_PER_FRAME)return;
            fleets.GetValue(s,_=>new()).Step(s,clock.FrameTime.Ticks,clock.DeltaTime.TotalSeconds);
        }catch(Exception e){Feature.HookFailed(typeof(Hooks),nameof(Simulate),e);}
    }

    sealed class Fleet
    {
        long last=-1,next;
        readonly Dictionary<CubeGridComponent,(List<(CubeBlockComponent,Profile)> Panels,int WingCount)> installed=new();
        readonly Queue<CubeGridComponent> pending=new();
        int reported;
        readonly WingFlow wings=new();

        internal void Step(Session s,long frame,double dt)
        {
            if(frame==last)return;
            if(frame<last)next=0;
            last=frame;
            if(frame<next && installed.Count==0 && pending.Count==0)return;
            var ids=s.SessionComponents.Components.OfType<IdentitiesSessionComponent>().FirstOrDefault();
            var local=s.TryGet<IInProcessClientProvider>();
            var permissions=s.SessionComponents.Components.OfType<PermissionsSessionComponent>().FirstOrDefault();
            if(ids==null || local==null || permissions==null || !ids.LocalIdentity.IsValid() ||
                !s.SessionComponents.Components.OfType<SinglePlayerSecureEntityIdsSessionComponent>().Any() ||
                ids.TryGetClientFromIdentity(ids.LocalIdentity)!=local.LocalClientId ||
                ids.GetClientIds().Any(id=>id!=local.LocalClientId)){
                installed.Clear();pending.Clear();return;
            }
            bool Valid(CubeGridComponent g)=>s.Scene.IsEntityAlive(g.Entity.DEntity) && !g.GridClosing &&
                permissions.IsOwner(g.Entity,ids.LocalIdentity);
            if(frame>=next && pending.Count==0){
                next=frame+TimeSpan.TicksPerSecond;
                foreach(var entity in s.GetEntitiesOfType<CubeGridComponent>())
                    if(entity.TryGet<CubeGridComponent>() is {} grid && Valid(grid) &&
                        grid.Data.TryGet<AirData>(out var air) && air.Density>0){
                        VelocityMarker.Observe(grid.Entity);
                        pending.Enqueue(grid);
                    }
                foreach(var grid in installed.Keys.ToArray())
                    if(!Valid(grid) || !grid.Data.TryGet<AirData>(out var a) || !(a.Density>0))installed.Remove(grid);
            }
            if(pending.TryDequeue(out var g) && Valid(g)){
                var list=new List<(CubeBlockComponent,Profile)>();
                int wingsFound=0;
                foreach(var b in g.CubeBlockStorage.GetAllCubeBlocks()){
                    if(b==null || b.IsDestroyed || !Hardware.All.TryGetValue(b.Definition.Guid,out var device))continue;
                    Profile.All.TryGetValue(b.Definition.Guid,out var p);
                    if(p.Area>0 || device.Glider)wingsFound++;
                    list.Add((b,p));
                }
                if(list.Count==0)installed.Remove(g);
                else installed[g]=(list,wingsFound);
                int count=installed.Values.Sum(l=>l.WingCount);
                if(count!=reported){reported=count;Log.Write($"Atmospheric wing panels detected: {count}");}
            }
            foreach(var (grid,panels) in installed)
                if(Valid(grid))LiftWarning.Publish(grid.Entity,Apply(grid,panels.Panels,dt,frame,wings));
        }
    }

    static Vector3D Apply(CubeGridComponent grid,List<(CubeBlockComponent,Profile)> panels,double dt,long frame,WingFlow wings)
    {
        var data=grid.Data;
        if(!data.TryGet<AirData>(out var air) || !(air.Density>0) ||
            !data.TryGet<RigidBodyMassProperties>(out var mass) || !(mass.InvMass>0) ||
            !data.TryGet<RigidBodyData>(out var initial))return default;
        var wind=Vector3D.Zero;
        if(data.TryGet<WindData>(out var flow))wind=(Vector3D)flow.Direction*flow.Speed;
        var pose=data.GetWorldTransform();
        var center=WorldTransform.Transform(mass.CenterOfMass,pose);
        wings.Begin(pose,center,(Vector3D)initial.LinearVelocity,(Vector3D)initial.AngularVelocity,wind,air.Density);
        var step=default(AirStep);
        foreach(var (b,p) in panels){
            if(!grid.Entity.Scene.IsEntityAlive(b.Entity.DEntity) || b.IsDestroyed || b.Grid!=grid || b.BuildProgress<1)continue;
            Equipment.active.TryGetValue(b.Entity,out var drive);
            if(!Hardware.All.TryGetValue(b.Definition.Guid,out var spec))continue;
            var mount=b.Data.Get<RelativeTransform>();
            if(p.Area>0 || spec.Glider){
                // The wing still flies with no engine or control actuator.
                // Only deployed glider area contributes.
                wings.Add(mount,p,spec,drive?.Fraction??0,drive?.Surface??0);
                continue;
            }
            if(drive==null)continue;
            var transform=mount*pose;
            float fraction=drive.Fraction;
            if(spec.Gear){
                var hub=spec.Hub(fraction);
                var at=WorldTransform.Transform((Vector3D)hub,transform);
                var v=wings.Speed(at);
                double cdArea=spec.Scale*spec.Scale*(.05+(spec.FixedGear?0:.07*spec.Opening(fraction))+.09*spec.Wheels*spec.Stroke(fraction));
                step.Push(mass,pose,center,at,v*(-.5*air.Density*cdArea*v.Length()*dt));
            }else if(spec.Chute){
                if(fraction<=0)continue;
                var at=WorldTransform.Transform(new Vector3D(.125,.125,.125),transform);
                var velocity=wings.Speed(at);
                double speed=velocity.Length();
                if(speed>.01){
                    double canopyDrag=FlightMath.Drag(air.Density,speed,spec.Large,fraction);
                    step.Push(mass,pose,center,at,velocity*(-Math.Min(canopyDrag*dt/speed,.25/mass.InvMass)));
                }
            }
        }
        var airspeed=(Vector3D)initial.LinearVelocity-wind;
        var body=initial;
        if(!step.Apply(wings,mass,pose,center,airspeed,dt,ref body,out var scale))return default;
        ref var handle=ref data.TryGetWritePtr<RigidBodyData>();
        if(Unsafe.IsNullRef(ref handle))return default;
        handle=body;
        var applied=step.Lift*mass.InvMass;
        if(wings.Area>0)
            TraceFlight(grid,frame,dt,wings,airspeed,applied,step.Drag,scale,1/mass.InvMass,air.Density,
                step.Steps,((airspeed+(Vector3D)(body.LinearVelocity-initial.LinearVelocity)).Length()-airspeed.Length())/dt);
        return applied;
    }

    sealed class FlightTrace { internal long Next; internal int Count; internal bool Thrust; }
    static readonly ConditionalWeakTable<CubeGridComponent,FlightTrace> traces=new();
    static void TraceFlight(CubeGridComponent grid,long frame,double dt,WingFlow wings,Vector3D airspeed,Vector3D lift,double drag,(double Linear,double Angular) scale,double kg,double density,int steps,double aeroRate)
    {
        if(airspeed.LengthSquared()<25)return;
        var trace=traces.GetValue(grid,static _=>new());
        if(trace.Count>=600)return;
        var data=grid.Data;
        // SE2 supplies a grid-local impulse for this tick. This is diagnostic
        // only. Applying it here would double the game's own thrust.
        bool thrust=data.TryGet<ActiveThrustData>(out var active)&&active.ComputedThrustPerFrame.LengthSquared()>.0001;
        if(frame<trace.Next && thrust==trace.Thrust)return;
        trace.Next=frame+TimeSpan.TicksPerSecond/(wings.SideSpeed>airspeed.Length()*.2?5:1);
        trace.Thrust=thrust;
        trace.Count++;
        var engine=thrust?WorldTransform.TransformDirection((Vector3D)active.ComputedThrustPerFrame,data.GetWorldTransform())/dt:Vector3D.Zero;
        var g=data.TryGet<GravityEffectData>(out var gravity)?(Vector3D)gravity.GravitySum:Vector3D.Zero;
        var up=g.LengthSquared()>1e-8?-g/g.Length():Vector3D.Zero;
        var right=Vector3D.Cross(airspeed,up);
        var side=right.LengthSquared()>1e-8?Vector3D.Dot(lift,right/right.Length()):0;
        var omega=data.Get<RigidBodyData>().AngularVelocity;
        Log.Write($"Flight {trace.Count}: mass {kg:F0} kg, air {airspeed.Length()*3.6:F1} km/h, wing flow {wings.EffectiveSpeed*3.6:F1} km/h, density {density:F3} kg/m³, area {wings.Area:F2} m², " +
            $"thrust {engine.Length():F0} N (vertical {Vector3D.Dot(engine,up):F0}), dampeners {data.Has<DampeningData>()}, lift {lift.Length():F2} m/s², " +
            $"vertical {Vector3D.Dot(lift,up):F2}, right {side:F2}, wing drag {drag:F0} N, linear/rotation scales {scale.Linear:F2}/{scale.Angular:F2}, "+
            $"forward {wings.ForwardSpeed:F1}, lateral RMS {wings.SideSpeed:F1}, climb {Vector3D.Dot(airspeed,up):F1} m/s, heading rate about gravity {Vector3D.Dot((Vector3D)omega,up)*180/Math.PI:F1} deg/s, "+
            $"aero speed change {aeroRate:F2} m/s², gravity along path {Vector3D.Dot(g,airspeed)/airspeed.Length():F2} m/s², {steps} substeps");
    }
}
