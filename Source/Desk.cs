using System.Windows.Threading;
using System.Diagnostics;
namespace Facet;
using FacetLink;
internal sealed partial class Desk:Window
{
    internal sealed record Entry(Item Item,bool Sample=false){
        internal readonly string CleanCopy=WithoutNote(Item.Original);
        internal readonly SearchChoice Search=new();
        internal Quote? Manual;internal long QuotedAt;
    }
    private readonly Preferences prefs;
    private readonly Catalogue catalogue;
    private readonly Market market;
    private readonly Market offline=new("",false);
    private readonly Dictionary<string,string> samples;
    private readonly List<Entry> history=new(),reviewed=new(),saved=new();
    private readonly CopyGesture gesture=new();
    private readonly CancellationTokenSource lifetime=new();
    private CancellationTokenSource? activeRefresh;
    private readonly DispatcherTimer expiry=new(){Interval=TimeSpan.FromSeconds(30)};
    private readonly DispatcherTimer refreshTimer=new(){Interval=TimeSpan.FromMinutes(10)};
    private readonly Popup? popup;
    private readonly ContentControl center=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
    private readonly ContentControl rail=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
    private readonly TextBlock feed=Txt("",12,Dim);
    private readonly TextBlock status=Txt("",12,Muted,true);
    private readonly Border signal=Dot();
    private readonly Button pasteButton;
    private readonly ContentControl pinSlot=new(){VerticalContentAlignment=VerticalAlignment.Center};
    private readonly StackPanel footer;
    private Entry? selected;
    private Result? view;
    private int tab,historyMode;
    private bool inspecting,refreshing,needsRender,compactDetails;
    private int sourceCount=-1;
    private string? lastError;
    private string[] problems=[];
    readonly bool preview;
    private string SavedPath=>Path.Combine(Settings.Local,"saved.json");
    private Analyst Engine=>new(catalogue,prefs.Market?market:offline);
    internal Desk(Catalogue c,Market m,bool preview=false,bool pair=false)
    {
        this.preview=preview;catalogue=c;market=m;
        linked=pair;
        host=pair&&!preview?new SidekickHost():null;
        prefs=preview?new():Preferences.Load();
        samples=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(Settings.Data("samples.json")))!;
        SetIdentity();
        if(linked&&!preview){WindowState=WindowState.Minimized;ShowActivated=false;ShowInTaskbar=false;}
        WindowStartupLocation=WindowStartupLocation.CenterScreen;Width=Min(1080,SystemParameters.WorkArea.Width-36);Height=Min(782,SystemParameters.WorkArea.Height-40);
        MinWidth=Min(870,Width);MinHeight=Min(580,Height);
        Dark(this);
        try{Icon=System.Windows.Media.Imaging.BitmapFrame.Create(new Uri(Settings.Data("Facet.ico")));}catch(Exception e) when(e is IOException or NotSupportedException or UnauthorizedAccessException){}
        if(!preview)LoadSaved();
        pasteButton=Btn("Paste item   Ctrl + V",Paste,Mint,Deep,"\uE77F",M(10,0),"Read one copied item from the clipboard");
        var title=Row(Gem(36),Spacer(10),Txt("Facet",24,Ink,true),Spacer(6),Txt("0.9.0",12,Mint,true),Spacer(14),editionLabel);
        ShowPin();
        var buttons=Row(pinSlot,Btn("Examples",Home,Rail,Muted,"\uE8B7",null,"View example items"),Btn("Settings",SettingsView,Rail,Muted,"\uE713",M(4,0)),pasteButton);
        var header=Box(Cols((-1,title),(0,buttons)),Rail,0,M(21,13,22,13));
        footer=Row(signal,status);
        var bottom=Box(Cols((0,footer),(-1,new Border()),(0,feed)),Rail,0,M(21,9,22,10));
        var middle=Cols((255,Box(rail,Rail,0)),(1,Box(null,Stroke,0)),(-1,center));
        Content=Rows((0,header),(1,Line()),(-1,middle),(1,Line()),(0,bottom));
        center.SizeChanged+=(_,eventArgs)=>{
            bool compact=eventArgs.NewSize.Height<535;
            if(compactDetails==compact)return;
            compactDetails=compact;
            if(!inspecting&&selected!=null&&!needsRender)ShowItem();
        };
        PreviewKeyDown+=(_,key)=>{if(key.IsRepeat&&Keyboard.Modifiers==ModifierKeys.Control&&key.Key is System.Windows.Input.Key.V or System.Windows.Input.Key.S)key.Handled=true;};
        InputBindings.Add(new KeyBinding(new SimpleCommand(Paste),System.Windows.Input.Key.V,ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new SimpleCommand(ToggleSaved),System.Windows.Input.Key.S,ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new SimpleCommand(()=>{if(inspecting&&selected!=null)Select(selected);else Home();}),System.Windows.Input.Key.Escape,ModifierKeys.None));
        RefreshStatus();Home();
        if(preview)return;
        popup=new Popup(
            ()=>{try{prefs.Save();}catch{Error("Card position and pin could not be saved.");}},
            ()=>{if(inspecting)SettingsView();});
        SetupTray();
        Closing+=(_,e)=>{
            if(ShouldHide){e.Cancel=true;HideToTray();}
        };
        gesture.OnCopy=(s,h)=>{
            if(CopyGesture.GetForegroundWindow()!=h)return;
            if(!Parser.LooksLike(s)){
                popup.Dismiss();
                if(prefs.CardsEnabled&&(prefs.Mode==CopyMode.Confirm||string.IsNullOrEmpty(s)))
                    popup.Present(Cards.ErrorToast(prefs.Mode==CopyMode.Confirm?"Copy the item in PoE 2, then press "+prefs.ConfirmKey.Label+" within 10 seconds.":"Hover an item, hold "+(prefs.Mode==CopyMode.Advanced?"Ctrl and Alt":"Ctrl")+", then tap C once. Release C before the next item."),h,prefs,temporary:true);
                return;
            }
            if(AddCopy(s!,true) is {} a){
                if(CopyGesture.GetForegroundWindow()==h&&prefs.Show(a))
                    popup.Appraise(a,h,prefs,prefs.Market&&market.VersionChanged(catalogue.Build)?"Game version changed · verify tiers and ranges":null);
                else popup.Dismiss();
                if(prefs.Pinned)Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(UpdateIfVisible));
            }else if(prefs.CardsEnabled&&CopyGesture.GetForegroundWindow()==h)popup.Present(Cards.ErrorToast(lastError??"Copy one item and try again."),h,prefs,temporary:true);
        };
        gesture.OnLeave=popup.Leave;
        refreshTimer.Tick+=async(_,_)=>await RefreshPrices();
        expiry.Tick+=(_,_)=>{
            foreach(var e in history.Concat(reviewed).Concat(saved).Distinct().Append(selected).Where(x=>x!=null))
                if(e!.Manual!=null&&Market.Now-e.QuotedAt is <0 or >=900){e.Manual=null;needsRender=true;}
            int next=market.LiveCount(Market.Now);
            if(sourceCount!=next){sourceCount=next;needsRender=true;}
            RefreshStatus();UpdateIfVisible();
        };
        bool started=false;
        Loaded+=async(_,_)=>{
            if(started)return;
            started=true;
            if(host==null)StartMode();
            else if(linked){if(WindowState==WindowState.Minimized)HideToTray();_=SyncBindings();}
            if(linked&&prefs.CheckOnStart&&!preview)_=CheckPair(startup:true);
            refreshTimer.Start();expiry.Start();await RefreshPrices();
        };
        Closed+=(_,_)=>{closed=true;sideButtons?.Dispose();DisposeTray();expiry.Stop();refreshTimer.Stop();gesture.Dispose();popup.Close();host?.Dispose();lifetime.Cancel();};
        StateChanged+=(_,_)=>UpdateIfVisible();
        Activated+=(_,_)=>UpdateIfVisible();
    }
    void ShowPin(){
        Topmost=prefs.Pinned;
        pinSlot.Content=Btn(prefs.Pinned?"Pinned":"Pin",()=>{
            prefs.Pinned=!prefs.Pinned;
            ShowPin();
            if(inspecting)SettingsView();
            if(!preview)try{prefs.Save();}catch{Error("Pin applies for this session only.");}
        },prefs.Pinned?Pine:Rail,prefs.Pinned?Mint:Muted,prefs.Pinned?"\uE77A":"\uE718",null,
            prefs.Pinned?"Stop keeping Facet on top":"Keep the full Facet window on top. The card has a separate pin.");
    }
    void UpdateIfVisible(){
        if(!needsRender||!IsVisible||WindowState==WindowState.Minimized||(!IsActive&&!prefs.Pinned))return;
        needsRender=false;
        if(!inspecting&&selected!=null)Select(selected,false);
        else if(inspecting)SettingsView();
        else RenderHistory();
    }
    void LoadSaved(){
        try{
            if(!File.Exists(SavedPath))return;
            foreach(var text in JsonSerializer.Deserialize<string[]>(File.ReadAllText(SavedPath))!.Take(100)){
                try{if(Parser.LooksLike(text))saved.Add(new Entry(Engine.Read(text).Item));}catch(FormatException){}
            }
        }catch(Exception){lastError="Saved items could not be opened. Check Local/saved.json.";}
    }
    static string WithoutNote(string raw)=>Regex.Replace(raw,@"(?m)^(?:Note:|Примечание:).*$","").Trim().TrimEnd('-').TrimEnd();
    bool Saved(Entry e)=>saved.Any(x=>x.CleanCopy==e.CleanCopy);
    void ToggleSaved(){
        if(selected==null||selected.Sample||inspecting)return;
        bool exists=Saved(selected);
        if(saved.Count>=100&&!exists){Error("100 items saved. Remove an item to make space.");return;}
        var copy=saved.Where(x=>x.CleanCopy!=selected.CleanCopy).ToList();
        if(!exists)copy.Insert(0,selected);
        try{
            if(!preview)Settings.AtomicWrite(SavedPath,JsonSerializer.Serialize(copy.Select(x=>x.CleanCopy)));
            saved.Clear();saved.AddRange(copy);Select(selected,false);
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException){Error("Could not save this item. Check folder access.");}
    }
    void RefreshStatus(){
        signal.Background=Paint(linked||prefs.Overlay?Mint:Gold);
        status.Text=linked?"Sidekick   ·   "+KeysLabel:(prefs.Overlay?(!prefs.CardsEnabled?"Window only":prefs.HighlightsOnly?"Highlights":prefs.FocusOnly?"Review only":"Ready"):"Paste only")+"   ·   "+prefs.Gesture;
        status.ToolTip=linked?PairTip:prefs.Hint;
        bool changed=prefs.Market&&market.VersionChanged(catalogue.Build);
        feed.Text=lastError??(!prefs.Market?"Offline mode":market.Inactive?market.Summary():changed?"Game data changed · see Settings":refreshing?"Updating public prices…":market.Summary()+(problems.Length>0?"   ·   Partial refresh":""));
        feed.Foreground=Paint(lastError!=null||changed||prefs.Market&&(market.Inactive||problems.Length>0)?Gold:Dim);
        feed.MaxWidth=Max(210,(ActualWidth>0?ActualWidth:Width)-(prefs.Mode==CopyMode.Confirm?438:320));
        feed.ToolTip=lastError??(problems.Length>0?string.Join("\n",problems):Settings.League);
    }
    async Task RefreshPrices(){
        if(refreshing||!prefs.Market||preview)return;
        refreshing=true;RefreshStatus();
        using var request=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        activeRefresh=request;
        try{
            var prices=Task.Run(()=>market.Refresh(request.Token),request.Token);
            var patch=Task.Run(()=>market.CheckVersion(request.Token),request.Token);
            await Task.WhenAll(prices,patch);
            problems=(await prices).ToArray();
        }
        catch(OperationCanceledException){}
        catch(Exception){problems=["Refresh did not finish. Last valid snapshots only."];}
        finally{
            activeRefresh=null;refreshing=false;
            if(!lifetime.IsCancellationRequested){
                RefreshStatus();
                sourceCount=market.LiveCount(Market.Now);needsRender=true;UpdateIfVisible();
            }
        }
    }
    void Error(string message){lastError=message;RefreshStatus();}
    void Paste(){
        if(preview)return;
        string? text=CopyGesture.ReadOnce();
        if(text==null){Error("Clipboard unavailable. Copy one item first.");return;}
        AddCopy(text,false);
    }
    Result? AddCopy(string text,bool fromGame){
        try{
            var a=Engine.Read(text);
            var prior=history.Concat(reviewed).FirstOrDefault(e=>e.Item.Original==a.Item.Original);
            Entry e=prior??new Entry(a.Item);
            if(prior?.Manual!=null)a=For(e);
            // Keep a separate bounded session buffer so a long run of ordinary
            // checks cannot push a promising item out of Review.
            reviewed.Remove(e);
            if(a.Noteworthy){reviewed.Insert(0,e);if(reviewed.Count>80)reviewed.RemoveAt(80);}
            history.Remove(e);history.Insert(0,e);if(history.Count>80)history.RemoveAt(80);
            lastError=null;
            historyMode=0;
            if(!fromGame)Select(e);
            else {selected=e;view=a;inspecting=false;tab=e.Item.Family is "Currency" or "Augment"?2:0;needsRender=true;}
            return a;
        }catch(FormatException ex){Error(ex.Message);}
        catch(Exception){Error("Could not appraise this text. Try one full, unedited item.");}
        return null;
    }
    Result For(Entry e)=>new Analyst(catalogue,e.Sample?offline:prefs.Market?market:offline).Analyse(e.Item,Market.Now-e.QuotedAt is >=0 and <900?e.Manual:null);
    void Select(Entry e,bool resetTab=true){
        lastError=null;inspecting=false;selected=e;view=For(e);needsRender=false;
        if(resetTab)tab=e.Item.Family is "Currency" or "Augment"?2:0;
        RefreshStatus();RenderHistory();ShowItem();
    }
    internal void Example(string key){Select(new Entry(new Analyst(catalogue,offline).Read(samples[key]).Item,true));}
    void RenderHistory(){
        var count=Txt("",12,Dim,true);
        var heading=Cols((-1,Small("Item history",Muted)),(0,count));
        var choices=new[]{"Recent","Review","Saved"}.Select((t,n)=>{
            var b=ButtonOf(Txt(t,12.5,n==historyMode?Ink:Muted,n==historyMode),()=>{historyMode=n;RenderHistory();},historyMode==n?Raised:Rail,M(5,6,5,7),M(0,0,n==2?0:3),n switch{1=>"Automatically flagged for review",2=>"Saved on this PC",_=>"This session only"});
            b.HorizontalContentAlignment=HorizontalAlignment.Center;return(-1d,(UIElement)b);
        }).ToArray();
        var filters=Cols(choices);filters.Margin=M(0,11,0,9);
        var head=Box(Stack(heading,filters),Rail,0,M(15,18,14));
        var cards=Stack();cards.Margin=M(10,0,9,12);
        IEnumerable<Entry> source=historyMode switch{2=>saved,1=>history.Concat(reviewed).DistinctBy(e=>e.Item.Original),_=>history};
        var entries=source.Select(e=>(entry:e,result:For(e)));
        if(historyMode==1)entries=entries.Where(x=>x.result.Noteworthy).Take(80).OrderBy(x=>x.result.Verdict switch{Verdict.Investigate=>0,Verdict.Base=>1,_=>2});
        foreach(var (e,result) in entries){
            var tone=Accent(result.Verdict);
            var name=Cols((-1,Txt(e.Item.Identity,14,Ink,true)),(0,Saved(e)?Symbol("\uE735",13,Gold):Spacer(1)));
            var sub=Txt(Join(e.Item.Name!=""?e.Item.Base:e.Item.Rarity,e.Item.Level>0?"iLvl "+e.Item.Level:null),12,Muted,false,false,M(0,3,0,5));
            var flag=Cols((-1,Txt(result.Title,12,tone,true)),(0,Txt(result.Price.Ex==null?"":(result.Price.Reference?"ref ":"")+result.Price.Value,11.5,Muted)));
            var b=ButtonOf(Stack(name,sub,flag),()=>Select(e),selected?.Item.Original==e.Item.Original&&!inspecting?Raised:Rail,M(10,9,10,10),M(0,1,0,1),e.Item.Identity+" · "+result.Title);
            b.AddTo(cards);
        }
        count.Text=cards.Children.Count.ToString();
        if(cards.Children.Count==0){
            string msg=historyMode switch{2=>"Use Save on an item to keep it on this PC after closing Facet.",1=>"Items flagged for a closer look will appear here.",_=>"Your next item will appear here. Click a result to inspect it again."};
            var empty=Stack(Txt(historyMode==2?"Nothing saved":historyMode==1?"All caught up":"No checks yet",15,Ink,true),Txt(msg,13,Muted,false,true,M(0,6)));
            Box(empty,Card,9,M(14,15,14,17),M(4,8,4,0)).AddTo(cards);
        }
        var label=Txt(historyMode==2?"Saved locally · up to 100 items":historyMode==1?"Last 80 flags · Investigate first":"This session · last 80 checks",12,Dim,false,true);
        var info=Stack(Line(M(0,0,0,12)),label,Txt(Settings.League,12,Muted,false,false,M(0,5)));
        rail.Content=Rows((0,head),(-1,Scroll(cards)),(0,Box(info,Rail,0,M(17,0,16,15))));
    }
    internal void Home(){
        lastError=null;selected=null;view=null;inspecting=false;RenderHistory();RefreshStatus();
        var welcome=Stack();
        var hl=Row(Dot(Mint),Small("Quick start   /   patch 1.0",Mint));
        Cols((-1,hl),(0,Btn("Walk me through one",()=>Walk(0),Pine,Mint,"\uE768"))).WithMargin(M(0,0,0,4)).AddTo(welcome);
        Txt("Check a drop before you sell it",29,Ink,true,true).AddTo(welcome);
        Txt(linked?"Hover a drop in PoE 2. Check comparable listings in Sidekick with":prefs.Overlay?"Leave Facet open. Hover an item in PoE 2 and use this shortcut.":"Copy an item in PoE 2, then return to Facet and press",15,Muted,false,true,M(0,7,0,14)).AddTo(welcome);
        var keys=Row();
        foreach(string value in (linked?PairKeys.Label(bindings.Full).Split(" + "):prefs.Overlay&&prefs.Mode==CopyMode.Confirm?new[]{"Ctrl","C"}:prefs.Gesture.Split(" + "))){
            if(keys.Children.Count>0)Txt("+",17,Dim,true,false,M(9,0,9)).AddTo(keys);
            Box(Txt(value,18,Ink,true),Raised,8,M(16,8,16,10),null,"#46566C").AddTo(keys);
        }
        Txt(linked?"Offers + assessment":!prefs.Overlay?"Paste item":prefs.Mode==CopyMode.Confirm?"then "+prefs.ConfirmKey.Label:prefs.Mode==CopyMode.Advanced?"Advanced item copy":"Check item",14,Mint,true,false,M(18)).AddTo(keys);
        keys.AddTo(welcome);
        Txt(linked?PairKeys.Label(bindings.Quick)+" checks prices on the floating card. Drag the title to move it. Pin it to keep it visible.":prefs.Hint,14,Muted,false,true,M(0,12,0,2)).AddTo(welcome);
        var hero=Box(welcome,Card,13,M(22,14,22,13),null,Stroke);
        var guide=Stack(hero);
        Cols((-1,Small("Try an example",Muted)),(0,Btn("Fulgent Vessel · find the valuable pair",()=>Example("fulgent"),Pine,Mint,"\uE721",null,"Offline example with an open prefix"))).WithMargin(M(1,11,1,9)).AddTo(guide);
        Cols((-1,Txt("Base levels, useful pairs and special jewels are checked automatically.",13,Muted,false,true,M(1,0,9,0))),
            (0,Btn("Catalogue examples",ReferenceExamples,Raised,Sky,"\uE8F1",null,"Browse 27 offline examples, including Trial relics and special jewels"))).WithMargin(M(0,0,0,9)).AddTo(guide);
        var examples=new (string,string,string,string)[]{
            ("bow-jewel","Bow jewel","Four compatible rolls",Mint),("split-jewel","Mixed jewel","Four max rolls, split fit",Gold),
            ("campaign","Campaign boots","Strong for item level 34",Sky),("radius","Time-Lost jewel","Small and notable passives",Lilac),
            ("armour","Rare armour","Hybrid prefix and tier 1",Sky),("high-bow","Physical bow","DPS, levels and speed",Gold),
            ("unique","Goldrim","Unique effects and ranges",Gold),("low-jewel","Low-roll jewel","Good fit, weak numbers",Sky),
            ("base82","Crafting base","What item level unlocks",Lilac),("rune","Greater Storm Rune","Effects by equipment slot",Sky)};
        Button Sample((string id,string title,string hint,string color) s){
            var icon=Box(SampleIcons.Draw(s.id,s.color),Tint(s.color),8,M(7,7,7,7));icon.VerticalAlignment=VerticalAlignment.Center;
            return ButtonOf(Cols((0,icon),(12,Spacer(12)),(-1,Stack(Txt(s.title,14,Ink,true),Txt(s.hint,12.5,Muted,false,false,M(0,2)))),(0,Symbol("\uE76C",11,Dim))),()=>Example(s.id),Card,M(13,7,14,7),null,s.title);
        }
        for(int k=0;k<examples.Length;k+=2)
            Cols((-1,Sample(examples[k])),(10,Spacer(10)),(-1,Sample(examples[k+1]))).WithMargin(M(0,0,0,7)).AddTo(guide);
        Cols((-1,Txt("Check the verdict first. Unknown means the price still needs checking.",13,Muted,false,true,M(2,0))),
             (0,Btn("Quick guide",Guide,Raised,Ink,"\uE8A5"))).WithMargin(M(0,3)).AddTo(guide);
        center.Content=Scroll(Box(guide,Bg,0,M(22,15,22,12)));
    }
}
internal static class MarginHelper{public static T WithMargin<T>(this T element,Thickness margin)where T:FrameworkElement{element.Margin=margin;return element;}}
internal sealed class SimpleCommand(Action f):ICommand{
    public event EventHandler? CanExecuteChanged {add{} remove{}}
    public bool CanExecute(object? p)=>true;
    public void Execute(object? p)=>f();
}
