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
    public static void Declare()=>flight=Feature.Define("Atmospheric wings",f=>
        f.Postfix(typeof(Scene),"Tick",typeof(Hooks),nameof(Simulate),args:[typeof(bool)]));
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
        readonly Dictionary<CubeGridComponent,List<(CubeBlockComponent,Profile)>> installed=new();
        readonly Queue<CubeGridComponent> pending=new();
        int reported;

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
                        grid.Data.TryGet<AirData>(out var air) && air.Density>0)pending.Enqueue(grid);
                foreach(var grid in installed.Keys.ToArray())
                    if(!Valid(grid) || !grid.Data.TryGet<AirData>(out var a) || !(a.Density>0))installed.Remove(grid);
            }
            if(pending.TryDequeue(out var g) && Valid(g)){
                var list=new List<(CubeBlockComponent,Profile)>();
                foreach(var b in g.CubeBlockStorage.GetAllCubeBlocks())
                    if(b!=null && !b.IsDestroyed &&
                        (Profile.All.TryGetValue(b.Definition.Guid,out var p)||Hardware.All.ContainsKey(b.Definition.Guid)))list.Add((b,p));
                if(list.Count==0)installed.Remove(g);
                else installed[g]=list;
                int count=installed.Values.Sum(l=>l.Count);
                if(count!=reported){reported=count;Log.Write($"Atmospheric wing panels detected: {count}");}
            }
            foreach(var (grid,panels) in installed)
                if(Valid(grid))Apply(grid,panels,dt);
        }
    }

    static void Apply(CubeGridComponent grid,List<(CubeBlockComponent,Profile)> panels,double dt)
    {
        var data=grid.Data;
        if(!data.TryGet<AirData>(out var air) || !(air.Density>0) ||
            !data.TryGet<RigidBodyMassProperties>(out var mass) || !(mass.InvMass>0) ||
            !data.TryGet<RigidBodyData>(out var initial))return;
        var wind=Vector3D.Zero;
        if(data.TryGet<WindData>(out var flow))wind=(Vector3D)flow.Direction*flow.Speed;
        var pose=data.GetWorldTransform();
        var center=WorldTransform.Transform(mass.CenterOfMass,pose);
        var body=initial;
        bool changed=false;
        foreach(var (b,p) in panels){
            if(!grid.Entity.Scene.IsEntityAlive(b.Entity.DEntity) || b.IsDestroyed || b.Grid!=grid || b.BuildProgress<1)continue;
            var transform=b.Data.GetWorldTransform();
            var front=WorldTransform.TransformDirection(new Vector3D(0,0,-1),transform);
            var up=WorldTransform.TransformDirection(new Vector3D(0,1,0),transform);
            Vector3D Speed(Vector3D point)=>(Vector3D)initial.LinearVelocity+Vector3D.Cross((Vector3D)initial.AngularVelocity,point-center)-wind;
            void Push(Vector3D at,Vector3D impulse){
                if(!(impulse.LengthSquared()>1e-12)||!double.IsFinite(impulse.LengthSquared()))return;
                body.ApplyImpulseAt(mass,pose,at,(Vector3)impulse);
                changed=true;
            }
            void Lift(double area,double x,double z,bool symmetric,double angle=0,double y=0){
                if(area<=0)return;
                var at=WorldTransform.Transform(new Vector3D(.125+x,.125+y,.125+z),transform);
                var v=Speed(at);
                var nose=front*Math.Cos(angle)+up*Math.Sin(angle);
                var normal=up*Math.Cos(angle)-front*Math.Sin(angle);
                var force=Airfoil.Force(air.Density,area,symmetric,Vector3D.Dot(v,nose),Vector3D.Dot(v,normal));
                Push(at,(nose*force.Forward+normal*force.Up)*dt);
            }
            if(!Equipment.active.TryGetValue(b.Entity,out var drive))continue;
            if(p.Area>0){
                double blade=drive.Spec.BladeDepth*drive.Spec.BladeSpan;
                Lift(p.Area,p.X,p.Z,p.Symmetric);
                Surface(drive.Spec,drive.Surface,blade,0);
                continue;
            }
            void Surface(Device wing,float deflection,double area,double x){
                // Hinge rotates the metal through the full angle. The local flow
                // turns less sharply because the airfoil ahead guides it.
                double r=wing.BladeDepth*.25;
                Lift(area,x,wing.Hinge+r*Math.Cos(deflection),true,.65*deflection,-r*Math.Sin(deflection));
            }
            var spec=drive.Spec;
            float fraction=drive.Fraction;
            if(spec.Gear){
                var hub=spec.Hub(fraction);
                var at=WorldTransform.Transform((Vector3D)hub,transform);
                var v=Speed(at);
                double cdArea=spec.Scale*spec.Scale*(.05+(spec.FixedGear?0:.07*spec.Opening(fraction))+.09*spec.Wheels*spec.Stroke(fraction));
                Push(at,v*(-.5*air.Density*cdArea*v.Length()*dt));
            }else if(spec.Chute){
                if(fraction<=0)continue;
                var at=WorldTransform.Transform(new Vector3D(.125,.125,.125),transform);
                var velocity=Speed(at);
                double speed=velocity.Length();
                if(speed>.01){
                    double drag=FlightMath.Drag(air.Density,speed,spec.Large,fraction);
                    Push(at,velocity*(-Math.Min(drag*dt/speed,.25/mass.InvMass)));
                }
            }else{
                for(int j=1;j<=spec.Sections;j++){
                    var part=spec.Panel(j,fraction);
                    Lift(part.Area,part.Center,part.Quarter,false);
                    double area=spec.BladeArea(j,fraction);
                    Surface(spec,drive.Surface,area,spec.Side*(j*.426+.025)*spec.Extension(fraction));
                }
            }
        }
        if(!changed)return;
        var dv=body.LinearVelocity-initial.LinearVelocity;
        var dw=body.AngularVelocity-initial.AngularVelocity;
        double factor=Math.Max(1,Math.Max(dv.Length()/(100*dt),dw.Length()/(15*dt)));
        if(!double.IsFinite(factor))return;
        body.LinearVelocity=initial.LinearVelocity+dv/(float)factor;
        body.AngularVelocity=initial.AngularVelocity+dw/(float)factor;
        ref var handle=ref data.TryGetWritePtr<RigidBodyData>();
        if(!Unsafe.IsNullRef(ref handle))handle=body;
    }
}
