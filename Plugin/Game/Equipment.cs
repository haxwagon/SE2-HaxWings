using SE2Core;
using Keen.VRage.Library.Definitions;
using Keen.Game2.Client.WorldObjects.CubeGrids;
using Keen.VRage.Core.Model;
using Keen.VRage.Library.Extensions;
using Keen.VRage.Render.Data;
using Keen.Game2.Client.WorldObjects.CubeBlocks.Render;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.EngineComponents;
using Keen.VRage.Render.Materials.Templates;
using N = System.Numerics.Vector3;

using Keen.VRage.Core.Game.Components;
using Keen.VRage.Multiplayer.SecureIds;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Production;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Resources;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Resources;
using Keen.VRage.Multiplayer;
using Keen.VRage.Multiplayer.Replications.InProcess;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.GameSystems.GameTimes;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.DCS.Components;
using System.Collections.Concurrent;

namespace HaxWings.Game;
[FeatureDeclarations]
internal static class Equipment
{
    internal static System.Reflection.FieldInfo? Renderer;
    static Feature feature=null!;
    internal static readonly ConcurrentDictionary<Entity,Actuator> active=new();
    internal static void Tick(){}
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Session,object> inspected=new();
    static void CheckMounts(Session server){
        if(inspected.TryGetValue(server,out _))return;
        inspected.Add(server,new object());
        try{
            foreach(var (id,spec) in Hardware.All){
                if(!spec.Glider||!Singleton<DefinitionManager>.Instance.TryGetDefinition<CubeBlockDefinition>(id,out var d))continue;
                var faces=Enum.GetValues<Base6Directions.Direction>().Where(f=>d.MountPointsGroupsPerDirection.TryGetValue(f,out var points)&&points.Any());
                Log.Write($"Mounts {spec.Name} {spec.Size} · {string.Join(", ",faces)} · cells {string.Join(", ",d.OccupiedGridCellsGroups)}");
            }
        }catch(Exception ex){Log.Write("Wing mount diagnostics: "+ex.Message);}
    }
    public static void Declare()=>feature=Feature.Define("HaxWings equipment",f=>{
        Renderer=f.NeedField(typeof(BlockRenderComponent),"_renderer");
        WingCollider.Define(f);
        DeviceSave.Define(f);
        f.Postfix(typeof(CubeBlockComponent),"OnAddedToScene",typeof(Equipment),nameof(Added),args:[]);
        f.Prefix(typeof(CubeBlockComponent),"OnBeforeRemovedFromScene",typeof(Equipment),nameof(Removed),args:[]);
        f.Prefix(typeof(GridRenderComponent),"OnBeforeRemovedFromScene",typeof(Equipment),nameof(ReleaseGrid),args:[]);
        f.Prefix(typeof(BlockRenderComponent),"Destroy",typeof(Equipment),nameof(ReleaseBlock),args:[]);
        f.Postfix(typeof(Scene),"Tick",typeof(Equipment),nameof(Step),args:[typeof(bool)]);
    });
    static void Added(CubeBlockComponent __instance){
        try{
            if(__instance is FunctionalBlockComponent b&&Hardware.All.TryGetValue(b.Definition.Guid,out var spec))
                active.TryAdd(b.Entity,new Actuator(b,spec));
        }catch(Exception ex){Feature.HookFailed(typeof(Equipment),nameof(Added),ex);}
    }
    static void Removed(CubeBlockComponent __instance){
        try{if(active.TryRemove(__instance.Entity,out var drive))drive.Release();}
        catch(Exception ex){Feature.HookFailed(typeof(Equipment),nameof(Removed),ex);}
    }
    static void ReleaseGrid(GridRenderComponent __instance){
        try{foreach(var d in active.Values)if(d.Uses(__instance))d.Release(false);}
        catch(Exception ex){Feature.HookFailed(typeof(Equipment),nameof(ReleaseGrid),ex);}
    }
    static void ReleaseBlock(BlockRenderComponent __instance){
        try{if(active.TryGetValue(__instance.Entity,out var d))d.Release(false);}
        catch(Exception ex){Feature.HookFailed(typeof(Equipment),nameof(ReleaseBlock),ex);}
    }
    static void Step(Scene __instance){
        try{
            if(!feature.On||!__instance.IsCurrentThreadDCS()||Sessions.Client is not {} client||
               Sessions.Server is not {} server||client.IsUnloading||server.IsUnloading)return;
            bool sim=__instance==server.Scene;
            if(!sim&&__instance!=client.Scene)return;
            var session=sim?server:client;
            var time=session.Get<IGameTime>();
            if(time.DeltaTime!=UpdateTime.TIME_PER_FRAME||session.TryGet<ILoadingPhase>()?.SyncLoading==true)return;
            if(sim)CheckMounts(server);
            if(active.IsEmpty)return;
            Dictionary<Entity,BlockSection.Ticket>? selected=null;
            var tickets=BlockSection.Active;
            if(sim){
                var player=server.TryGet<IInProcessClientProvider>();
                var ids=server.SessionComponents.Components.OfType<IdentitiesSessionComponent>().FirstOrDefault();
                if(player==null||ids==null||!ids.LocalIdentity.IsValid()||
                    ids.TryGetClientFromIdentity(ids.LocalIdentity)!=player.LocalClientId||
                    !server.SessionComponents.Components.OfType<SinglePlayerSecureEntityIdsSessionComponent>().Any()||
                    ids.GetClientIds().Any(id=>id!=player.LocalClientId))return;
                if(tickets!=null)selected=new(tickets.Length);
                if(tickets!=null)foreach(var ticket in tickets){
                    var target=server.SessionComponents.Components.OfType<SinglePlayerSecureEntityIdsSessionComponent>().FirstOrDefault()?.TryGetEntity(ticket.Id,null);
                    if(target?.TryGet<CubeBlockComponent>() is {} b&&server.SessionComponents.Components.OfType<PermissionsSessionComponent>().Any(p=>p.IsOwner(b.Grid.Entity,ids.LocalIdentity)))selected![target]=ticket;
                    else ticket.State="Select an owned flight block in single player.";
                }
            }
            foreach(var (entity,d) in active){
                if(entity.Scene!=__instance||!__instance.IsEntityAlive(entity.DEntity))continue;
                if(sim){if(d.Owned(server))d.Simulate(server,time.FrameTime.Ticks,selected?.GetValueOrDefault(entity));}
                else{
                    try{d.Server??=session.SessionComponents.Components.OfType<IInProcessReplicationPairingProvider>().FirstOrDefault()?.GetPairedObject(entity);}
                    catch(NoMatchingLocalPairingException){continue;}
                    if(d.Server!=null&&active.TryGetValue(d.Server,out var src))d.Show(client,src);
                }
            }
            if(sim)WingEvents.Poll(__instance,b=>active.TryGetValue(b.Entity,out var drive)?drive.Owned(server):
                server.SessionComponents.Components.OfType<IdentitiesSessionComponent>().FirstOrDefault() is {} owner&&
                server.SessionComponents.Components.OfType<PermissionsSessionComponent>().Any(p=>p.IsOwner(b.Grid.Entity,owner.LocalIdentity)));
        }catch(Exception ex){Feature.HookFailed(typeof(Equipment),nameof(Step),ex);}
    }
}
