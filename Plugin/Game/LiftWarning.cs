using System.Reflection;
using System.Runtime.CompilerServices;
using Keen.Game2.Client.UI.HUD.Cockpit;
using Keen.Game2.Simulation.WorldObjects.Shared.Movement;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Multiplayer;
using Keen.VRage.Multiplayer.Replications.InProcess;
using SE2Core;

namespace HaxWings.Game;

// Server writes one acceleration per grid. The cockpit uses the paired entity
// only as a key; it never dereferences simulation data on the opposite thread.
internal static class LiftWarning
{
    sealed class Slot { internal WingSupport Value; }
    static readonly ConditionalWeakTable<Entity,Slot> samples=new();
    static PropertyInfo? parent;
    static FieldInfo? configuration;
    static Feature feature=null!;

    internal static void Declare(Feature flight){
        feature=Feature.Define("Cockpit wing lift warning",f=>{
            var type=typeof(CockpitHUDScreenViewModel);
            parent=f.NeedProperty(type,"ParentGrid");
            configuration=f.NeedField(type,"_cockpitHUDConfiguration");
            f.Prefix(type,"HasStalledLongEnough",typeof(LiftWarning),nameof(BeforeDelay),args:[typeof(bool)]);
        },flight);
    }

    internal static void Publish(Entity grid,Vector3D acceleration){
        if(!feature.On)return;
        var slot=samples.GetValue(grid,static _=>new());
        lock(slot)slot.Value=new(acceleration.X,acceleration.Y,acceleration.Z,Environment.TickCount64);
    }

    // Only veto an otherwise active warning. Vanilla keeps control of the
    // cockpit toggle, climb intent, delay, recovery threshold, HUD and audio.
    static void BeforeDelay(CockpitHUDScreenViewModel __instance,ref bool __0){
        if(!__0 || !feature.On)return;
        try{
            if(Sessions.Client is not {} client || Sessions.Server==null || client.IsUnloading ||
                parent?.GetValue(__instance) is not Entity grid || grid.Scene!=client.Scene ||
                !grid.Data.TryGet<ThrustStallData>(out var thrust))return;
            var pairing=client.SessionComponents.Components.OfType<IInProcessReplicationPairingProvider>().FirstOrDefault();
            if(pairing?.GetPairedObject(grid) is not {} serverGrid || !samples.TryGetValue(serverGrid,out var slot) ||
                configuration?.GetValue(__instance) is not CockpitHUDConfiguration config)return;
            WingSupport support;
            lock(slot)support=slot.Value;
            var g=__instance.FlightHUDViewModel.Gravity;
            var threshold=__instance.IsStalling?config.StallRecoveryLiftRatio:config.StallLiftRatio;
            if(support.CoversDeficit(g.X,g.Y,g.Z,thrust.GravityHoldRatio,threshold,Environment.TickCount64))
                __0=false;
        }catch(NoMatchingLocalPairingException){ /* cockpit still synchronizing */ }
        catch(Exception e){Feature.HookFailed(typeof(LiftWarning),nameof(BeforeDelay),e);}
    }
}
