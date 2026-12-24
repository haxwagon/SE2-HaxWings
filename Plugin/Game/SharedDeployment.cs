using Avalonia.Controls;
using Member=Keen.Game2.Client.UI.TerminalScreen.ControlPanel.ControlPanelEntityViewModel;
using Offer=System.Tuple<Keen.Game2.Client.UI.TerminalScreen.ControlPanel.ControlPanelEntityViewModel[],System.Func<bool>,System.Func<int>,System.Action<int>>;

namespace HaxWings.Game;

internal sealed partial class BlockSection
{
    const string DeployKey="Hax.Deployment.1";
    Action? refreshDeployment;

    // Only retractable devices opt in. Never map Stow to cutting a parachute.
    Control SharedDeployment(StackPanel host,Member[] all,Member[] own){
        var tickets=group=Active=own.Select(b=>new Ticket(b.Model.EntityId)).ToArray();
        bool Ready()=>Active==tickets&&Matches()&&tickets.All(t=>t.Motion>=0);
        void Send(int index){
            if(Ready())foreach(var t in tickets)Interlocked.Exchange(ref t.Order,index+1);
        }
        var offer=new Offer(own,Ready,()=>Common(tickets,t=>t.Motion),Send);
        slot.Resources[DeployKey]=offer;
        var panel=new StackPanel{Spacing=5};
        panel.Children.Add(Label($"{all.Length} deployable blocks"));
        Offer[] Peers()=>host.Children.OfType<Border>()
            .Select(c=>c.Resources.TryGetValue(DeployKey,out var o)?o:null).OfType<Offer>()
            .Where(o=>o.Item1.All(all.Contains)).ToArray();
        bool Complete(Offer[] peers)=>peers.FirstOrDefault()==offer&&
            peers.Sum(o=>o.Item1.Length)==all.Length&&peers.SelectMany(o=>o.Item1).Distinct().Count()==all.Length;
        var row=new Choice(panel,"Position",["Deploy","Pause","Stow"],i=>{
            var peers=Peers();
            if(Complete(peers)&&peers.All(o=>o.Item2()))foreach(var o in peers)o.Item4(i);
        });
        refreshDeployment=()=>{
            var peers=Peers();
            if(!(slot.IsVisible=Complete(peers)))return;
            row.Row.IsEnabled=peers.All(o=>o.Item2());
            row.Show(Common(peers,o=>o.Item3()));
        };
        return panel;
    }
}
