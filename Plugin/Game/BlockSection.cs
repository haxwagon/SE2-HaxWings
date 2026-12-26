using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel.Views;
using Keen.VRage.Multiplayer.SecureIds;
using SE2Core;

namespace HaxWings.Game;

// The stock block inspector creates its property list asynchronously. Wait for
// the model actually being inspected to agree with the resolved selection.
[FeatureDeclarations]
internal sealed partial class BlockSection
{
    static readonly ConditionalWeakTable<BlockControlsScreen,BlockSection> Hosts=new();
    static FieldInfo? inspected,pending;
    static Feature feature=null!;
    internal static bool Available=>feature?.On==true;
    readonly BlockControlsScreen screen;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(100)};
    readonly Border slot=new(){IsVisible=false,Margin=new Thickness(0,0,0,14)};
    ControlPanelEntityViewModel[]? selected;
    static void Guard(Action action)=>feature.Run(action);

    public static void Declare()
    {
        feature=Feature.Define("HaxWings block controls",f=>{
            inspected=f.NeedField(typeof(ControlPanelViewModel),"_inspectedBlocks");
            pending=f.NeedField(typeof(ControlPanelViewModel),"_pendingSelectionChanges");
            f.Postfix(typeof(BlockControlsScreen),"OnDataContextChanged",typeof(BlockSection),nameof(Watch));
        });
    }
    static void Watch(BlockControlsScreen __instance)
    {
        try { WatchCore(__instance); }
        catch (Exception failure) { SE2Core.Feature.HookFailed(typeof(BlockSection), nameof(Watch), failure); }
    }

    static void WatchCore(BlockControlsScreen __instance)
    {
        if(__instance.DataContext is ControlPanelViewModel)
            Hosts.GetValue(__instance,v=>new BlockSection(v));
    }
    BlockSection(BlockControlsScreen view)
    {
        screen=view;
        timer.Tick+=(_,_)=>Guard(Update);
        view.AttachedToVisualTree+=(_,_)=>timer.Start();
        view.Loaded+=(_,_)=>timer.Start();
        // Avalonia walks child lists by index during detachment. Removing a lab
        // workspace or clearing slot.Child in that traversal can crash the terminal.
        view.DetachedFromVisualTree+=(_,_)=>{
            timer.Stop();
            Dispatcher.UIThread.Post(()=>Guard(Clear),DispatcherPriority.Send);
        };
        if(view.IsLoaded)timer.Start();
    }
    List<ControlPanelEntityViewModel>? Read()
    {
        if(!screen.IsEffectivelyVisible || screen.DataContext is not ControlPanelViewModel vm ||
            vm.BlockTerminalSelection.Count==0 || pending!.GetValue(vm) is not 0 ||
            inspected!.GetValue(vm) is not List<ControlPanelEntityViewModel> {Count:>0} shown ||

            shown.Any(b=>b.VisualsDetailModel?.BlockDefinition==null)||
            !shown.Any(b=>Owns(b)))return null;
        var ours=shown.Where(Owns).Select(b=>Hardware.All[b.VisualsDetailModel!.BlockDefinition!.Guid]).ToArray();
        if(!ours.All(d=>d.Glider||d.Gear&&!d.FixedGear) &&
            (ours.Length!=shown.Count||ours.Any(d=>d.Gear!=ours[0].Gear||d.Chute!=ours[0].Chute)))return null;
        return shown.DistinctBy(b=>b.Model.EntityId).ToList();
    }
    bool Matches()=>selected!=null && Read() is {} shown && selected.SequenceEqual(shown);
    void Clear()
    {
        slot.Resources.Remove(DeployKey);refreshDeployment=null;
        Disconnect();
        selected=null;
        slot.Child=null;
        slot.IsVisible=false;
    }
    void Update()
    {
        var item=Read();
        if(item==null ? selected!=null : selected==null || !selected.SequenceEqual(item))
        {
            Clear();
            if(item==null || screen.Content is not Grid grid)return;
            var scroll=grid.Children.OfType<ScrollViewer>().FirstOrDefault(s=>Grid.GetRow(s)==4);
            if(scroll==null)return;
            if(scroll.Content is ItemsControl stock){
                var wrapper=new StackPanel{Tag="Hax.BlockControls"};
                scroll.Content=null;
                wrapper.Children.Add(stock);
                scroll.Content=wrapper;
            }
            if(scroll.Content is not StackPanel {Tag:"Hax.BlockControls"} host)return;
            if(!host.Children.Contains(slot))host.Children.Insert(0,slot);
            selected=item.ToArray();
            slot.Child=BuildSelection(host);
            slot.IsVisible=true;
            scroll.Offset=default;
            Log.Write($"Control Panel opened for {selected.Length} blocks");
        }
        if(selected!=null){Refresh();refreshDeployment?.Invoke();}
    }
    internal sealed class Ticket(EntityId id){
        public EntityId Id=id;
        public int Order,RequestedLength=-1;
        public int RequestForward=int.MinValue;
        public volatile int Forward=int.MinValue;
        public int RequestMin=-1,RequestMax=-1;
        public volatile int MinMm=-1,MaxMm=-1;
        public volatile int Length=-1,Primary=-1,Secondary=-1,Motion=-1;
        public volatile string State="Reading flight equipment…";
    }
    internal static volatile Ticket[]? Active;
    Ticket[]? group;
    TextBlock? status;
    Action? readControls;
    void Disconnect(){if(Active==group)Active=null;group=null;status=null;readControls=null;}
    void Refresh(){
        if(status==null||group==null)return;
        readControls?.Invoke();
        if(group.Length==1){status.Text=group[0].State;return;}
        var states=group.GroupBy(t=>t.State).OrderByDescending(g=>g.Count()).ToArray();
        status.Text=$"{group.Length} selected"+(states.Length>1?" · Mixed":"")+"\n"+
            string.Join("\n",states.Take(3).Select(g=>$"{g.Count()} × {g.Key}"))+
            (states.Length>3?$"\n+{states.Length-3} more states":"");
    }
    static bool Owns(ControlPanelEntityViewModel b)=>Hardware.All.ContainsKey(b.VisualsDetailModel!.BlockDefinition!.Guid);
    Control BuildSelection(StackPanel host){
        var all=selected!;
        var own=all.Where(Owns).ToArray();
        var first=own[0].VisualsDetailModel!.BlockDefinition!.Guid;
        if(all.Length!=own.Length||own.Any(b=>Hardware.All[b.VisualsDetailModel!.BlockDefinition!.Guid].Gear!=Hardware.All[first].Gear))
            return SharedDeployment(host,all,own);
        return Create(own[0].Model.EntityId,first);
    }
    Control Create(EntityId id,Guid definition){
        var specs=selected!.Select(b=>Hardware.All[b.VisualsDetailModel!.BlockDefinition!.Guid]).ToArray();
        var spec=specs[0];
        var tickets=group=Active=selected!.Select(b=>new Ticket(b.Model.EntityId)).ToArray();
        var t=tickets[0];
        void Send(int order){
            if(Active!=tickets||!Matches())return;
            foreach(var target in tickets)Interlocked.Exchange(ref target.Order,order);
        }
        var buttons=new WrapPanel();
        void Add(string text,int order)=>buttons.Children.Add(Command(text,()=>Send(order)));

        var rows=new StackPanel{Spacing=5};
        void Mode(string name,string[] labels,int[] orders,Func<Ticket,int> index){
            var control=new Choice(rows,name,labels,i=>Send(orders[i]));
            readControls+=()=>control.Show(Common(tickets,index));
        }
        if(spec.Gear){
            bool fixedOnly=specs.All(d=>d.FixedGear);
            Mode(fixedOnly?"Strut":"Gear",fixedOnly?["Extend","Stop","Shorten"]:["Lower","Stop","Raise"],[1,2,3],v=>v.Motion);
            var length=Label("Deployed length");
            var slider=new Keen.Game2.Client.UI.Library.Controls.ContentControls.SliderControl{
                Minimum=0,Maximum=100,Increment=1,Rounding=0,TickFrequency=1,IsSnapToTickEnabled=true,
                MinHeight=32,Name="PART_Slider",FormatString="{0:0}%",IsEnabled=false};
            TerminalRow.Add(rows,length,slider);
            bool init=false;
            void Caption(int n){
                var lo=specs.Min(d=>d.DeployedLength(n));
                var hi=specs.Max(d=>d.DeployedLength(n));
                length.Text="Deployed length   "+(lo==hi?$"{lo:0.###} m":$"{lo:0.###}–{hi:0.###} m");
            }
            Button? midpoint=null;
            void SetLength(){
                if(!slider.IsEnabled||Active!=tickets||!Matches())return;
                int n=(int)Math.Round(slider.Value);
                Caption(n);
                if(midpoint!=null)midpoint.IsVisible=false;
                foreach(var member in tickets)Interlocked.Exchange(ref member.RequestedLength,n);
            }
            midpoint=Command("Apply 50% to all",SetLength);
            midpoint.IsVisible=false;rows.Children.Add(midpoint);
            slider.ValueChanged+=(_,_)=>Guard(SetLength);
            readControls+=()=>{
                if(init||tickets.Any(t=>t.Length<0))return;
                init=true;
                int n=Common(tickets,t=>t.Length);
                slider.Value=n<0?50:n;
                if(n<0){length.Text="Deployed length    Mixed";midpoint.IsVisible=true;}else Caption(n);
                slider.IsEnabled=true;
            };
            if(specs.All(d=>d.VerticalGear)){
                var title=Label("Forward angle");
                var angle=new Keen.Game2.Client.UI.Library.Controls.ContentControls.SliderControl{
                    Minimum=-180,Maximum=180,Increment=1,Rounding=0,TickFrequency=1,IsSnapToTickEnabled=true,
                    MinHeight=32,Name="PART_Slider",FormatString="{0:0}°",IsEnabled=false};
                TerminalRow.Add(rows,title,angle);
                void SetAngle(int degrees){
                    if(!angle.IsEnabled||Active!=tickets||!Matches())return;
                    title.Text="Forward angle";
                    foreach(var member in tickets)Interlocked.Exchange(ref member.RequestForward,degrees);
                }
                angle.ValueChanged+=(_,_)=>Guard(()=>SetAngle((int)Math.Round(angle.Value)));
                var reset=Command("Reset to 0°",()=>{
                    if(angle.Value==0)SetAngle(0);
                    else angle.Value=0;
                });
                reset.IsEnabled=false;
                rows.Children.Add(reset);
                readControls+=()=>{
                    if(angle.IsEnabled||tickets.Any(v=>v.Forward==int.MinValue))return;
                    int first=tickets[0].Forward;
                    bool mixed=tickets.Any(v=>v.Forward!=first);
                    if(mixed)title.Text="Forward angle · Mixed";
                    angle.Value=mixed?0:first;
                    angle.IsEnabled=reset.IsEnabled=true;
                };
                ToolTip.SetTip(angle,"Wheel direction when deployed. Positive turns right from the block's forward direction. Steering follows this angle.");
            }
            Mode("Brake",["On","Off"],[33,34],v=>v.Primary);
            Mode("Steering",["On","Off"],[31,32],v=>v.Secondary);
            ToolTip.SetTip(slider,"Pivot to axle. Unload wheels to adjust. Mixed sizes share the same travel percentage.");
        }else if(spec.Chute){
            Add("Deploy",1);Add("Cut & repack",3);
            int[] heights=[0,50,100,200,300,500,750,1000,1500,2000,3000,5000];
            Mode("Auto deploy",heights.Select(h=>h==0?"Off":h+" m").ToArray(),
                heights.Select(h=>h==0?10:10000+h).ToArray(),v=>Array.IndexOf(heights,v.Primary));
        }else{
            Mode("Control surface",["Automatic","Pitch","Roll","Yaw","Neutral","Flaps 12°","Flaps 25°"],
                [20,21,22,23,24,25,26],v=>v.Primary);
            if(specs.All(d=>d.Glider)){
                Mode("Wing",["Extend","Pause","Retract"],[1,2,3],v=>v.Motion);
                bool mixedSizes=specs.Any(d=>d.SpanMm!=spec.SpanMm);
                void Limit(bool lower){
                    string title=lower?"Minimum length":"Maximum length";
                    var label=Label(title);
                    var slider=new Keen.Game2.Client.UI.Library.Controls.ContentControls.SliderControl{
                        Minimum=0,Maximum=mixedSizes?100:spec.SpanMm/1000d,
                        Increment=mixedSizes?1:.01,Rounding=mixedSizes?0:3,
                        MinHeight=32,Name="PART_Slider",FormatString=mixedSizes?"{0:0}%":"{0:0.###} m",IsEnabled=false};
                    TerminalRow.Add(rows,label,slider);
                    bool syncing=false;
                    void Set(){
                        if(syncing||!slider.IsEnabled||Active!=tickets||!Matches())return;
                        for(int i=0;i<tickets.Length;i++){
                            int mm=(int)Math.Round(slider.Value*(mixedSizes?specs[i].SpanMm/100d:1000d));
                            if(lower)Interlocked.Exchange(ref tickets[i].RequestMin,mm);
                            else Interlocked.Exchange(ref tickets[i].RequestMax,mm);
                        }
                    }
                    slider.ValueChanged+=(_,_)=>Guard(Set);
                    readControls+=()=>{
                        if(tickets.Any(v=>v.MinMm<0||v.MaxMm<0||Volatile.Read(ref v.RequestMin)>=0||Volatile.Read(ref v.RequestMax)>=0))return;
                        int Value(int i){
                            int mm=lower?tickets[i].MinMm:tickets[i].MaxMm;
                            return mixedSizes?(int)Math.Round(mm*100d/specs[i].SpanMm):mm;
                        }
                        int first=Value(0);
                        bool mixed=Enumerable.Range(1,tickets.Length-1).Any(i=>Value(i)!=first);
                        label.Text=title+(mixed?" · Mixed":mixedSizes?" · Relative":"");
                        syncing=true;
                        try{
                            slider.Value=mixedSizes?first:first/1000d;
                            slider.IsEnabled=true;
                        }finally{syncing=false;}
                    };
                    ToolTip.SetTip(slider,"Measured from the case. Retract stops at minimum and Extend stops at maximum. Mixed sizes use percentage of full span.");
                }
                Limit(true);Limit(false);
                if(tickets.Length==1){Add("Extend pair",4);Add("Retract pair",5);}
            }
        }
        status=Label(t.State);
        var pane=new StackPanel{Spacing=6,Children={rows,buttons,status}};
        if(spec.Chute)
            ToolTip.SetTip(status,"Event Controller conditions\nWeapon Ammo > 50% — packed\nSensor Active — armed and ready\nDoor Opened — deployed");
        if(spec.Gear)
            ToolTip.SetTip(rows,"Steering is limited to 55° at taxi speed. Unload wheels before changing reach or raising gear.");
        else if(tickets.Length==1)
            pane.Children.Add(Label(spec.Chute?"Climb above the selected ground clearance to arm. Cut & repack keeps the height. Manual deploy works while disarmed.":
                spec.Glider?"Retract moves to minimum. Extend moves to maximum. Pair uses each wing’s own limits. Surfaces center during travel.":
                "Automatic follows pilot input. Neutral holds the surface flush.",15));
        return pane;
    }
    static TextBlock Label(string text,int size=16)=>new(){
        Text=text,FontSize=size,Foreground=Brush.Parse("#DDECF6"),TextWrapping=TextWrapping.Wrap
    };
    internal static Button Command(string text,Action run)=>TerminalRow.ActionButton(text,run);
}
