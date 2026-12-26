using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.VRage.Voxels.Components;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Atmosphere;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Gravity;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Wind;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.Gravity;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Components;
using Keen.VRage.Physics.Data;
using Keen.VRage.Physics.Queries;
using SE2Core;

namespace HaxWings.Game;
internal sealed partial class Actuator
{
    static readonly Guid Cloth=new("824e331b-a798-479e-9276-5d35dc02df35");
    long refill,radar,doorCheck;
    bool covered;
    double height=double.PositiveInfinity;
    float slow;
    sealed record Aim(Quaternion Rotation);
    volatile Aim aim=new(Quaternion.Identity);
    static (Vector3 Offset,Quaternion Rotation) CanopyPose(Actuator server)=>
        (new(.125f,.125f,.125f),server.aim.Rotation);
    bool DoorCovered(){
        var up=Base6Directions.GetIntVector(block.BlockOrientation.TransformDirection(Base6Directions.Direction.Up));
        var (lo,hi)=Device.HatchLayer(block.AABB.Min,block.AABB.Max,up);
        for(int z=lo.Z;z<=hi.Z;z++)
        for(int y=lo.Y;y<=hi.Y;y++)
        for(int x=lo.X;x<=hi.X;x++){
            var cell=new Vector3I(x,y,z);
            if(Grid.GetBlock(cell) is not {} other || other==block.Entity)continue;
            if(!covered)Log.Write($"Chute {block.Entity.DEntity} door covered at {cell} by {other.DEntity}");
            return true;
        }
        return false;
    }
    double Clearance(IPhysics physics,Vector3D p,Vector3D direction,double limit){
        using var hits=Keen.VRage.Library.Memory.Buffer.Inline4<SweepQueryHit>("HaxWings clearance");
        var ray=RayCastArgs.CreateFromTo(p,p+direction*limit);
        try{
            ray.IgnoredEntities.Add(Grid.Entity.DEntity);
            foreach(var member in Grid.GetAllGridsInShip())
                if(member!=Grid.Entity)ray.IgnoredEntities.Add(member.DEntity);
            physics.CastRay(hits,in ray,CollisionPreset.Default);
        }finally{ray.Dispose();}
        double nearest=double.PositiveInfinity;
        foreach(var hit in hits){
            if(hit.Body==block.Entity.DEntity)continue;
            if(hit.Body==Grid.Entity.DEntity)continue;
            nearest=Math.Min(nearest,(hit.Position-p).Length());
        }
        return nearest;
    }
    double GroundHeight(Session s,IPhysics physics,Vector3D point,ref Vector3D down){
        // Terrain far below the ship may not have streamed into physics yet.
        // Sample the planet shape as well as nearby external landing decks.
        double terrain=double.PositiveInfinity;
        var tracker=s.SessionComponents.Components.OfType<PlanetTrackerSessionComponent>().FirstOrDefault();
        if(tracker?.TryGetClosestPlanet(point) is {} hit && !hit.Item1.Lifetime.IsInvalidOrExpired){
            var planet=hit.Item1;
            var local=(Vector3)WorldTransform.TransformInv(point,planet.Transform);
            var inward=planet.Transform.Position-point;
            if(inward.LengthSquared()>1){
                down=inward/inward.Length();
                if(planet.Component.QuerySurfacePosition(local,out Vector3 surface,0,true))
                    terrain=Math.Max(0,local.Length()-surface.Length());
            }
        }
        if(!(down.LengthSquared()>.5))return double.PositiveInfinity;
        // Leave room for more than two 100 ms samples at 300 m/s.
        double deck=Clearance(physics,point,down,altitude+100);
        return Math.Min(terrain,deck);
    }

    void Reload(Session session,InventoryComponent bag,ItemDefinition item,int count){
        if(bag.CountItem(item)>=count)return;
        // Use the same filtered, incoming route as a conveyor pull. Limit the
        // source to cargo on this ship. Never drain another packed hatch.
        foreach(var inv in ConveyorSystemComponent.IterateReachableInventories(bag,item,false,false)){
            if(inv==bag || inv.Entity.TryGet<CubeBlockComponent>() is not {} owner || owner.Grid!=Grid ||
                Hardware.All.ContainsKey(owner.Definition.Guid)||!Permitted(session,owner))continue;
            for(int i=0;i<inv.Items.Length;i++){
                var stack=inv.Items[i];
                if(stack.Definition.Guid!=Cloth||stack.MetaData!=null)continue;
                var take=FixedPoint.Min(stack.Amount,count-bag.CountItem(item));
                if(take>0)inv.TransferByIdx(bag,i,0,take,allowPartial:false);
                return;
            }
        }
    }
    internal ChuteStatus ChuteState { get; private set; }
    string lastReason="";
    bool? lastCreative;
    int lastAltitude=-1;
    void Parachute(Session s,long time,float dt,int op,BlockSection.Ticket? ticket){
        var trigger=new AutoChute(altitude,mode==AutoChute.ArmedCode).Command(op);
        if(op==10||op==3||op is >=10050 and <=15000){
            radar=0;
            height=double.PositiveInfinity;
        }
        altitude=trigger.Height;
        if(op==3){action=0;Fraction=0;slow=0;refill=time+TimeSpan.TicksPerSecond*2;}
        var game=s.TryGet<IGameMode>();
        var identity=s.SessionComponents.Components.OfType<IdentitiesSessionComponent>().FirstOrDefault();
        bool creative=game!=null && (game.IsCreative(Grid.Entity) ||
            identity!=null && identity.LocalIdentity.IsValid() && game.IsCreative(identity.LocalIdentity));
        int count=spec.CanopySpec.Cost;
        ItemDefinition? item=null;
        InventoryComponent? bag=null;
        bool packed=creative;
        if(!creative && Singleton<DefinitionManager>.Instance.TryGetDefinition<ItemDefinition>(Cloth,out item)){
            bag=block.Entity.Components.OfType<InventoryComponent>().FirstOrDefault();
            if(block.Functional && action==0 && bag!=null && time>=refill){
                refill=time+TimeSpan.TicksPerSecond;
                Reload(s,bag,item,count);
            }
            packed=bag!=null && bag.CountItem(item)>=count;
        }
        if(packed && message=="Supply construction components" || block.Functional && message=="Check power")message="";
        var grid=Grid.Data;
        var pose=block.Data.Get<RelativeTransform>()*grid.GetWorldTransform();
        var point=WorldTransform.Transform(new Vector3D(.125,.125,.125),pose);
        var speed=grid.TryGet<RigidBodyData>(out var body)?(Vector3D)body.LinearVelocity:Vector3D.Zero;
        var wind=grid.TryGet<WindData>(out var flow)?(Vector3D)flow.Direction*flow.Speed:Vector3D.Zero;
        var relative=speed-wind;
        double v=relative.Length();
        var density=grid.TryGet<AirData>(out var air)?air.Density:0;
        // Terminal and toolbar Deploy go straight to the hatch, even with
        // auto off, after a cut, or when the ground probe is unavailable.
        bool manual=op==1;
        bool automatic=false;
        if(action==0 && !manual && op!=3 && altitude>0 && time>=radar &&
           s.SessionComponents.Components.OfType<IPhysics>().FirstOrDefault() is {} physics){
            radar=time+TimeSpan.TicksPerMillisecond*100;
            var down=grid.TryGet<GravityEffectData>(out var g)?(Vector3D)g.GravitySum:Vector3D.Zero;
            if(down.LengthSquared()>1e-8)down/=down.Length();
            height=GroundHeight(s,physics,point,ref down);
            trigger=trigger.Sample(height);
            automatic=trigger.Deploy(height,Vector3D.Dot(speed,down),v,density);
        }
        // Check the closed door for the terminal and status lights, and always
        // take a fresh reading at launch before spending any components.
        if(action==0 && (time>=doorCheck || manual || automatic || op==3)){
            covered=DoorCovered();
            doorCheck=time+TimeSpan.TicksPerMillisecond*250;
        }
        const string obstruction="Block directly above hatch";
        if(action==0 && covered)message=obstruction;
        else if(message==obstruction)message="";
        if(action==0 && (manual||automatic)){
            var hatch=new ChuteStatus(packed,trigger.Armed,false,covered||!block.Functional);
            if(manual?hatch.ManualReady:hatch.AutoReady){
                if(!creative){bag!.RemoveItemByDef(item!,count);packed=bag.CountItem(item!)>=count;}
                aim=new(Quaternion.Identity);action=1;message="";slow=0;
            }else if(!covered)message=!block.Functional?"Check power":"Supply construction components";
        }
        if(action==1){
            trigger=new(altitude,false);
            Fraction=FlightMath.Advance(Fraction,1,dt,spec.CanopySpec.Seconds);
            if(v>.5){
                var trail=(Vector3)WorldTransform.TransformDirectionInv(relative*(-1/v),pose);
                aim=new(Device.CanopyRotation(trail,Fraction));
            }
            slow=speed.Length()<.1?slow+dt:0;
            if(slow>2){Fraction=0;action=0;slow=0;refill=time+TimeSpan.TicksPerSecond*2;}
        }
        mode=trigger.Armed?AutoChute.ArmedCode:0;
        var state=new ChuteStatus(packed,trigger.Armed,action==1,!block.Functional||message.Length>0);
        if(lastAltitude!=altitude||lastCreative!=creative||ChuteState!=state||lastReason!=message||op!=0){
            Log.Write($"Chute {spec.Size} {block.Entity.DEntity}: {state}, creative {creative}, setting {altitude} m, ground {height:F1} m, air {density:F3}, speed {v:F1}, op {op}, automatic {automatic}, {message}");
            lastCreative=creative;lastAltitude=altitude;lastReason=message;
        }
        ChuteState=state;
        if(ticket!=null){
            ticket.Primary=altitude;
            string gate=altitude==0?"Auto off":action==1?$"Auto {altitude} m":
                trigger.Armed?$"Auto armed at {altitude} m":$"Auto · climb above {altitude} m to arm";
            string supply=creative?"Creative ∞":packed?"Packed":item==null?"Supply unavailable":
                $"Repacking · {bag?.CountItem(item)??0}/{count} components";
            if(creative && action==0)supply="Packed · "+supply;
            string status=action==1?$"Open · {Fraction:P0}":!block.Functional?"Check power":message;
            string agl=altitude==0||action==1?"":double.IsFinite(height)?$" · {height:F0} m AGL":" · No ground reading";
            ticket.State=action==1?$"{status} · {gate}":$"{supply} · {gate}{agl}"+(status.Length>0?"\n"+status:"");
        }
    }
}
