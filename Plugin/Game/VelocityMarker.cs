using System.Reflection;
using System.Runtime.CompilerServices;
using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Client.GameSystems.GPS;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Atmosphere;
using Keen.VRage.Voxels.Components;
using Keen.Game2.Client.UI.HUD.Flight;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.Shared;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.Gravity;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Render;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Multiplayer;
using Keen.VRage.Multiplayer.Replications.InProcess;
using Keen.VRage.Physics.Data;
using Keen.VRage.Render.Contracts;
using Keen.VRage.UI.EngineComponents;
using SE2Core;

namespace HaxWings.Game;

internal static class VelocityMarker
{
    static Feature display=null!;
    static FieldInfo? camera,renderer,ui,player;
    static bool logged;
    sealed class Sample { internal long Time; internal Vector3D Up; }
    static readonly ConditionalWeakTable<Entity,Sample> vertical=new();
    static PropertyInfo? hudTarget,naturalProbe;
    static readonly ConditionalWeakTable<Entity,Sample> inAir=new();
    static readonly FlightHud instruments=new();
    static bool attitudeLogged;

    internal static void Declare(){
        display=Feature.Define("Atmospheric flight path marker",f=>{
            var t=typeof(GPSMarkerRenderSessionComponent);
            camera=f.NeedField(t,"_cameraComponent");
            renderer=f.NeedField(t,"_renderContracts");
            ui=f.NeedField(t,"_uiEngineComponent");
            player=f.NeedField(t,"_playerControllerComponent");
            f.Postfix(t,"DrawHUDMarkers",typeof(VelocityMarker),nameof(Render));
        });
        Feature.Define("Cockpit natural horizon",f=>{
            hudTarget=f.NeedProperty(typeof(FlightHUDViewModel),"Target");
            naturalProbe=f.NeedProperty(typeof(FlightHUDViewModel),"NaturalGravityProbe");
            f.Postfix(typeof(FlightHUDViewModel),"Update",typeof(VelocityMarker),nameof(CaptureVertical),args:[]);
        },display);
    }
    // Read the same natural-only probe used by SE2's own pitch and bank
    // instruments, never the sum of planet and onboard artificial gravity.
    static void CaptureVertical(FlightHUDViewModel __instance){
        try{
            if(hudTarget?.GetValue(__instance) is not Entity seat ||
               naturalProbe?.GetValue(__instance) is not Entity probe ||
               !probe.Scene.IsEntityAlive(probe.DEntity) ||
               !probe.Data.TryGet<GravityEffectData>(out var g))return;
            var gravity=(Vector3D)g.GravitySum;
            if(!(gravity.LengthSquared()>1e-8))return;
            var sample=vertical.GetValue(seat,static _=>new());
            lock(sample){
                sample.Up=-gravity/gravity.Length();
                sample.Time=Environment.TickCount64;
            }
        }catch(Exception e){Feature.HookFailed(typeof(VelocityMarker),nameof(CaptureVertical),e);}
    }
    static Vector3D PlanetUp(Entity seat,Session client){
        if(vertical.TryGetValue(seat,out var sample)){
            lock(sample)if(Environment.TickCount64-sample.Time<=250)return sample.Up;
        }
        // While the cockpit probe binds, use the planet radial at the seat.
        var position=seat.Data.GetWorldTransform().Position;
        var tracker=client.SessionComponents.Components.OfType<PlanetTrackerSessionComponent>().FirstOrDefault();
        if(tracker?.TryGetClosestPlanet(position) is {} closest){
            var radial=position-closest.Item1.Component.Data.GetWorldTransform().Position;
            if(radial.LengthSquared()>1)return radial/radial.Length();
        }
        return default;
    }
    internal static void Observe(Entity grid){
        if(display.On)Interlocked.Exchange(ref inAir.GetValue(grid,static _=>new()).Time,Environment.TickCount64);
    }
    static void Render(GPSMarkerRenderSessionComponent __instance){
        try{
            var client=Sessions.Client;
            if(!display.On || client==null || client.IsUnloading || Sessions.Server==null ||
                !ReferenceEquals(client.SessionComponents,__instance.Entity) ||
                ui?.GetValue(__instance) is not UIEngineComponent hud || !hud.ScreenManager.UIVisible ||
                camera?.GetValue(__instance) is not CameraComponent view ||
                view.Entity is not {} c || !client.Scene.IsEntityAlive(c.DEntity) ||
                renderer?.GetValue(__instance) is not RenderContracts render ||
                player?.GetValue(__instance) is not PlayerControllerComponent controller)return;
            var character=controller.GetBottomControllable()?.Entity;
            if(character==null || !client.Scene.IsEntityAlive(character.DEntity) ||
                character.TryGet<SeatableComponent>()?.CurrentSeat?.Entity is not {} seat ||
                !client.Scene.IsEntityAlive(seat.DEntity) ||
                seat.TryGet<CubeBlockComponent>()?.Grid is not {} grid || grid.GridClosing ||
                !grid.Data.TryGet<RigidBodyData>(out var body))return;
            if(!grid.Data.TryGet<AirData>(out var air) || !(air.Density>0)){
                var pairing=client.SessionComponents.Components.OfType<IInProcessReplicationPairingProvider>().FirstOrDefault();
                if(pairing?.GetPairedObject(grid.Entity) is not {} source ||
                    !inAir.TryGetValue(source,out var sample) || Environment.TickCount64-Interlocked.Read(ref sample.Time)>1600)return;
            }
            // W=0 projects a direction at infinity. A chase camera's position
            // and the planet's world coordinates must not shift the symbol.
            var v=body.LinearVelocity;
            var clip=Vector4D.Transform(new Vector4D(v.X,v.Y,v.Z,0),view.ViewProjectionMatrix);
            var px=view.Resolution;
            var cockpit=seat.Data.GetWorldTransform().Orientation;
            var localUp=PlanetUp(seat,client);
            instruments.Build(px.X,px.Y,view.ViewProjectionMatrix,localUp,(Vector3D)cockpit.GetForward(),
                (Vector3D)cockpit.GetUp());
            float k=Math.Clamp(px.Y/1080f,.8f,2);
            using var batch=render.GetUISystem().CreateImmediateMainViewBatch(51);
            for(int pass=0;pass<2;pass++){
                foreach(var line in instruments.Lines){
                    var color=pass==0?new ColorSRGB(8,21,25):line.Color switch{
                        FlightHud.Ink.Aircraft=>new ColorSRGB(255,197,84),
                        FlightHud.Ink.Horizon=>new ColorSRGB(173,255,231),
                        _=>new ColorSRGB(114,220,195)
                    };
                    batch.DrawLine(line.A,line.B,color,k*((line.Color==FlightHud.Ink.Pitch?1.4f:2f)+(pass==0?1.8f:0)));
                }
            }
            if(!attitudeLogged && instruments.HasLadder){
                attitudeLogged=true;
                Log.Write($"Flight HUD drawn: compact ladder at nose {instruments.Nose}, planet vertical {localUp}");
            }
            if(!FlightMath.Project(v.LengthSquared(),clip.X,clip.Y,clip.W,px.X,px.Y,out var p))return;
            var center=new Vector2((float)p.X,(float)p.Y);
            for(int pass=0;pass<2;pass++){
                var color=pass==0?new ColorSRGB(8,21,25):new ColorSRGB(96,255,199);
                float thickness=k*(pass==0?4:2);
                if(p.Edge){
                    var outwards=Vector2.Normalize(center-new Vector2(px.X*.5f,px.Y*.5f));
                    var side=new Vector2(-outwards.Y,outwards.X);
                    for(int sign=-1;sign<=1;sign+=2)
                        batch.DrawLine(center+k*(side*(sign*7)-outwards*10),center,color,thickness);
                    continue;
                }
                for(int i=0;i<24;i++){
                    float t=i*MathF.Tau/24,u=(i+1)*MathF.Tau/24;
                    batch.DrawLine(center+new Vector2(MathF.Cos(t),MathF.Sin(t))*(k*8),
                        center+new Vector2(MathF.Cos(u),MathF.Sin(u))*(k*8),color,thickness);
                }
                for(int sign=-1;sign<=1;sign+=2)
                    batch.DrawLine(center+new Vector2(sign*8*k,0),center+new Vector2(sign*21*k,0),color,thickness);
                batch.DrawLine(center-new Vector2(0,8*k),center-new Vector2(0,16*k),color,thickness);
            }
            if(!logged){logged=true;Log.Write("Atmospheric flight path marker drawn.");}
        }catch(NoMatchingLocalPairingException){ /* Seat is still replicating. */ }
        catch(Exception e){Feature.HookFailed(typeof(VelocityMarker),nameof(Render),e);}
    }
}
