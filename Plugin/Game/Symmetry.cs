using System.Runtime.CompilerServices;
using Keen.Game2.Client.GameSystems.BlockPlacement.BlockPlacer;
using Keen.Game2.Client.GameSystems.Render;
using Keen.Game2.Simulation.GameSystems.BlockPlacement;
using Keen.Game2.Simulation.GameSystems.BlockPlacement.Projections;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.Utils;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Definitions;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Multiplayer;
using Keen.VRage.Multiplayer.SecureIds;
using Keen.VRage.Multiplayer.Utils;
using SE2Core;
using Volume=Keen.Game2.Simulation.GameSystems.BlockPlacement.BlockPlacerNetworkStories.VolumePlacementArgs;

namespace HaxWings.Game;

// SE2 shares a single prefab across every reflected volume. Keep the stock orientation,
// permissions, placement validation and undo transaction. Swap only handed single blocks.
[FeatureDeclarations]
internal static class Symmetry
{
    static readonly Dictionary<Guid,Guid> partners=BuildPairs();
    static Dictionary<Guid,Guid> BuildPairs(){
        var pairs=new Dictionary<Guid,Guid>();
        foreach(var d in Hardware.All.Values){
            if(d.Mate is not {} name)continue;
            var other=Hardware.All.Values.Single(x=>x.Name==name&&x.Size==d.Size);
            pairs[d.Composition]=other.Composition;
            pairs[d.Client]=other.Client;
        }
        return pairs;
    }
    sealed record Plan(Volume[] All,bool[] Odd);
    static readonly ConditionalWeakTable<EntityBundle,Plan> plans=new(),submitted=new();
    static readonly ConditionalWeakTable<EntityBundle,EntityBundle> ghosts=new();
    public static void Declare()=>Feature.Define("Flight block symmetry",f=>{
        var self=typeof(Symmetry);
        f.Postfix(typeof(BlockPlacementBuilding),"UpdateOutputVolumes",self,nameof(Measure));
        f.Postfix(typeof(BlockPlacementPreview),"UpdatePreviewVolume",self,nameof(Preview));
        f.Prefix(typeof(BlockPlacerNetworkStories),"PlaceOnGrid",self,nameof(Submit));
        f.Prefix(typeof(BlockPlacerNetworkStories),"PlaceOnTargetImpl",self,nameof(Place));
    });
    static bool Handed(EntityBundle? prefab,out Guid id){
        id=default;
        if(prefab==null||prefab.RootBuilders.Length!=1)return false;
        var children=prefab.RootBuilders[0].TryGetDirectChilds();
        return children.Length==1&&children[0].Definition is {} def&&partners.TryGetValue(def.Guid,out id);
    }
    static EntityBundle Opposite(EntityBundle source,Guid id){
        if(!Singleton<DefinitionManager>.Instance.TryGetDefinition<EntityCompositeDefinition>(id,out var mate))
            throw new InvalidOperationException("Missing mirrored flight block "+id);
        var copy=source.DeepClone();
        copy.RootBuilders[0].TryGetDirectChilds()[0].Definition=mate;
        return copy;
    }
    static bool Odd(BoundingBoxI b)=>(b.Max.X<b.Min.X)^(b.Max.Y<b.Min.Y)^(b.Max.Z<b.Min.Z);
    static void Measure(BlockPlacementBuilding __instance,ActiveBundleData activePrefab,List<BoundingBoxI> ____volumes){
        try{
            if(____volumes.Count<2||____volumes.Count!=__instance.PlacementVolumes.Count)return;
            var source=activePrefab.Bundle.Bundle;
            if(!Handed(source,out _))return;
            plans.AddOrUpdate(source,new(__instance.PlacementVolumes.ToArray(),____volumes.Select(Odd).ToArray()));
        }catch(Exception ex){Feature.HookFailed(typeof(Symmetry),nameof(Measure),ex);}
    }
    static void Preview(BlockPlacementSymmetry? symmetry,EntityBundle? ____previewPrefab,List<PreviewHostComponent> ____activeHosts){
        try{
            var source=____previewPrefab;
            if(source==null||!Handed(source,out var id))return;
            var planes=new List<BoundingBoxI>{new(Vector3I.Zero,Vector3I.One)};
            symmetry?.ReflectVolumes(planes,1);
            if(____activeHosts.Count%planes.Count!=0)return;
            int count=____activeHosts.Count/planes.Count;
            for(int j=0;j<planes.Count;j++){
                var model=Odd(planes[j])?ghosts.GetValue(source,x=>Opposite(x,id)):source;
                for(int k=0;k<count;k++){
                    var projection=____activeHosts[j*count+k].Entity.Get<ProjectionSourceComponent>();
                    if(!ReferenceEquals(projection.ProjectionData,model))projection.ProjectionData=model;
                }
            }
        }catch(Exception ex){Feature.HookFailed(typeof(Symmetry),nameof(Preview),ex);}
    }
    static void Submit(ref Detached<EntityBundle> detachedBundle,Volume[] volumes){
        try{
            if(volumes.Length<2||Sessions.Server==null||!plans.TryGetValue(detachedBundle.Value,out var plan)||
               !volumes.SequenceEqual(plan.All))return;
            // The game awaits between copies. A fresh request key prevents the next
            // placement or preview from changing a pending mirror operation.
            var request=detachedBundle.Value.DeepClone();
            submitted.Add(request,plan);
            detachedBundle=request;
        }catch(Exception ex){Feature.HookFailed(typeof(Symmetry),nameof(Submit),ex);}
    }
    static void Place(ref EntityBundle bundle,Vector3I mountPosition,Vector3I volume,MatrixI rotation){
        try{
            if(!submitted.TryGetValue(bundle,out var plan)||Sessions.Server is not {} server||
               !Handed(bundle,out var id))return;
            var player=server.TryGet<IInProcessClientProvider>();
            var ids=server.SessionComponents.Components.OfType<IdentitiesSessionComponent>().FirstOrDefault();
            if(player==null||ids==null||!ids.LocalIdentity.IsValid()||
               ids.TryGetClientFromIdentity(ids.LocalIdentity)!=player.LocalClientId||
               ids.GetClientIds().Any(client=>client!=player.LocalClientId))return;
            for(int j=0;j<plan.All.Length;j++){
                var entry=plan.All[j];
                if(entry.Mountpoint!=mountPosition||entry.SignedVolume!=volume||
                   !entry.Rotation.Equals(rotation.GetIntegerOrientation()))continue;
                if(plan.Odd[j])bundle=Opposite(bundle,id);
                return;
            }
        }catch(Exception ex){Feature.HookFailed(typeof(Symmetry),nameof(Place),ex);}
    }
}
