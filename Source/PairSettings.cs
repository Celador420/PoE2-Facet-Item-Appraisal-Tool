using FacetLink;
using Key=System.Windows.Input.Key;

namespace Facet;
internal sealed partial class Desk
{
    private PairKeys bindings=PairKeys.Default;
    private static string BindingPath=>Path.Combine(Settings.Local,"paired-keys.json");
    private bool syncing,applying;
    private string? keyNotice;
    private string KeysLabel=>PairKeys.Label(bindings.Full)+"   ·   "+PairKeys.Label(bindings.Quick);
    private string PairTip=>PairKeys.Label(bindings.Full)+" opens the editor. Choose your filters and press Search. "+
        PairKeys.Label(bindings.Quick)+" checks prices on the floating card. Drag the title to move it. Pin holds the card between checks.";
    private static PairKeys? LoadPair(){
        try{
            if(!File.Exists(BindingPath))return null;
            return JsonSerializer.Deserialize<PairKeys>(File.ReadAllText(BindingPath)) is {Valid:true} keys?keys:null;
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){return null;}
    }
    private async Task SyncBindings(){
        if(host==null||!linked||preview||syncing)return;
        syncing=true;
        var saved=LoadPair();
        var reply=await host.Control(saved==null?new(PairAction.Read):new(PairAction.Change,saved),25000);
        syncing=false;
        if(!linked||closed)return;
        if(reply?.Active is { } current)bindings=current;
        keyNotice=reply?.Status switch{
            PairStatus.Ok=>null,PairStatus.Conflict=>"Your saved shortcut is in use. Choose another key below.",
            _=>"Sidekick is still starting or disconnected. Use Apply to retry."
        };
        if(!SetMouseBinding(bindings))keyNotice=MouseError;
        RefreshStatus();
        if(inspecting)SettingsView();else if(selected==null)Home();
    }
    internal static string? BindingFor(int code,ModifierKeys mods){
        if((mods&~(ModifierKeys.Control|ModifierKeys.Shift|ModifierKeys.Alt))!=0)return null;
        string? key=code switch{>=0x70 and <=0x7A=>"F"+(code-0x6F),
            >=0x30 and <=0x39 or >=0x41 and <=0x5A=>((char)code).ToString(),_=>null};
        if(key==null)return null;
        var combined=(mods.HasFlag(ModifierKeys.Control)?"Ctrl+":"")+
            (mods.HasFlag(ModifierKeys.Shift)?"Shift+":"")+(mods.HasFlag(ModifierKeys.Alt)?"Alt+":"")+key;
        return PairKeys.Accepted(combined)?combined:null;
    }
    private FrameworkElement ShortcutEditor(){
        var draft=bindings;
        string hint="Choose a shortcut, press Mouse 4 / 5, F1–F11 or a Ctrl / Alt combination, then Apply. Use an unbound button.";
        var info=Txt(keyNotice??(syncing?"Waiting for Sidekick…":hint),13,keyNotice==null?Muted:Gold,false,true,M(0,8));
        Button? listening=null;
        Button full=null!,quick=null!,apply=null!,reset=null!;
        void Notice(string msg,bool error=false){info.Text=msg;info.Foreground=Paint(error?Gold:Muted);}
        void Keys(){
            full.Content=ReferenceEquals(full,listening)?"Press keys…":PairKeys.Label(draft.Full);
            quick.Content=ReferenceEquals(quick,listening)?"Press keys…":PairKeys.Label(draft.Quick);
            apply.IsEnabled=listening==null&&!syncing&&!applying&&draft.Valid;
            full.IsEnabled=quick.IsEnabled=reset.IsEnabled=!syncing&&!applying;
        }
        void Stop(){listening=null;Keys();Notice(hint);}
        Button Recorder(bool primary){
            Button b=null!;
            b=Btn("",()=>{
                if(listening==b){Stop();return;}
                listening=b;b.Focus();Keys();Notice("Press your shortcut now. Esc cancels. Avoid keys used by the game.");
            },Raised,Ink);
            b.Width=171;b.ToolTip=primary?"Open Sidekick with Facet":"Quick appraisal without opening Sidekick";
            b.LostKeyboardFocus+=(_,_)=>{if(listening==b)Stop();};
            void Pick(string next){
                draft=primary?draft with {Full=next}:draft with {Quick=next};
                listening=null;Keys();
                Notice(draft.Valid?"Press Apply to use both shortcuts immediately.":"Choose two different shortcuts.",!draft.Valid);
            }
            b.PreviewMouseDown+=(_,e)=>{
                if(listening!=b||e.ChangedButton is not (MouseButton.XButton1 or MouseButton.XButton2))return;
                e.Handled=true;
                Pick(e.ChangedButton==MouseButton.XButton1?"Mouse 4":"Mouse 5");
            };
            b.PreviewKeyDown+=(_,e)=>{
                if(listening!=b)return;
                e.Handled=true;
                if(e.IsRepeat)return;
                var key=e.Key==Key.System?e.SystemKey:e.Key;
                if(key==Key.Escape){Stop();return;}
                int code=KeyInterop.VirtualKeyFromKey(key);
                if(code is >=0xA0 and <=0xA5 or 0x5B or 0x5C)return;
                var next=BindingFor(code,Keyboard.Modifiers);
                if(next==null){Notice("Use F1–F11 or Ctrl / Alt with a letter or digit. Copy and system keys are reserved.",true);return;}
                Pick(next);
            };
            return b;
        }
        full=Recorder(true);quick=Recorder(false);
        apply=Btn("Apply",async ()=>{
            if(!draft.Valid||syncing||applying)return;
            applying=true;Keys();
            Notice("Checking for shortcut conflicts…");
            try{
                if(UsesSideButton(draft)&&!SetMouseBinding(draft)){Notice(MouseError,true);return;}
                var reply=preview?new PairReply(PairStatus.Ok,draft):host==null?null:await host.Control(new(PairAction.Change,draft),4000);
                if(!linked||closed)return;
                if(reply is not {Status:PairStatus.Ok,Active:{} actual}||actual!=draft){
                    Notice(reply?.Status==PairStatus.Conflict?"Sidekick already uses one of those keys. Choose another.":"Could not reach Sidekick. Try again when it has started.",true);
                    return;
                }
                bindings=actual;keyNotice=null;RefreshStatus();
                if(!preview)Settings.AtomicWrite(BindingPath,JsonSerializer.Serialize(actual));
                Notice("Shortcuts saved. They are active now in paired mode.");
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException){
                Notice("Shortcuts work for this session. Could not save them to Local.",true);
            }finally{SetMouseBinding(bindings);applying=false;Keys();}
        },Mint,Deep);
        reset=Btn("Defaults",()=>{draft=PairKeys.Default;listening=null;Keys();Notice("Press Apply to restore the defaults.");},Raised,Ink);
        Keys();
        var fields=new WrapPanel();
        Stack(Txt("Sidekick + Facet",14,Ink,true,false,M(0,0,0,6)),full).WithMargin(M(0,0,14,0)).AddTo(fields);
        Stack(Txt("Quick card",14,Ink,true,false,M(0,0,0,6)),quick).WithMargin(M(0,0,14,0)).AddTo(fields);
        Row(apply,Spacer(8),reset).WithMargin(M(0,24,0,0)).AddTo(fields);
        return Box(Stack(fields,info),Card,9,M(15,12,15,12),M(0,0,0,8));
    }
}
