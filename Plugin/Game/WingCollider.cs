using System.Collections.Concurrent;
using System.Reflection;
using Keen.Game2.Simulation.GameSystems.EntityDetection;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Model;
using Keen.VRage.Game.Components.Models;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Definitions;
using Keen.VRage.Core.Game.GameSystems.Queries;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Colliders;
using Keen.VRage.Physics.Queries;
using SE2Core;
using Instance=Keen.VRage.Physics.Colliders.ICompoundCollider.CompoundInstance;
using CatalogBlock=Keen.VRage.Physics.Colliders.ISparseGridCollider.Block;

namespace HaxWings.Game;

// Each scene has its own compound. Never give Havok a mutable shape shared
// between bodies. The stock frame remains child zero, as on a vanilla piston.
internal sealed class WingCollider
{
    static readonly ConcurrentDictionary<Entity,WingCollider> mounted=new();
    static FieldInfo? registry,gridCollider;
    static MethodBase? invalidate,rebuild;
    internal static void Define(Feature f)
    {
        registry=f.NeedField(typeof(GridPhysicsComponent),"_blockToIds");
        gridCollider=f.NeedField(typeof(GridPhysicsComponent),"_sparseCollider");
        invalidate=f.NeedMethod("Keen.VRage.Physics.Havok.Colliders.Large.LargeSimdTreeGridShape","MarkBoundsDirty",args:[]);
        rebuild=f.NeedMethod(typeof(GridPhysicsComponent),"BlockColliderChangedImplementation",
            args:[typeof(CubeBlockComponent),typeof(CubeGridComponent.BlockColliderChangedSource)]);
        f.Prefix(typeof(GridPhysicsComponent),"AddCatalogColliders",typeof(WingCollider),nameof(Catalog));
        f.Postfix(typeof(BlockPhysicsUtils),"TryGetBlockCurrentCollider",typeof(WingCollider),nameof(Current));
        f.Postfix(typeof(CubeBlockComponent),"OnBeforeRemovedFromScene",typeof(WingCollider),nameof(Removed));
    }
    static void Current(Entity block,ref IPhysicsCollider? __result)
    {
        try { CurrentCore(block, ref __result); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(WingCollider), nameof(Current), failure); }
    }

    static void CurrentCore(Entity block,ref IPhysicsCollider? __result)
    {
        if(mounted.TryGetValue(block,out var mount) && mount.Alive)__result=mount.compound;
    }
    // Replace only the wing entry at the actual point of insertion. The small
    // TryGetBlockCustomCollider helper can be inlined by the client.
    static void Catalog(GridPhysicsComponent __instance,ref ReadOnlySpan<CatalogBlock> blocks,
        Span<int> indices,Span<CubeBlockComponent> components)
    {
        try { CatalogCore(__instance, ref blocks, indices, components); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(WingCollider), nameof(Catalog), failure); }
    }

    static void CatalogCore(GridPhysicsComponent __instance,ref ReadOnlySpan<CatalogBlock> blocks,
        Span<int> indices,Span<CubeBlockComponent> components)
    {
        if(mounted.IsEmpty)return;
        CatalogBlock[]? changed=null;
        for(int i=0;i<blocks.Length;i++){
            var candidate=components[indices[i]];
            if(!mounted.TryGetValue(candidate.Entity,out var mount) || mount.disposed || mount.body!=__instance)continue;
            changed??=blocks.ToArray();
            var entry=blocks[i];
            changed[i]=new(entry.BlockIndex,entry.Position,entry.Orientation,mount.compound);
            mount.bound=true;
        }
        if(changed!=null)blocks=changed;
    }
    static void Removed(CubeBlockComponent __instance)
    {
        try { RemovedCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(WingCollider), nameof(Removed), failure); }
    }

    static void RemovedCore(CubeBlockComponent __instance)
    {
        if(mounted.TryRemove(__instance.Entity,out var old))old.Release();
    }

    readonly CubeBlockComponent block;
    readonly GridPhysicsComponent body;
    readonly IPhysics world;
    readonly Device spec;
    readonly ICompoundCollider compound;
    readonly List<IPhysicsCollider> owned=new();
    readonly IPhysicsCollider[] shapes;
    internal IPhysicsCollider? Tread {get;}
    readonly uint[] ids;
    readonly Instance[] updates;
    bool bound,disposed,direct;
    internal string Blocker {get;private set;}="Assembly";
    internal bool Alive=>bound&&!disposed;
    internal float Fraction {get; private set;}
    bool Registered()=>registry!.GetValue(body) is Dictionary<Entity,uint> entries && entries.ContainsKey(block.Entity);
    internal static WingCollider? Mount(Session session,CubeBlockComponent block,Device spec){
        if(mounted.TryGetValue(block.Entity,out var existing))return existing;
        if(block.Grid.Entity.TryGet<GridPhysicsComponent>() is not {} body||
            registry!.GetValue(body) is not Dictionary<Entity,uint> entries||!entries.ContainsKey(block.Entity))return null;
        return new WingCollider(session,block,spec,body);
    }
    WingCollider(Session session,CubeBlockComponent block,Device spec,GridPhysicsComponent body){
        this.spec=spec;this.block=block;this.body=body;
        world=session.SessionComponents.Components.OfType<IPhysics>().Single();
        var original=BlockPhysicsUtils.TryGetBlockCurrentCollider(block.Entity)??throw new InvalidOperationException("Wing housing missing");
        compound=(ICompoundCollider)world.Colliders.AllocateCollider<DynamicCompoundColliderArgs>(
            new DynamicCompoundColliderArgs((spec.Glider?5:1)+spec.Parts,animated:true));
        try{
            if(spec.Glider){
                foreach(var wall in spec.CaseWalls())compound.AddSubCollider(new Instance(Hull(wall)));
            }else compound.AddSubCollider(new Instance(original));
            var templates=new Dictionary<Guid,IPhysicsCollider>();
            if(spec.Gear)Tread=Hull(spec.TireEnvelope(spec.TireRadius));
            shapes=new IPhysicsCollider[spec.Parts];
            for(int i=0;i<shapes.Length;i++){
                if(!templates.TryGetValue(spec.Model(i),out var collider))
                    templates[spec.Model(i)]=collider=Hull(spec.Gear && i<spec.Wheels
                        ? spec.TireEnvelope(spec.HubRadius) : spec.Hull(i));
                shapes[i]=collider;
            }
            ids=new uint[spec.Parts];updates=new Instance[spec.Parts];
            for(int i=0;i<ids.Length;i++)ids[i]=compound.AddSubCollider(At(i,0));
            if(original.TryGetMassProperties(out var mass))compound.SetMassProperties(in mass);
            if(!mounted.TryAdd(block.Entity,this))throw new InvalidOperationException("Wing already mounted");
            block.Grid.BlockColliderChanged(block,CubeGridComponent.BlockColliderChangedSource.Door);
            if(!bound&&Registered()){
                direct=true;
                rebuild!.Invoke(body,[block,CubeGridComponent.BlockColliderChangedSource.Door]);
            }
            if(!bound)throw new InvalidOperationException("Grid did not accept wing collision");
        }catch{
            if(bound)Detach();else {mounted.TryRemove(block.Entity,out _);Release();}
            throw;
        }
    }
    IPhysicsCollider Hull(IEnumerable<Vector3> vertices)
    {
        using Buffer<Vector4> buffer=default;
        foreach(var v in vertices)buffer.Add(new Vector4(v,0));
        var args=new ConvexColliderArgs(buffer);
        args.Parameters.ConvexRadius=.002f;
        args.Parameters.BuildMassProperties=false;
        var collider=world.Colliders.AllocateCollider<ConvexColliderArgs>(args);
        owned.Add(collider);
        return collider;
    }

    float yaw,spring;
    Instance At(int i,float fraction,float steering=0,float compression=0){
        var p=spec.Pose(i,fraction,steering,compression);
        return new(shapes[i],p.Offset,p.Rotation);
    }
    bool Clear(int i,Instance at,WorldTransform parent,bool deploying){
        var transform=new WorldTransform(WorldTransform.Transform((Vector3D)at.Translation,parent),parent.Orientation*at.Orientation);
        using var hits=Keen.VRage.Library.Memory.Buffer.Inline4<NearestQueryHit>("HaxWings leaf");
        // Keep the whole tire for the folding clearance check. Steering a
        // loaded truck must still be possible with its tread on the runway.
        using var query=new ColliderQueryArgs{Collider=deploying&&spec.Gear&&i<spec.Wheels?Tread!:shapes[i],Transform=transform,MaxDistance=0};
        world.QueryCollider(hits,in query,CollisionPreset.Default);
        foreach(var hit in hits){
            if(hit.SeparatingDistance>0||hit.Body==block.Entity.DEntity)continue;
            if(hit.Body==block.Grid.Entity.DEntity){
                // Sparse-grid section hits have no leaf. Never ask Havok to
                // resolve a section as a block, even for our own grid.
                var key=System.Runtime.CompilerServices.Unsafe.BitCast<SubColliderKey,ulong>(hit.SubCollider);
                if((key&uint.MaxValue)==uint.MaxValue)return false;
                if(body.TryGetEntityFromSubCollider(hit.SubCollider)==block.Entity)continue;
            }
            return false;
        }
        return true;
    }
    internal bool Move(float next,bool check,float steering=0,float compression=0){
        if(!Alive||!Registered())return false;
        if(Fraction==next&&steering==yaw&&spring==compression)return true;
        if(check){
            try{
                var parent=block.Data.GetWorldTransform();
                float delta=spec.Gear?Device.YawDelta(yaw,steering):steering-yaw;
                float sweep=MathF.Abs(delta)*(spec.Gear?.4f*spec.Scale:spec.BladeDepth);
                int steps=Math.Max(1,(int)MathF.Ceiling(sweep/.025f));
                int stop=-1;
                for(int k=1;k<=steps&&stop<0;k++){
                    float turn=yaw+delta*k/steps;
                    stop=spec.Obstruction(Fraction+(next-Fraction)*(k-1)/steps,Fraction+(next-Fraction)*k/steps,(i,f)=>{
                        if(!spec.Gear&&next==Fraction&&(i<spec.Sections||spec.Shutter(i)))return true;
                        if(spec.Gear&&next==Fraction&&i>=spec.Wheels&&!spec.WheelLink(i)&&i!=spec.Wheels+2&&i!=spec.Wheels+8&&i!=spec.Wheels+9)return true;
                        return Clear(i,At(i,f,turn,compression),parent,next!=Fraction);
                    });
                }
                if(stop>=0){
                    Blocker=spec.Gear?(spec.Door(stop)?"Gear door":stop<spec.Wheels?"Tire":"Gear strut"):
                        spec.Shutter(stop)?"Wing door":stop>=spec.Sections?"Control surface":"Wing section "+(stop+1);return false;
                }
            }catch(Exception e){
                Blocker="Clearance check";
                Log.Write($"Wing sweep stopped at {Fraction:P1} · {e.Message}");
                return false;
            }
        }
        for(int i=0;i<ids.Length;i++)updates[i]=At(i,next,steering,compression);
        compound.UpdateSubColliderList(ids.AsSpan(),updates.AsSpan());
        var sparse=gridCollider!.GetValue(body);
        if(invalidate!.DeclaringType!.IsInstanceOfType(sparse))invalidate.Invoke(sparse,null);
        Fraction=next;
        yaw=steering;spring=compression;
        return true;
    }
    void RefreshGrid()
    {
        if(direct)rebuild!.Invoke(body,[block,CubeGridComponent.BlockColliderChangedSource.Door]);
        else block.Grid.BlockColliderChanged(block,CubeGridComponent.BlockColliderChangedSource.Door);
    }
    internal void Detach()
    {
        if(disposed || !mounted.TryRemove(block.Entity,out _))return;
        if(Registered()){
            RefreshGrid();
        }
        Release();
    }
    void Release()
    {
        if(disposed)return;
        disposed=true;
        compound.Dispose();
        for(int i=owned.Count-1;i>=0;i--)owned[i].Dispose();
    }
}
