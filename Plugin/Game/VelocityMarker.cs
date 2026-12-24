using System.Reflection;
using System.Runtime.CompilerServices;
using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Client.GameSystems.GPS;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Atmosphere;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.Shared;
using Keen.VRage.Core.Game.Components;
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
    sealed class Sample { internal long Time; }
    static readonly ConditionalWeakTable<Entity,Sample> inAir=new();

    internal static void Declare(){
        display=Feature.Define("Atmospheric flight path marker",f=>{
            var t=typeof(GPSMarkerRenderSessionComponent);
            camera=f.NeedField(t,"_cameraComponent");
            renderer=f.NeedField(t,"_renderContracts");
            ui=f.NeedField(t,"_uiEngineComponent");
            player=f.NeedField(t,"_playerControllerComponent");
            f.Postfix(t,"DrawHUDMarkers",typeof(VelocityMarker),nameof(Render));
        });
    }
    // Some client grids have no atmosphere sample. Only publish presence
    // from the authorized server scan, never a live cross-thread data accessor.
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
            if(grid.Data.TryGet<AirData>(out var air)){
                if(!(air.Density>0))return;
            }else{
                var pairing=client.SessionComponents.Components.OfType<IInProcessReplicationPairingProvider>().FirstOrDefault();
                if(pairing?.GetPairedObject(grid.Entity) is not {} source ||
                    !inAir.TryGetValue(source,out var stamp) || Environment.TickCount64-Interlocked.Read(ref stamp.Time)>1600)return;
            }
            // W=0 projects a direction at infinity. A chase camera's position
            // and the planet's world coordinates must not shift the symbol.
            var v=body.LinearVelocity;
            var clip=Vector4D.Transform(new Vector4D(v.X,v.Y,v.Z,0),view.ViewProjectionMatrix);
            var px=view.Resolution;
            if(!FlightMath.Project(v.LengthSquared(),clip.X,clip.Y,clip.W,px.X,px.Y,out var p))return;
            var center=new Vector2((float)p.X,(float)p.Y);
            float k=Math.Clamp(px.Y/1080f,.8f,2);
            using var batch=render.GetUISystem().CreateImmediateMainViewBatch(51);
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
