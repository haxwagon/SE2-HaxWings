using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Atmosphere;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Gravity;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Wind;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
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

namespace HaxWings.Game;
internal sealed partial class Actuator
{
    static readonly Guid Cloth=new("824e331b-a798-479e-9276-5d35dc02df35");
    long refill,radar,fabricCheck;
    int checkedStage=-1;
    double height=double.PositiveInfinity;
    float slow;
    sealed record Aim(Quaternion Rotation);
    volatile Aim aim=new(Quaternion.Identity);
    static (Vector3 Offset,Quaternion Rotation) CanopyPose(Actuator server)=>
        (new(.125f,.125f,.125f),server.aim.Rotation);
    static Quaternion Toward(Vector3 n){
        // The lines must leave the hatch on its exposed side. Keep the near
        // edge of a trailing brake chute above the surface of a level fuselage.
        if(n.Y<.52f){
            float horizontal=MathF.Sqrt(n.X*n.X+n.Z*n.Z);
            if(horizontal<.001f)return Quaternion.Identity;
            float radial=MathF.Sqrt(1-.52f*.52f)/horizontal;
            n=new(n.X*radial,.52f,n.Z*radial);
        }
        float scale=MathF.Sqrt(2*(1+Math.Clamp(n.Y,-1,1)));
        return new(n.Z/scale,0,-n.X/scale,scale*.5f);
    }
    double Clearance(IPhysics physics,Vector3D p,Vector3D direction,double limit,bool terrainOnly){
        using var hits=Keen.VRage.Library.Memory.Buffer.Inline4<SweepQueryHit>("HaxWings clearance");
        using var ray=RayCastArgs.CreateFromTo(p,p+direction*limit);
        physics.CastRay(hits,in ray,CollisionPreset.Default);
        double nearest=double.PositiveInfinity;
        foreach(var hit in hits){
            if(hit.Body==block.Entity.DEntity)continue;
            if(terrainOnly && hit.Body==Grid.Entity.DEntity)continue;
            nearest=Math.Min(nearest,(hit.Position-p).Length());
        }
        return nearest;
    }
    bool ClearFabric(IPhysics physics,WorldTransform pose,Vector3D origin,Quaternion rotation,int stage){
        var exit=origin+WorldTransform.TransformDirection(new Vector3D(0,.29,0),pose);
        double radius=FlightMath.Radius(spec.Large,stage);
        Vector3D Point(double x,double y,double z)=>origin+WorldTransform.TransformDirection(
            (Vector3D)Vector3.Transform(new Vector3((float)x,(float)y,(float)z),rotation),pose);
        bool Clear(Vector3D a,Vector3D b){
            var delta=b-a;
            return Clearance(physics,a,delta/delta.Length(),delta.Length(),false)>delta.Length();
        }
        var crown=Point(0,2.67*radius,0);
        if(!Clear(exit,crown))return false;
        var last=Point(radius,1.95*radius,0);
        for(int i=1;i<=12;i++){
            double a=i*Math.Tau/12;
            var rim=Point(radius*Math.Cos(a),1.95*radius,radius*Math.Sin(a));
            if(!Clear(exit,rim)||!Clear(last,rim)||!Clear(rim,crown))return false;
            last=rim;
        }
        return true;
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
    void Parachute(Session s,long time,float dt,int op,BlockSection.Ticket? ticket){
        if(op==10)altitude=0;
        if(op>=10050 && op<=15000){altitude=op-10000;radar=0;}
        if(op==3){altitude=0;action=0;Fraction=0;slow=0;refill=time+TimeSpan.TicksPerSecond*2;}
        bool creative=s.TryGet<IGameMode>()?.IsCreative(s.SessionComponents)==true;
        int count=spec.Large?12:4;
        var bag=block.Entity.Components.OfType<InventoryComponent>().FirstOrDefault();
        if(!Singleton<DefinitionManager>.Instance.TryGetDefinition<ItemDefinition>(Cloth,out var item))return;
        if(!creative && block.Functional && action==0 && bag!=null && time>=refill){
            refill=time+TimeSpan.TicksPerSecond;
            Reload(s,bag,item,count);
        }
        bool packed=creative || bag!=null && bag.CountItem(item)>=count;
        if(packed && message=="Supply construction components")message="";
        if(s.SessionComponents.Components.OfType<IPhysics>().FirstOrDefault() is not {} physics)return;
        var pose=block.Data.GetWorldTransform();
        var point=WorldTransform.Transform(new Vector3D(.125,.125,.125),pose);
        var grid=Grid.Data;
        var speed=grid.TryGet<RigidBodyData>(out var body)?(Vector3D)body.LinearVelocity:Vector3D.Zero;
        var wind=grid.TryGet<WindData>(out var flow)?(Vector3D)flow.Direction*flow.Speed:Vector3D.Zero;
        var relative=speed-wind;
        double v=relative.Length();
        var density=grid.TryGet<AirData>(out var air)?air.Density:0;
        bool automatic=false;
        if(action==0 && altitude>0 && grid.TryGet<GravityEffectData>(out var g) && g.GravitySum.Length()>.001){
            var down=(Vector3D)g.GravitySum/g.GravitySum.Length();
            double descent=Vector3D.Dot(speed,down);
            if(descent>1 && time>=radar){
                radar=time+TimeSpan.TicksPerMillisecond*100;
                height=Clearance(physics,point,down,altitude+25,true);
                automatic=FlightMath.Deploy(altitude,height,descent,v,density);
            }
        }
        if((action==1||op==1||automatic)&&v>.5)
            aim=new(Toward((Vector3)WorldTransform.TransformDirectionInv(relative*(-1/v),pose)));
        if(action==0 && (op==1||automatic)){
            if(!block.Functional)message="Check power";
            else if(!packed)message="Supply construction components";
            else if(density<=.001 || v<=2)message="Need air and motion";
            else if(!ClearFabric(physics,pose,point,aim.Rotation,0)||
                    !ClearFabric(physics,pose,point,aim.Rotation,1)||
                    !ClearFabric(physics,pose,point,aim.Rotation,2))message="Hatch or canopy blocked";
            else{
                if(!creative)bag!.RemoveItemByDef(item,count);
                action=1;message="";slow=0;checkedStage=0;fabricCheck=time+TimeSpan.TicksPerMillisecond*100;
            }
        }
        if(action==1){
            Fraction=FlightMath.Advance(Fraction,1,dt,spec.Large?2f:1.3f);
            int stage=FlightMath.Stage(Fraction);
            if(time>=fabricCheck||stage!=checkedStage){
                checkedStage=stage;
                fabricCheck=time+TimeSpan.TicksPerMillisecond*100;
                if(!ClearFabric(physics,pose,point,aim.Rotation,stage)){
                    altitude=0;action=0;Fraction=0;slow=0;message="Canopy snagged · cut away";
                    refill=time+TimeSpan.TicksPerSecond*2;
                }
            }
            slow=speed.Length()<1.5?slow+dt:0;
            if(slow>2){Fraction=0;action=0;slow=0;refill=time+TimeSpan.TicksPerSecond*2;}
        }
        if(ticket!=null){
            ticket.Primary=altitude;
            string trigger=altitude==0?"Auto off":$"Auto below {altitude} m on descent";
            string state=action==1?$"Open · {Fraction:P0}":creative?"Ready · Creative":
                $"{(packed?"Ready":"Repacking")} · {bag?.CountItem(item)??0}/{count} construction components";
            ticket.State=state+"   •   "+trigger+"   "+message;
        }
    }
}
