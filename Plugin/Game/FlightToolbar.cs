using System.Reflection;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Toolbars;
using Keen.Game2.Simulation.GameSystems.Toolbars.Actions;
using Keen.Game2.Simulation.StreamedUI.Terminal.ControlPanel;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Tools;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Toolbar;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Definitions;
using Keen.VRage.Library.UI.PropertyInspector;
using SE2Core;

namespace HaxWings.Game;

// SE2 persists a button by declaring type and method. Keep these names stable.
internal sealed class FlightButtons
{
    [Label("HaxWings_ActionLower"),ActionIcon("ActionIconButton")] public void Lower(){}
    [Label("HaxWings_ActionRaise"),ActionIcon("ActionIconButton")] public void Raise(){}
    [Label("HaxWings_ActionStop"),ActionIcon("ActionIconButton")] public void Stop(){}
    [Label("HaxWings_ActionSteer"),ActionIcon("ActionIconButton")] public void Steer(){}
    [Label("HaxWings_ActionStraight"),ActionIcon("ActionIconButton")] public void Straight(){}
    [Label("HaxWings_ActionBrake"),ActionIcon("ActionIconButton")] public void Brake(){}
    [Label("HaxWings_ActionExtend"),ActionIcon("ActionIconButton")] public void Extend(){}
    [Label("HaxWings_ActionPause"),ActionIcon("ActionIconButton")] public void Pause(){}
    [Label("HaxWings_ActionRetract"),ActionIcon("ActionIconButton")] public void Retract(){}
    [Label("HaxWings_ActionOpen"),ActionIcon("ActionIconButton")] public void Open(){}
    [Label("HaxWings_ActionCut"),ActionIcon("ActionIconButton")] public void Cut(){}
    [Label("HaxWings_ActionAuto"),ActionIcon("ActionIconButton")] public void Auto(){}
    [Label("HaxWings_ActionLevel"),ActionIcon("ActionIconButton")] public void Level(){}
    [Label("HaxWings_ActionHalf"),ActionIcon("ActionIconButton")] public void Half(){}
    [Label("HaxWings_ActionFull"),ActionIcon("ActionIconButton")] public void Full(){}
    // Allow existing saved toolbar slots to resolve. These actions are inert and never offered.
    public void Idle(){}
    public void Low(){}
    public void Cruise(){}
    public void High(){}
    public void Max(){}
}

[FeatureDeclarations]
internal static class FlightToolbar
{
    static readonly Dictionary<string,MethodInfo> buttons=typeof(FlightButtons).GetMethods(
        BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly).ToDictionary(m=>m.Name);
    static int Code(Device d,string? key)=>key switch{
        "Lower" when d.Gear=>1,"Raise" when d.Gear=>3,"Stop" when d.Gear=>2,"Brake" when d.Gear=>30,
        "Steer" when d.Gear=>31,"Straight" when d.Gear=>32,
        _ when d.Gear=>0,
        "Open" when d.Chute=>1, "Cut" when d.Chute=>3,
        _ when d.Chute=>0,
        "Auto"=>20,"Level"=>24,"Half"=>25,"Full"=>26,
        _ when !d.Glider=>0,
        "Extend"=>1,"Pause"=>2,"Retract"=>3,_=>0};
    public static void Declare()=>Feature.Define("Flight toolbar",f=>{
        var t=typeof(FlightToolbar);
        f.Postfix(typeof(StreamedControlPanelSessionComponent),"GetAvailableActions",t,nameof(Offer),
            args:[typeof(BlockToolsDefinition),typeof(EntityCompositeDefinition)]);
        f.Prefix(typeof(DetailModelButtonToolbarAction),"get_Method",t,nameof(Method));
        f.Prefix(typeof(DetailModelButtonToolbarAction),"TryRun",t,nameof(Run));
    });
    static void Offer(EntityCompositeDefinition block,List<IToolbarAction> __result){
        try{
            var d=Hardware.All.Values.FirstOrDefault(v=>block.Guid==v.Composition||block.Guid==v.Client);
            if(d==null)return;
            foreach(var (name,method) in buttons)
                if(Code(d,name)>0)__result.Add(new DetailModelButtonToolbarAction(method));
        }catch(Exception ex){Feature.HookFailed(typeof(FlightToolbar),nameof(Offer),ex);}
    }
    static bool Method(DetailModelButtonToolbarAction __instance,ref MethodInfo? __result){
        if(__instance.DetailModelType!=typeof(FlightButtons).FullName)return true;
        __result=buttons.GetValueOrDefault(__instance.MethodName??"");
        return false;
    }
    static bool Run(DetailModelButtonToolbarAction __instance,Entity block,ref bool __result){
        if(__instance.DetailModelType!=typeof(FlightButtons).FullName)return true;
        __result=false;
        try{
            if(Sessions.Server is {} s&&block.Scene==s.Scene&&Equipment.active.TryGetValue(block,out var drive)&&
                drive.Owned(s)&&Code(drive.Spec,__instance.MethodName) is >0 and var code){
                Interlocked.Exchange(ref drive.ToolbarCommand,code);
                __result=true;
            }
        }catch(Exception ex){Feature.HookFailed(typeof(FlightToolbar),nameof(Run),ex);}
        return false;
    }
}
