using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using System.Text;
using Sidekick.Common.Platform;
using Sidekick.Common.Settings;
using Sidekick.Common.Settings.Input;
using Sidekick.Common.Ui.Views;
using FacetLink;
namespace Sidekick.Modules.Items.FacetLink;

// Only the existing item-check handler and the quick key can hand a copy to Facet.
// Rendering a page or refreshing the trade results never submits another item.
internal sealed class FacetInbox(Func<Request,Task<Brief>> deliver)
{
    internal sealed record Pending(Request Copy,Task<Brief> Reply){
        private int consumed,reported;
        private readonly long born=Environment.TickCount64;
        public string Item=>Copy.Item;
        internal bool Claim()=>Environment.TickCount64-born<8000&&Interlocked.Exchange(ref consumed,1)==0;
        internal bool Finish()=>Interlocked.Exchange(ref reported,1)==0;
    }
    internal bool Current(Pending job)=>ReferenceEquals(job,Volatile.Read(ref pending));
    private Pending? pending;
    private readonly object gate=new();
    private Task tail=Task.CompletedTask;
    private long sequence;
    public Pending? Find(string? item){
        var p=Volatile.Read(ref pending);
        return p?.Copy.Action==CardAction.Sidekick && string.Equals(p.Item,item,StringComparison.Ordinal)?p:null;
    }
    public Pending? Submit(CardAction action,nint target,string? text) {
        lock(gate)return SubmitNext(action,target,text);
    }
    private Pending? SubmitNext(CardAction action,nint target,string? text) {
        Volatile.Write(ref pending,null);
        if(target==0)return null;
        if(!Wire.IsItem(text)){
            text="";action=action==CardAction.Sidekick?CardAction.Clear:CardAction.Missing;
        }
        var packet=new Request(Interlocked.Increment(ref sequence),action,target.ToInt64(),text!);
        // A quick check and a normal check can finish copying closer together
        // than Windows can open the two pipes. Keep them in click order.
        var task=Deliver(tail,packet);
        tail=task;
        if(action is not (CardAction.Sidekick or CardAction.Quick))return null;
        var job=new Pending(packet,task);
        Volatile.Write(ref pending,job);
        return job;
    }
    internal Task Complete(Pending job,AskUpdate update){
        lock(gate){
            if(!Current(job)||job.Copy.Action!=CardAction.Quick||update.For!=job.Copy.Number||
               !update.Valid||!job.Finish())return Task.CompletedTask;
            var result=new Request(++sequence,CardAction.Price,job.Copy.Target,"",update);
            return tail=Deliver(tail,result);
        }
    }
    private async Task<Brief> Deliver(Task previous,Request packet){
        try{await previous.ConfigureAwait(false);return await deliver(packet).ConfigureAwait(false);}
        catch(Exception){return Brief.Error("Facet unavailable","Open Sidekick + Facet together to restore local checks. The offer list still works.");}
    }
}
internal static class FacetSession
{
    internal static volatile PairKeys? DesktopKeys;
    internal static string Shortcut=>DesktopKeys?.Quick??PairKeys.Default.Quick;
    private static int serving;
    internal static void Serve(QuickCheckKeybindHandler quick,IServiceProvider? services,IApplicationService? app){
        if(!Connected||app==null||services==null||Interlocked.Exchange(ref serving,1)!=0)return;
        WindowsSession.Ready(app);
        _=Task.Run(()=>PairControl.Listen(Id,Owner,async command=>{
            if(command.Action==PairAction.Exit)return new PairReply(PairStatus.Ok);
            var full=services.GetRequiredService<global::Sidekick.Modules.Items.Keybinds.PriceCheckItemKeybindHandler>();
            PairKeys Current()=>new(full.Keybinds.FirstOrDefault()??"",quick.Keybinds.FirstOrDefault()??"");
            if(command.Action is PairAction.Mouse4 or PairAction.Mouse5){
                string key=command.Action==PairAction.Mouse4?"Mouse 4":"Mouse 5";
                if(Game()==0||DesktopKeys is not {Valid:true} saved||saved!=Current())return new PairReply(PairStatus.Unavailable);
                try{
                    if(saved.Quick==key&&quick.IsValid(key))await quick.Execute(key);
                    else if(saved.Full==key&&full.IsValid(key))await full.Execute(key);
                    else return new PairReply(PairStatus.Unavailable);
                    return new PairReply(PairStatus.Ok);
                }catch(Exception){return new PairReply(PairStatus.Unavailable);}
            }
            // The first settings request can overlap Sidekick registering its handlers.
            // Wait briefly for the two native lists, including an intentional unbound key.
            for(int retry=0;retry<30&&(full.Keybinds.Count==0||quick.Keybinds.Count==0);retry++)
                await Task.Delay(20);
            if(command.Action==PairAction.Change&&command.Keys is {} next){
                var inputs=services.GetRequiredService<IInputProvider>();
                if(next.Conflict(inputs.UsedKeybinds,Current()))return new PairReply(PairStatus.Conflict,Current());
                var prior=DesktopKeys;
                try{
                    DesktopKeys=next;
                    // Rebuild only the two existing key handlers. The stock profile is untouched.
                    await full.Initialize();
                    await quick.Initialize();
                    if(Current()!=next)throw new InvalidOperationException("Shortcut conflict");
                }catch(Exception){
                    DesktopKeys=prior;
                    await full.Initialize();await quick.Initialize();
                    return new PairReply(PairStatus.Unavailable,Current());
                }
            }
            return new PairReply(PairStatus.Ok,Current());
        },app.Shutdown,CancellationToken.None));
    }
    private static readonly int Owner;
    private static readonly Guid Id;
    internal static readonly bool Connected;
    internal static readonly FacetInbox Inbox=new(Send);
    static FacetSession(){
        Connected=Wire.Parse(Environment.GetEnvironmentVariable(Wire.Variable),out Owner,out Id);
        // Keep the session name out of the web view and other subsequently launched processes.
        Environment.SetEnvironmentVariable(Wire.Variable,null);
        if(Connected)WindowsSession.Register(Owner);
    }
    private static async Task<Brief> Send(Request r){
        using var limit=new CancellationTokenSource(2500);
        return await Wire.Exchange(Owner,Id,r,limit.Token).ConfigureAwait(false);
    }
    [DllImport("user32.dll")]private static extern nint GetForegroundWindow();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int GetWindowText(nint handle,StringBuilder result,int n);
    internal static bool IsPoe2(string title)=>title is "Path of Exile 2" or "Path of Exile 2 (Steam)" or "Path of Exile 2 (64-bit)";
    internal static nint Game(){
        if(!Connected||!OperatingSystem.IsWindows())return 0;
        var h=GetForegroundWindow();var title=new StringBuilder(108);
        return h!=0&&GetWindowText(h,title,title.Capacity)>0&&IsPoe2(title.ToString())?h:0;
    }
    internal static void Offer(nint game,string? copy){
        if(!Connected)return;
        Inbox.Submit(CardAction.Sidekick,game,copy);
    }
}
// No extra keyboard listener. Sidekick dispatches exactly the chosen binding.
internal sealed class QuickAction
{
    private int running;
    internal async Task Run(Func<nint> game,Func<Task<string?>> copy,Action close,FacetInbox inbox,Action<FacetInbox.Pending>? checkedItem=null){
        if(Interlocked.Exchange(ref running,1)!=0)return;
        try{
            var target=game();
            if(target==0)return;
            close();
            if(game()!=target)return;
            string? text;
            try{text=await copy().ConfigureAwait(false);}
            catch(Exception){text=null;}
            if(game()!=target)return;
            var job=inbox.Submit(CardAction.Quick,target,text);
            if(job!=null)checkedItem?.Invoke(job);
        }finally{Volatile.Write(ref running,0);}
    }
}
internal sealed class QuickCheckKeybindHandler(
    ISettingsService settings,
    IProcessProvider process,
    IClipboardProvider clipboard,
    IViewLocator views,
    IServiceScopeFactory? scopes=null,
    IServiceProvider? rootServices=null,
    IApplicationService? application=null
) : KeybindHandler(settings,SettingKeys.KeyOpenPriceCheck)
{
    private readonly QuickAction action=new();
    private readonly QuickPricing? pricing=scopes==null?null:new QuickPricing(scopes,FacetSession.Inbox);
    internal Task Latest {get;private set;}=Task.CompletedTask;
    internal Func<nint> GameWindow{get;init;}=FacetSession.Game;
    private readonly ISettingsService config=settings;
    protected override async Task<List<string?>> GetKeybinds(){
        FacetSession.Serve(this,rootServices,application);
        if(!FacetSession.Connected||(FacetSession.DesktopKeys?.Full??await config.GetStringAsync(SettingKeys.KeyOpenPriceCheck))==FacetSession.Shortcut)return [];
        return [FacetSession.Shortcut];
    }
    public override bool IsValid(string keybind)=>keybind==FacetSession.Shortcut&&process.IsPathOfExileInFocus&&GameWindow()!=0;
    public override Task Execute(string keybind){
        if(!IsValid(keybind))return Task.CompletedTask;
        // Request one advanced copy for tiers, modifier groups and exact ranges.
        // On a miss this path returns just a local hint, never a replay of the key.
        return action.Run(()=>process.IsPathOfExileInFocus?GameWindow():0,()=>clipboard.Copy(withAlt:true),
            ()=>{if(views.IsOpened(SidekickViewType.Overlay))views.Close(SidekickViewType.Overlay);},FacetSession.Inbox,
            job=>{if(pricing!=null)Latest=pricing.Run(job);});
    }
}
