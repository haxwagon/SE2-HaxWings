using System.Runtime.CompilerServices;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Parameters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Parameters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Toolbar;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace HaxWings.Game;

// Only supply measurements for stock conditions that the block lacks.
// SE2 owns the picker, comparisons, actions, selected blocks and serialization.
[FeatureDeclarations]
internal static class WingEvents
{
    static bool Supports(Guid id,Type? type)=>Hardware.All.TryGetValue(id,out var spec)&&
        (spec.Glider && type==typeof(PistonDistanceParameter) ||
         spec.Chute && (type==typeof(WeaponAmmoParameter) || type==typeof(SensorActiveParameter) ||
                        type==typeof(DoorOpenedParameter)));
    static Feature feature=null!;
    static readonly ConditionalWeakTable<Scene,List<Observer>> live=new();
    public static void Declare()=>feature=Feature.Define("HaxWings · Wing and parachute events",f=>{
        f.Postfix(typeof(ParameterPostProcessor),"IsCompatible",typeof(WingEvents),nameof(Compatible));
        f.Prefix(typeof(ParameterPostProcessor),"TryCreateParameter",typeof(WingEvents),nameof(Create));
    });

    static void Compatible(SubclassOf<EntityParameterBase> parameter,Entity e,ref bool __result){
        try{
            if(!__result&&feature.On&&e.TryGet<CubeBlockComponent>() is {} block)
                __result=Supports(block.Definition.Guid,parameter.Type);
        }catch(Exception ex){Feature.HookFailed(typeof(WingEvents),nameof(Compatible),ex);}
    }
    static bool Create(ParameterPostProcessor __instance,SubclassOf<EntityParameterBase> parameter,
        IEntityEvent entityEvent,Entity e,ref EntityParameterBase? __result){
        try{
            if(!feature.On||entityEvent is not EventControllerServerComponent ec||
               e.TryGet<CubeBlockComponent>() is not {} block||!Supports(block.Definition.Guid,parameter.Type)||
               !__instance.Parameters.TryGetValue(parameter,out var native))return true;
            // Preserve the game's own subscription if an SDK update supplies the component.
            foreach(var component in e.Components)
                foreach(var type in native.Types)
                    if(type.IsInstanceOfType(component))return true;
            var watch=new Observer(block,ec,parameter.Type!);
            watch.Info.Type=native.Type;
            watch.Info.Label=native.Label;
            watch.Value.Type=native.Type;
            watch.OnAddedToScene(entityEvent,e);
            live.GetOrCreateValue(e.Scene).Add(watch);
            __result=watch;
            return false;
        }catch(Exception ex){Feature.HookFailed(typeof(WingEvents),nameof(Create),ex);return false;}
    }

    // Defer initial evaluation until the simulation has restored the block.
    [Parameter(ParameterValue.ValueType.Float,"ParameterPistonDistance",false,false)]
    sealed class Observer(CubeBlockComponent block,EventControllerServerComponent controller,Type kind):EntityParameterBase
    {
        internal readonly CubeBlockComponent Block=block;
        internal readonly EventControllerServerComponent Controller=controller;
        bool first=true;
        internal void Read(){
            if(!Equipment.active.TryGetValue(Block.Entity,out var drive)||!drive.Ready)return;
            if(drive.Spec.Chute){
                var status=drive.ChuteState;
                if(kind==typeof(WeaponAmmoParameter))SetValue(status.PackAvailable?1f:0f);
                else if(kind==typeof(SensorActiveParameter))SetValue(status.AutoReady);
                else if(kind==typeof(DoorOpenedParameter))SetValue(status.Open);
                else return;
            }else{
                float value=drive.Spec.LengthMetres(drive.Fraction);
                if(!float.IsFinite(value))return;
                SetValue(value);
            }
            if(first){first=false;Controller.Evaluate();}
        }
        public override void OnBeforeRemovedFromScene(){
            if(_entity!=null&&live.TryGetValue(_entity.Scene,out var list))list.Remove(this);
            base.OnBeforeRemovedFromScene();
        }
    }

    // Equipment calls this after accepting collision poses on the owned
    // single-player server. Never report the requested target as actual travel.
    internal static void Poll(Scene scene,Func<CubeBlockComponent,bool> owned){
        try{
            if(!feature.On||!live.TryGetValue(scene,out var list)||list.Count==0)return;
            bool Valid(CubeBlockComponent b)=>scene.IsEntityAlive(b.Entity.DEntity)&&!b.IsDestroyed&&owned(b);
            foreach(var watch in list)
                if(Valid(watch.Controller.Block)&&Valid(watch.Block))watch.Read();
        }catch(Exception ex){Feature.HookFailed(typeof(WingEvents),nameof(Poll),ex);}
    }
}
