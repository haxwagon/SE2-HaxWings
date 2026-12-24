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

namespace HaxWings.Game;

internal sealed partial class Actuator
{
    volatile float steering,spin,compression;
    bool weightOnWheel;
    void Wheels(Session s,int op,float dt,BlockSection.Ticket? ticket){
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
        float aim=action!=0||spec.Fold(Fraction)<1?0:spec.Steering(request,speed,mode);
        float turn=FlightMath.Advance(steering,aim,dt,.46f);
        float target=action>0?spec.LowerLimit(lengthPercent):action<0?0:Fraction;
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
        compression=FlightMath.Advance(compression,loaded,dt,.24f);
        shape!.Move(Fraction,false,steering,compression);
        if(ticket!=null){
            ticket.Primary=(mode&1)!=0?0:1;
            ticket.Secondary=spec.Steers(mode)?0:1;
            ticket.Length=lengthPercent;
            ticket.Motion=action>0?0:action<0?2:Fraction==0?2:Math.Abs(Fraction-spec.LowerLimit(lengthPercent))<.00001f?0:1;
            var position=spec.FixedGear||Fraction>=Device.Deployed?
                $"{(spec.FixedGear?"Fixed":"Down")} · reach +{spec.Reach(Fraction)*spec.Scale:0.###} / {Device.Travel*spec.Scale:0.###} m":
                Fraction==0?"Stowed":Fraction<=.25f?$"Doors {spec.Opening(Fraction):P0}":spec.Fold(Fraction)==0?"Swinging carrier":$"Leg {spec.Fold(Fraction)*90:F0}°";
            var heading=spec.Steers(mode)?$"Steering on · {steering*57.296f:F0}°":"Steering off";
            ticket.State=$"{position} · {heading} · {(braking?"Brake":"Free roll")}\n"+
                (block.Functional?(weightOnWheel?$"Shock {compression/.09f:P0}   ":"")+message:"Check power");
        }
    }

    float Contact(Session s,float dt,bool brake){
        var data=Grid.Data;
        if(!data.TryGet<RigidBodyMassProperties>(out var mass)||!(mass.InvMass>0)||
            !data.TryGet<RigidBodyData>(out var rb)||s.SessionComponents.Components.OfType<IPhysics>().FirstOrDefault() is not {} physics)return 0;
        var pose=block.Data.GetWorldTransform();
        var parent=data.GetWorldTransform();
        var up=WorldTransform.TransformDirection(new Vector3D(0,1,0),pose);
        double limit=spec.TireRadius;
        double verticalTravel=Math.Max(.5,Vector3.Transform(Vector3.UnitY,spec.Leg(Fraction)).Y);
        int legs=Math.Max(1,Equipment.active.Values.Count(a=>a.Spec.Gear&&a.Grid==Grid&&a.Spec.Fold(a.Fraction)>.85f));
        float loaded=0;
        double rolling=0;int touching=0;
        for(int i=0;i<spec.Wheels;i++){
            var (offset,rotation)=spec.GearPose(i,Fraction,steering,compression);
            offset.Y-=compression*(float)verticalTravel*spec.Scale;
            var axle=WorldTransform.TransformDirection((Vector3D)rotation.GetRight(),pose);
            var p=WorldTransform.Transform((Vector3D)offset,pose)+up*(.09*spec.Scale);
            double distance=limit;
            Vector3D ground=default,normal=default,surface=default;
            using var hits=Keen.VRage.Library.Memory.Buffer.Inline4<SweepQueryHit>("HaxWings tire");
            using var ray=RayCastArgs.CreateFromTo(p,p-up*(limit+.09*spec.Scale));
            physics.CastRay(hits,in ray,CollisionPreset.Default);
            foreach(var hit in hits){
                if(hit.Body==block.Entity.DEntity||hit.Body==Grid.Entity.DEntity||hit.IsInsideHit())continue;
                var n=(Vector3D)hit.Normal;
                if(Vector3D.Dot(n,up)<.56)continue;
                double d=(hit.Position-p).Length()-.09*spec.Scale;
                if(d>=distance)continue;
                ground=hit.Position;normal=n;distance=d;
                surface=Vector3D.Zero;
                if(s.Scene.IsEntityAlive(hit.Body)&&Entity.TryGetFromDataEntity(new DEntityContext(s.Scene,hit.Body)) is {} other &&
                    other.Data.TryGet<RigidBodyData>(out var deck)&&other.Data.TryGet<RigidBodyMassProperties>(out var deckMass)){
                    surface=(Vector3D)deck.GetLinearVelocityAtPoint(in deckMass,other.Data.GetWorldTransform(),in ground);
                }
            }
            if(distance>=limit)continue;
            loaded=Math.Max(loaded,(float)Math.Min(.09,(limit-distance)/(spec.Scale*verticalTravel)));
            weightOnWheel=true;
            var forward=Vector3D.Cross(normal,axle);
            if(forward.Length()<.01)continue;
            forward/=forward.Length();
            var right=Vector3D.Cross(forward,normal);
            var velocity=(Vector3D)rb.GetLinearVelocityAtPoint(in mass,parent,in ground)-surface;
            double travel=Vector3D.Dot(velocity,forward);
            double lateral=Vector3D.Dot(velocity,right);
            double sink=Vector3D.Dot(velocity,normal);
            var force=FlightMath.Contact(limit-distance,spec.Scale,sink,travel,lateral,brake,dt);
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
        }
        return loaded;
    }
}
