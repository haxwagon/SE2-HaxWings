using Keen.Game2.Client.WorldObjects.CubeBlocks.Render;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Client.WorldObjects.CubeGrids;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Model;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Physics.Components;
using Keen.VRage.Physics.Data;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.Data;
using Keen.VRage.Render.EngineComponents;
using Keen.VRage.Render.Materials.Templates;
using SE2Core;

namespace HaxWings.Game;

internal sealed partial class Actuator(FunctionalBlockComponent block,Device spec)
{
    public Entity? Server;
    public Device Spec=>spec;
    public CubeGridComponent Grid=>block.Grid;
    internal volatile float Fraction;
    internal float Surface=>steering;
    internal int ToolbarCommand;
    int action,altitude,mode,lengthPercent=100;
    WingLimits limits=new(0,spec.SpanMm);
    internal bool Ready=>loaded;
    bool loaded;
    long last;
    WingCollider? shape;
    string message="";
    static readonly string[] modes=["Automatic","Pitch","Roll","Yaw","Neutral","Flaps 12°","Flaps 25°"];
    internal bool Owned(Session session){
        var ids=session.SessionComponents.Components.OfType<IdentitiesSessionComponent>().FirstOrDefault();
        return ids!=null && session.SessionComponents.Components.OfType<PermissionsSessionComponent>()
            .Any(p=>p.IsOwner(Grid.Entity,ids.LocalIdentity));
    }
    bool Prepare(Session session){
        if(block.IsDestroyed||Grid.GridClosing||block.BuildProgress<1)return false;
        if(spec.Chute)return true;
        shape??=WingCollider.Mount(session,block,spec);
        return shape is {Alive:true};
    }
    bool Permitted(Session session,CubeBlockComponent target){
        var components=session.SessionComponents.Components;
        var ids=components.OfType<IdentitiesSessionComponent>().FirstOrDefault();
        return ids!=null&&target.Entity.TryGet<BlockPermissionsComponent>()!=null&&
            components.OfType<PermissionsSessionComponent>().Any(p=>p.CanUseBlockAction(
                target.Entity,Grid.Entity,ids.LocalIdentity,StringId.Get("Unrestricted")));
    }
    long pilotFrame=-1;
    float connectedCommand;
    bool reportedMotion,reportedBlock;
    // Both hooks run on the simulation thread. Equipment may run before
    // flight, so consume an input from this tick or the preceding tick only.
    internal void SetPilot(long frame,RelativeTransform mount,Vector3 center,Vector3 input,Quaternion? reference){
        pilotFrame=frame;
        connectedCommand=Device.PilotMix(spec.ControlTorque(mount.Position,mount.Orientation,center,Fraction),
            input,mode,reference);
    }
    float Deflection(long time){
        if(pilotFrame>=0 && time>=pilotFrame && time-pilotFrame<=TimeSpan.TicksPerSecond/30)return connectedCommand;
        if(!Grid.Data.TryGet<ControlData>(out var input)||!Grid.Data.TryGet<RigidBodyMassProperties>(out var mass))return Device.Mix(default,default,mode);
        var pose=block.Data.Get<RelativeTransform>();
        // Downward trailing edge increases lift. Project the requested torque
        // onto this surface's torque axis, including vertical and inverted tails.
        var torque=spec.ControlTorque(pose.Position,pose.Orientation,mass.CenterOfMass,Fraction);
        return Device.PilotMix(torque,input.Rotation,mode,
            Grid.Data.TryGet<ControlReferenceOrientation>(out var reference)?reference.Orientation:null);
    }
    void Publish()=>DeviceSave.Publish(block.Entity,new(Fraction,action,altitude,mode,LengthPercent:lengthPercent,
        Limits:spec.Glider?limits:null,GearVersion:spec.Gear?4:0,ForwardDegrees:forwardDegrees,
        WheelYaw:spec.VerticalGear?steering:0));
    public void Simulate(Session session,long time,BlockSection.Ticket? ticket){
        if(!Prepare(session)){if(ticket!=null)ticket.State="Waiting for a completed block and grid physics.";return;}
        if(!loaded){
            if(DeviceSave.Restore(block.Entity) is {} state){
                float restored=spec.SavedStroke(state);
                forwardDegrees=spec.VerticalGear?state.ForwardDegrees:0;
                // A saved turn may have stopped against armor. Resume from
                // the last accepted pose, then sweep toward the saved target.
                steering=spec.VerticalGear && restored>=Device.Deployed?state.WheelYaw:0;
                if(!spec.Chute&&!shape!.Move(restored,false,steering))return;
                Fraction=restored;action=state.Action;altitude=state.Altitude;lengthPercent=spec.SavedLength(state);
                mode=spec.Chute && state.Mode!=AutoChute.ArmedCode?0:state.Mode;
                if(spec.Glider&&state.Limits is {} saved&&saved.MaxMm<=spec.SpanMm)limits=saved;
            }
            loaded=true;
        }
        if(last==time)return;
        float dt=(float)Math.Clamp((time-last)/(double)TimeSpan.TicksPerSecond,0,.05);
        last=time;
        int op=ticket==null?0:Interlocked.Exchange(ref ticket.Order,0);
        if(op==0)op=Interlocked.Exchange(ref ToolbarCommand,0);
        if(op!=0)message="";
        if(spec.Gear){
            Wheels(session,op,dt,ticket);
        }else if(spec.Chute){
            Parachute(session,time,dt,op,ticket);
        }else{
            if(spec.Glider&&ticket!=null){
                int lo=Interlocked.Exchange(ref ticket.RequestMin,-1);
                int hi=Interlocked.Exchange(ref ticket.RequestMax,-1);
                if(lo>=0||hi>=0){
                    limits=limits.Edit(lo,hi,spec.SpanMm);
                    float nearest=spec.Destination(limits,Fraction,0);
                    if(nearest!=Fraction){action=nearest>Fraction?-1:1;message="";}
                }
                ticket.MinMm=limits.MinMm;ticket.MaxMm=limits.MaxMm;
            }
            if(op is >=20 and <=26)mode=op-20;
            else if(spec.Glider&&op is >=1 and <=5){
                action=op is 1 or 4?1:op==2?0:-1;
                if(op>=4)foreach(var d in Equipment.active.Values){
                    if(d.Grid!=Grid||!d.loaded||d.specKind!=spec.Name[..^1]||d.Spec.Size!=spec.Size)continue;
                    d.action=action;d.message="";d.Publish();
                }
            }
            // A stopped or obstructed drive holds its accepted pose, even
            // during correction. A fresh command uses the configured stops.
            float target=action==0?Fraction:spec.Destination(limits,Fraction,action);
            float range=target==Fraction?spec.SurfaceLimit(Fraction):0;
            float wanted=range>0&&block.Functional?Deflection(time)*range:0;
            float turn=Airfoil.Servo(steering,wanted,dt);
            // Return the trailing edge to neutral before sliding panels together.
            float next=spec.Glider&&block.Functional&&steering==0?
                FlightMath.Advance(Fraction,target,dt,spec.Large?6.5f:spec.Mini?2.5f:4):Fraction;
            if(next!=Fraction||turn!=steering){
                if(shape!.Move(next,true,turn)){
                    Fraction=next;steering=turn;
                    if(spec.Glider && !reportedMotion && Math.Abs(turn)>.025f){
                        reportedMotion=true;
                        Log.Write($"{spec.Name} {spec.Size} surface moved to {spec.BladeTurn(spec.Sections,Fraction,turn)*57.296f:F1}°, target {wanted*57.296f:F1}°");
                    }
                    if(message.StartsWith("Blocked",StringComparison.Ordinal))message="";
                }else{
                    action=0;message="Blocked · "+shape.Blocker;
                    if(spec.Glider && !reportedBlock && next==Fraction){
                        reportedBlock=true;
                        Log.Write($"{spec.Name} {spec.Size} surface blocked by {shape.Blocker}");
                    }
                }
            }
            if(Fraction==target)action=0;
            if(ticket!=null){
                var state=spec.Glider?$"{spec.LengthMetres(Fraction):0.###} m extended · {Enumerable.Range(1,spec.Sections).Sum(i=>spec.Panel(i,Fraction).Area+spec.BladeArea(i,Fraction)):F1} m²\n":"";
                ticket.Primary=mode;ticket.Motion=target>Fraction?0:target<Fraction?2:
                    Fraction==spec.StrokeAt(limits.MaxMm)?0:Fraction==spec.StrokeAt(limits.MinMm)?2:1;
                float root=spec.BladeTurn(1,Fraction,steering)*57.296f;
                float tip=spec.BladeTurn(spec.Sections,Fraction,steering)*57.296f;
                string angle=Math.Abs(root-tip)<.05f?$"{root:F1}°":$"root {root:F1}° · tip {tip:F1}°";
                ticket.State=state+$"{modes[mode]} · {angle}   "+(block.Functional?message:"Check power and On/Off");
            }
        }
        Publish();
    }
    string specKind=>spec.Glider?spec.Name[..^1]:"";

    RootEntity root;
    BlockModelRenderer? owner;
    RenderId ownerId;
    ResourceHandle<ModelAsset> original;
    const RenderFlags Flags=RenderFlags.Visible|RenderFlags.IsBlockGrid|RenderFlags.ThirdPersonCharacter;
    readonly List<ModelEntity> parts=new();
    int canopyIndex=-1;
    RelativeTransform previous;
    float drawn=float.NaN,lastSurface;
    ColorHSV? paint;
    public bool Uses(GridRenderComponent g)=>root.IsValid&&g.RenderRootEntity.Id.Equals(root.Id);
    public void Release(bool restore=true){
        if(restore&&owner!=null&&owner.FullRenderModel is {IsValid:true} model&&model.Id.Equals(ownerId)){
            model.UpdateModel(original);
            owner.OnFullModelCreated?.Invoke(model);
        }
        owner=null;
        foreach(var p in parts)p.Dispose();
        parts.Clear();root=default;paint=null;drawn=float.NaN;
    }
    public void Show(Session client,Actuator src){
        float t=src.Fraction;
        if(!Prepare(client)||(!spec.Chute&&!shape!.Move(t,false,src.steering,src.compression)) ||
           Grid.Entity.TryGet<GridRenderComponent>() is not {} render||!render.RenderRootEntity.IsValid){
            Release();return;
        }
        if(!Uses(render)&&parts.Count!=0)Release();
        if((spec.Glider||spec.Chute) && t<=0){if(parts.Count>0||owner!=null)Release();return;}
        var component=block.Entity.Components.OfType<BlockRenderComponent>().FirstOrDefault();
        if(component==null||Equipment.Renderer?.GetValue(component) is not BlockModelRenderer current||
            !current.FullRenderModel.IsValid||current.DamagedRenderModel.IsValid){Release();return;}
        if(spec.Glider){
            var model=current.FullRenderModel;
            if(owner!=null&&(owner!=current||!model.Id.Equals(ownerId)))Release();
            if(owner==null){
                owner=current;ownerId=model.Id;original=current.CurrentFullModelHandle;
                model.UpdateModel(new ResourceHandle<ModelAsset>(spec.Housing));
                current.OnFullModelCreated?.Invoke(model);
            }
        }
        root=render.RenderRootEntity;
        var pose=block.Data.Get<RelativeTransform>();
        if(!spec.Chute&&!spec.Gear&&src.steering==lastSurface&&t==drawn&&previous.Equals(in pose)&&Nullable.Equals(paint,block.Color))return;
        previous=pose;drawn=t;lastSurface=src.steering;
        var contracts=RenderEngineComponent.Instance.RenderContracts;
        int stage=spec.Chute?FlightMath.Stage(t):0;
        if(spec.Chute&&stage!=canopyIndex&&parts.Count>0){
            parts[0].UpdateModel(new ResourceHandle<ModelAsset>(spec.Model(stage)));
        }
        canopyIndex=stage;
        for(int i=0;i<spec.Parts;i++){
            var (offset,q)=spec.Chute?CanopyPose(src):spec.Pose(i,t,src.steering,src.compression);
            if(spec.Gear&&i<spec.Wheels)q*=Quaternion.CreateFromAxisAngle(Vector3.UnitX,src.spin);
            var transform=pose*new RelativeTransform(offset,q);
            if(i==parts.Count)parts.Add(contracts.CreateModelEntity("HaxWings",new ResourceHandle<ModelAsset>(spec.Model(spec.Chute?stage:i)),transform,root,Flags));
            else parts[i].UpdateTransform(transform);
        }
        if(!Nullable.Equals(paint,block.Color)){
            paint=block.Color;
            ColoringCustomData? color=paint is {} hsv?new ColoringCustomData{PrimaryColoringHSV=hsv}:null;
            foreach(var p in parts)p.SetEntityCustomData(color);
        }
    }
}
