using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Components;
using Keen.VRage.Physics.Data;
using Keen.VRage.Physics.Queries;
using SE2Core;

namespace HaxWings.Game;

internal sealed partial class Actuator
{
    volatile float steering,spin,compression;
    int forwardDegrees;
    bool weightOnWheel;
    int gearSamples;
    long nextGearSample;
    void Wheels(Session s,int op,float dt,BlockSection.Ticket? ticket){
        if(spec.VerticalGear && ticket!=null &&
           Interlocked.Exchange(ref ticket.RequestForward,int.MinValue) is >=-180 and <=180 and var degrees){
            forwardDegrees=degrees;
            message="";
        }
        if(ticket!=null && Interlocked.Exchange(ref ticket.RequestedLength,-1) is >=0 and <=100 and var requested){
            lengthPercent=requested;
            if(action==0 && (spec.FixedGear||Fraction>=Device.Deployed))action=1;
            message="";
        }
        mode=spec.GearSetting(mode,op);
        if(op is >=1 and <=3)action=op==1?1:op==3?-1:0;
        float request=0;
        bool braking=(mode&1)!=0;
        var data=Grid.Data;
        float speed=data.TryGet<RigidBodyData>(out var rb)?rb.LinearVelocity.Length():0;
        if(data.TryGet<ControlData>(out var control)){
            var reference=data.TryGet<ControlReferenceOrientation>(out var orientation)?orientation.Orientation:Quaternion.Identity;
            var move=Vector3.Transform(control.Movement,Quaternion.Conjugate(reference));
            request=-move.X;
            braking|=move.Z>.1f;
        }
        if(weightOnWheel&&action!=0){action=0;message="Wheel loaded · unload and command motion again";}
        float target=action>0?spec.LowerLimit(lengthPercent):action<0?0:Fraction;
        // Center for the bay before folding. The configured heading is the
        // steering neutral even when pilot steering is turned off.
        float neutral=spec.ForwardYaw(Fraction,forwardDegrees);
        bool moving=target!=Fraction;
        float aim=moving||spec.Fold(Fraction)<1?0:neutral+spec.Steering(request,speed,mode);
        float turn=Device.TurnToward(steering,aim,dt);
        float duration=spec.FixedGear?.95f:spec.SwingOut?4.75f:3.5f;
        float next=block.Functional&&steering==0?FlightMath.Advance(Fraction,target,dt,duration):Fraction;
        if(next!=Fraction||turn!=steering){
            if(shape!.Move(next,true,turn,compression)){
                Fraction=next;steering=turn;
                if(message.StartsWith("Blocked",StringComparison.Ordinal))message="";
            }else{action=0;message="Blocked · "+shape.Blocker;}
        }
        if(Fraction==target)action=0;
        weightOnWheel=false;
        float loaded=spec.Fold(Fraction)>.85f?Contact(s,dt,braking):0;
        compression=FlightMath.Shock(compression,loaded,dt);
        shape!.Move(Fraction,false,steering,compression);
        if(ticket!=null){
            ticket.Primary=(mode&1)!=0?0:1;
            ticket.Secondary=spec.Steers(mode)?0:1;
            ticket.Length=lengthPercent;
            ticket.Forward=forwardDegrees;
            ticket.Motion=action>0?0:action<0?2:Fraction==0?2:spec.AtLength(Fraction,lengthPercent)?0:1;
            var position=spec.FixedGear||Fraction>=Device.Deployed?
                $"{(spec.FixedGear?"Fixed":"Down")} · {(spec.RadiusToAxle+spec.Reach(Fraction))*spec.Scale:0.###} / {spec.MaxLength:0.##} m":
                Fraction==0?"Stowed":Fraction<=.25f?$"Doors {spec.Opening(Fraction):P0}":spec.Fold(Fraction)==0?"Swinging carrier":$"Leg {spec.Fold(Fraction)*90:F0}°";
            var heading=spec.Steers(mode)?"Steering on":"Steering off";
            if(spec.VerticalGear && Fraction>=Device.Deployed)
                heading+=$" · Facing {-Device.YawDelta(0,steering)*180/MathF.PI:0}°";
            else if(spec.Steers(mode))heading+=$" · {steering*57.296f:F0}°";
            ticket.State=$"{position} · {heading} · {(braking?"Brake":"Free roll")}\n"+
                (block.Functional?(weightOnWheel?$"Shock {compression/.09f:P0}   ":"")+message:"Check power");
        }
    }

    // Sweep the entire tire from above its uncompressed axle. A center ray
    // misses the leading tread at seams and hits a bump too late at speed.
    double SweepTire(IPhysics physics,Vector3D hub,Quaternion frame,Vector3D up,Vector3D ahead,
        out SweepQueryHit closest){
        closest=default;
        double depth=0,raise=.16*spec.Scale;
        var axle=(Vector3D)frame.GetRight();
        var query=new ColliderCastArgs{
            Transform=new WorldTransform(hub+up*raise,frame),
            Direction=(Vector3)(ahead-up*(raise+.004)),
            Collider=shape!.Tread!
        };
        try{
            query.IgnoredEntities.Add(Grid.Entity.DEntity);
            query.IgnoredEntities.Add(block.Entity.DEntity);
            using var hits=Keen.VRage.Library.Memory.Buffer.Inline4<SweepQueryHit>("HaxWings rolling tread");
            physics.CastCollider(hits,in query,CollisionPreset.Default);
            foreach(var hit in hits){
                if(hit.Body==Grid.Entity.DEntity || hit.Body==block.Entity.DEntity)continue;
                var n=(Vector3D)hit.Normal;
                double contact=FlightMath.TireDepth(spec.TireRadius,spec.HalfTread,Vector3D.Dot(axle,n),
                    Vector3D.Dot(hub+ahead-hit.Position,n),Vector3D.Dot(n,up));
                if(contact>depth){depth=contact;closest=hit;}
            }
        }finally{query.Dispose();}
        return depth;
    }

    float Contact(Session s,float dt,bool brake){
        var data=Grid.Data;
        if(!(dt>0) || !data.TryGet<RigidBodyMassProperties>(out var mass)||!(mass.InvMass>0)||
            !data.TryGet<RigidBodyData>(out var rb)||s.SessionComponents.Components.OfType<IPhysics>().FirstOrDefault() is not {} physics)return 0;
        var parent=data.GetWorldTransform();
        var pose=block.Data.Get<RelativeTransform>()*parent;
        var up=WorldTransform.TransformDirection(new Vector3D(0,1,0),pose);
        double verticalTravel=Math.Max(.5,Vector3.Transform(Vector3.UnitY,spec.Leg(Fraction)).Y);
        int legs=Math.Max(1,Equipment.active.Values.Count(a=>a.Spec.Gear&&a.Grid==Grid&&a.Spec.Fold(a.Fraction)>.85f));
        float loaded=0;
        double rolling=0;int touching=0;
        for(int i=0;i<spec.Wheels;i++){
            var (offset,rotation)=spec.GearPose(i,Fraction,steering,compression);
            offset.Y-=compression*(float)verticalTravel*spec.Scale;
            var axle=WorldTransform.TransformDirection((Vector3D)rotation.GetRight(),pose);
            var hub=WorldTransform.Transform((Vector3D)offset,pose);
            var frame=pose.Orientation*rotation;
            double depth=SweepTire(physics,hub,frame,up,default,out var hit);
            if(!(depth>0)){
                // First touchdown or a gap in the pavement. A small hub can
                // reach the surface in less than one 60 Hz frame. Retract the
                // shock before impact without granting lift or tire friction.
                var advance=(Vector3D)rb.GetLinearVelocityAtPoint(in mass,parent,in hub)*dt;
                if(advance.LengthSquared()>.0004){
                    double upcoming=SweepTire(physics,hub,frame,up,advance,out _);
                    loaded=Math.Max(loaded,(float)Math.Min(.09,upcoming/(spec.Scale*verticalTravel)));
                }
                continue;
            }
            var ground=hit.Position;
            var normal=(Vector3D)hit.Normal;
            var surface=Vector3D.Zero;
            if(s.Scene.IsEntityAlive(hit.Body)&&Entity.TryGetFromDataEntity(new DEntityContext(s.Scene,hit.Body)) is {} other &&
                other.Data.TryGet<RigidBodyData>(out var deck)&&other.Data.TryGet<RigidBodyMassProperties>(out var deckMass))
                surface=(Vector3D)deck.GetLinearVelocityAtPoint(in deckMass,other.Data.GetWorldTransform(),in ground);
            weightOnWheel=true;
            var forward=Vector3D.Cross(normal,axle);
            if(forward.Length()<.01)continue;
            forward/=forward.Length();
            var right=Vector3D.Cross(forward,normal);
            var velocity=(Vector3D)rb.GetLinearVelocityAtPoint(in mass,parent,in ground)-surface;
            double travel=Vector3D.Dot(velocity,forward);
            double lateral=Vector3D.Dot(velocity,right);
            double sink=Vector3D.Dot(velocity,normal);
            // Reserve compression for the next physics tick. Only current
            // contact produces an impulse, so lookahead never propels a wheel.
            var ahead=velocity*dt;
            double predicted=depth;
            if(ahead.LengthSquared()>.0025)
                predicted=Math.Max(depth,SweepTire(physics,hub,frame,up,ahead,out _));
            loaded=Math.Max(loaded,(float)Math.Min(.09,predicted/(spec.Scale*verticalTravel)));
            var force=FlightMath.Contact(depth,spec.Scale,sink,travel,lateral,brake,dt);
            double share=dt/(legs*spec.Wheels*mass.InvMass);
            var impulse=(normal*force.Support+right*force.Side+forward*force.Longitudinal)*share;
            if(!double.IsFinite(impulse.LengthSquared()))continue;
            rb.ApplyImpulseAt(mass,parent,ground,(Vector3)impulse);
            rolling+=travel;touching++;
        }
        if(touching>0){
            ref var ptr=ref data.TryGetWritePtr<RigidBodyData>();
            if(!Unsafe.IsNullRef(ref ptr))ptr=rb;
            spin=(spin-(float)(rolling/touching*dt/spec.TireRadius))%MathF.Tau;
            if(gearSamples<48 && Math.Abs(rolling/touching)>5 && Environment.TickCount64>=nextGearSample){
                gearSamples++;
                nextGearSample=Environment.TickCount64+1000;
                Log.Write($"Rolling {spec.Size} {spec.Name} {rolling/touching*3.6:F1} km/h, {touching}/{spec.Wheels} tires, compression {loaded/.09:P0}, brake {brake}");
            }
        }
        return loaded;
    }
}
