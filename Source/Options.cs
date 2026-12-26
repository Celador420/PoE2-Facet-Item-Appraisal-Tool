using System.Diagnostics;
namespace Facet;
internal sealed partial class Desk
{
    internal void SettingsView(){
        var offset=center.Content is ScrollViewer {Tag:"Preferences"} oldSettings?oldSettings.VerticalOffset:0;
        inspecting=true;RenderHistory();lastError=null;RefreshStatus();
        var p=Stack();
        void Apply(){
            ShowPin();
            if(!preview){
                gesture.Enable(linked?null:prefs);popup?.Dismiss();
                try{prefs.Save();}catch{Error("Settings apply for this session only. Cannot save to Local.");return;}
            }
            SettingsView();
        }
        void Choice(string label,string hint,string[] texts,int current,Action<int> change){
            var buttons=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
            for(int j=0;j<texts.Length;j++){
                int k=j;
                Btn(texts[j],()=>{change(k);Apply();},current==j?Pine:Raised,current==j?Mint:Ink,null,M(0,2,6,2)).AddTo(buttons);
            }
            var detail=Stack(Txt(label,15,Ink,true),Txt(hint,13,Muted,false,true,M(0,4)));
            bool wide=texts.Length>=4||texts.Sum(s=>s.Length)>27;
            Box(wide?Stack(detail,buttons.WithMargin(M(0,7))):Cols((-1,detail),(14,Spacer(14)),(0,buttons)),Card,9,M(15,11,12,12),M(0,0,0,8)).AddTo(p);
        }
        Cols((-1,Txt("Settings",25,Ink,true)),(0,Btn("Done",()=>{if(selected!=null)Select(selected,false);else Home();},Raised,Ink,"\uE73E"))).WithMargin(M(0,0,0,16)).AddTo(p);
        Small("Checking an item",Muted,M(0,0,0,8)).AddTo(p);
        if(linked)ShortcutEditor().AddTo(p);
        else Choice("Shortcut",prefs.Hint,["Ctrl + C","Advanced only","Custom","Paste only"],!prefs.Overlay?3:(int)prefs.Mode,k=>{
            prefs.Overlay=k!=3;if(prefs.Overlay)prefs.Mode=(CopyMode)k;
        });
        if(!linked&&prefs.Overlay&&prefs.Mode==CopyMode.Confirm){
            var instruction=Txt("Facet waits for your key after a fresh Ctrl + C or Ctrl + Alt + C. It never presses keys for you.",13,Muted,false,true,M(0,5));
            bool listening=false;
            Button set=null!;
            void ShowLabel(string label){set.Content=Txt(label,13,Ink,true);}
            void StopCapture(){
                listening=false;
                instruction.Text="Use F1–F11 or a letter or digit with Ctrl or Alt. Pick a shortcut unused by your game and other apps.";
                ShowLabel("Set keys");
            }
            set=Btn("Set keys",()=>{
                if(listening){StopCapture();return;}
                set.Focus();listening=true;ShowLabel("Press keys…");
                instruction.Text="Press an unused shortcut now. Esc cancels. Avoid game and app bindings.";
            },Raised,Ink);
            set.LostKeyboardFocus+=(_,_)=>{if(listening)StopCapture();};
            set.PreviewKeyDown+=(_,e)=>{
                if(!listening)return;
                e.Handled=true;
                if(e.IsRepeat)return;
                var key=e.Key==System.Windows.Input.Key.System?e.SystemKey:e.Key;
                if(key==System.Windows.Input.Key.Escape){StopCapture();return;}
                int code=KeyInterop.VirtualKeyFromKey(key);
                if(code is >=0xA0 and <=0xA5 or 0x5B or 0x5C)return;
                var next=new Chord(code,(int)Keyboard.Modifiers);
                if(!next.Valid){
                    instruction.Text="Try F7 or Ctrl + Shift + J. Copy keys, Windows keys and reserved combinations cannot be used.";return;
                }
                listening=false;prefs.ConfirmKey=next;Apply();
            };
            Box(Cols((-1,Stack(Txt(prefs.Gesture,15,Mint,true,true),instruction)),(14,Spacer(14)),(0,set)),Card,9,M(15,12,15,12),M(0,0,0,8)).AddTo(p);
        }
        Choice("Always on top","Pin the interactive Facet window above other apps. Keep it away from the play area.",["Off","Pinned"],prefs.Pinned?1:0,k=>prefs.Pinned=k==1);
        if(linked||prefs.Overlay){
        Small("Result card",Muted,M(0,10,0,8)).AddTo(p);
        if(!linked)Choice("Click-through card","Only the title bar is interactive. Window only updates the history without a card.",["Window only","Show card"],prefs.CardsEnabled?1:0,k=>prefs.CardsEnabled=k==1);
        if(linked||prefs.CardsEnabled){
        Choice("Position",prefs.Moved?"Custom position saved. Choose a corner to reset it.":"Drag the card title to save a custom position.",["Top left","Top right","Bottom left","Bottom right"],prefs.Moved?-1:prefs.Position,k=>{prefs.Position=k;prefs.CardX=prefs.CardY=null;});
        Choice("Quick card pin","Pinned cards update on the next check and hide when you switch out of the game.",["Off","Pinned"],prefs.CardPinned?1:0,k=>prefs.CardPinned=k==1);
        Choice("Duration",prefs.CardPinned?"Choosing a duration releases the pin.":"Until next holds the card until another check or a change of focus.",["4 s","6 s","10 s","Until next"],Array.IndexOf(new[]{4,6,10,0},prefs.Seconds),k=>{prefs.Seconds=new[]{4,6,10,0}[k];prefs.CardPinned=false;});
        if(!linked)Choice("Show cards for","Highlights includes strong pairs, other top flags and crafting bases. Recent keeps the last 80 checks.",["All items","Review only","Highlights"],prefs.HighlightsOnly?2:prefs.FocusOnly?1:0,k=>{prefs.FocusOnly=k==1;prefs.HighlightsOnly=k==2;});
        }}
        var actions=Row();
        if(linked||prefs.Overlay&&prefs.CardsEnabled)Btn("Preview card",()=>popup?.Appraise(new Analyst(catalogue,offline).Read(samples["fulgent"]),new WindowInteropHelper(this).Handle,prefs,sample:true),Raised,Ink,"\uE7F4",M(0,0,8)).AddTo(actions);
        Btn("Quick guide",Guide,Raised,Ink,"\uE8A5").AddTo(actions);
        actions.Margin=M(0,3,0,20);actions.AddTo(p);
        if(linked){
            Small("Updates for both apps",Mint,M(0,4,0,6)).AddTo(p);
            Choice("Check GitHub on launch","Check quietly for a tested pair. You choose when to download and restart. You can always check manually.",["Off","On"],prefs.CheckOnStart?1:0,k=>prefs.CheckOnStart=k==1);
            var check=Btn(UpdateCaption,()=>_=CheckPair(),Raised,Ink);
            check.IsEnabled=!checkingUpdate&&!preview;
            check.HorizontalAlignment=HorizontalAlignment.Left;
            check.AddTo(p);
            updateText=Txt(updateStatus??"One download updates Facet and its paired Sidekick.",13,Muted,false,true,M(0,6,0,14));
            updateText.AddTo(p);
            if(!preview&&PublisherBridge.Enabled){
                var review=Btn(PublisherBridge.Caption,PublisherBridge.Review,Raised,Ink);
                review.HorizontalAlignment=HorizontalAlignment.Left;
                review.AddTo(p);
            }
        }
        Small("Market references   /   "+Settings.League,Muted,M(0,0,0,8)).AddTo(p);
        Choice("Public price data","PoE2Scout and poe.ninja prices, plus the game version from ExileData. No item uploads. Offline ignores cached prices.",["Offline","On"],prefs.Market?1:0,k=>{
            prefs.Market=k==1;
            if(!prefs.Market){activeRefresh?.Cancel();problems=[];}
            else if(!preview)_=RefreshPrices();
        });
        if(prefs.Market){
            AddLine(p,market.Summary());
            AddLine(p,market.VersionStatus(catalogue.Build),market.VersionChanged(catalogue.Build)?Gold:Dim);
            foreach(var s in market.Current(Market.Now).OrderBy(x=>x.Source))AddLine(p,$"{s.Source}  ·  {s.Rows.Count(r=>s.LiveRow(r,Market.Now))} entries  ·  {Market.Age(s.At,Market.Now)}");
            if(problems.Length>0)Messages(p,problems);
        }
        AddLine(p,linked?"Full search waits for you to choose filters and press Search. The quick card checks eligible items for matching listings. Both show the local appraisal even without an asking price.":"Each check reads the clipboard at most once. Shortcut mode checks the foreground window title and the chosen keys. Paste only disables that check. Facet sends no keys, clicks or item text.");
        AddLine(p,linked?"X hides Facet. Click its tray diamond to reopen it. Right-click and choose Exit Facet and Sidekick to stop both apps.":"X hides Facet. Right-click the tray diamond and choose Exit Facet to quit. Saved copies stay in Local/saved.json.");
        var book=catalogue.Reference;
        Small("Built-in catalogue",Mint,M(0,10,0,6)).AddTo(p);
        AddLine(p,$"Active offline  ·  {book.Bases.Count:N0} base tables  ·  {book.Rules.Length} additional pair rules  ·  {book.Jewels.Count} special jewels",Ink);
        AddLine(p,"Checks run on each supported item. An unidentified drop still needs identifying. Prices require separate evidence.");
        AddLine(p,"Facet 0.9.1  ·  PoE 2 "+catalogue.Build+"  ·  PoB "+catalogue.Version+"  ·  Unofficial personal tool. Not affiliated with or endorsed by Grinding Gear Games.",Dim);
        var content=Scroll(Box(p,Bg,0,M(24,22,22,22)));
        content.Tag="Preferences";
        center.Content=content;
        if(offset>0)content.ScrollToVerticalOffset(offset);
    }
    void Guide(){
        string path=Settings.Data("Guide.html");
        if(preview)return;
        try{if(File.Exists(path))Process.Start(new ProcessStartInfo(path){UseShellExecute=true});else Error("Guide.html is missing.");}
        catch{Error("Open Guide.html from the Data folder.");}
    }
    void OpenComparisons(Result a){
        if(preview||selected==null||selected.Sample)return;
        var target=selected;
        gesture.Enable(null);popup?.Dismiss();
        try{
            var window=new Comps(catalogue,a.Item,prefs.Market?market:offline){Owner=this};
            if(window.ShowDialog()==true){target.Manual=window.Chosen;target.QuotedAt=window.Began;tab=2;}
            Select(target,false);
        }finally{gesture.Enable(linked?null:prefs);}
    }
}
internal sealed class Comps:Window
{
    internal Quote? Chosen;
    readonly List<Manual.Entry> entries=new();
    readonly StackPanel result=Stack(),list=Stack();
    readonly TextBox seller=Field(205),price=Field(115),copy=Field(double.NaN);
    readonly TextBlock error=Txt("",13,Gold,false,true,M(0,5,0,4));
    readonly Button use;
    readonly Item target;readonly Catalogue c;
    internal readonly long Began=Market.Now;
    static TextBox Field(double w)=>new(){Width=w,Background=Paint(Card),Foreground=Paint(Ink),CaretBrush=Paint(Mint),BorderBrush=Paint(Stroke),BorderThickness=new(1),FontSize=14,Padding=M(8,6,8,7)};
    public Comps(Catalogue data,Item item,Market? market=null){
        c=data;target=item;
        var source=market??new Market("",false);
        Title="Comparable listings  •  Facet";Width=655;Height=Min(745,SystemParameters.WorkArea.Height-35);MinWidth=600;MinHeight=540;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;Dark(this);
        var p=Stack();
        Txt("Compare "+target.Identity,23,Ink,true).AddTo(p);
        Txt("Use five or more current listings from different sellers in "+Settings.League+". Paste each item’s text. A recognised price note fills in the Ex amount. Check it before adding.",14,Muted,false,true,M(0,7,0,14)).AddTo(p);
        var hint=Txt("One seller per match.",12.5,Dim,false,true,M(13,10));
        var inputs=Cols((205,Stack(Small("Seller ID or alias",Muted,M(0,0,0,4)),seller)),(12,Spacer(12)),(115,Stack(Small("Price in Ex",Muted,M(0,0,0,4)),price)),(-1,hint));
        inputs.AddTo(p);
        Small("Comparable item text   /   Ctrl + V",Muted,M(0,14,0,5)).AddTo(p);
        copy.AcceptsReturn=true;copy.TextWrapping=TextWrapping.Wrap;copy.Height=115;copy.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;copy.MaxLength=24000;copy.AddTo(p);
        string auto="";
        copy.TextChanged+=(_,_)=>{
            if(price.Text==auto)price.Clear();
            auto="";
            Listing? note=null;
            try{note=Listing.Read(copy.Text,source,Market.Now);}catch(RegexMatchTimeoutException){}
            if(note!=null&&price.Text==""){auto=note.ExField;price.Text=auto;}
            hint.Text=note?.Hint??"One seller per match.";
            hint.Foreground=Paint(note==null?Dim:note.Ex==null?Gold:Sky);
            error.Text="";
        };
        var add=Btn("Check and add",Add,Pine,Mint,"\uE710");
        var reset=Btn("Clear list",()=>{entries.Clear();copy.Clear();seller.Clear();price.Clear();Render();});
        Row(add,Spacer(8),reset).WithMargin(M(0,9,0,0)).AddTo(p);
        error.AddTo(p);Line(M(0,4,0,10)).AddTo(p);
        use=Btn("Use asking range",()=>{if(Market.Now-Began is <0 or >=900){error.Text="Comparisons expired. Start a fresh set.";return;}DialogResult=true;},Mint,Deep);
        var cancel=Btn("Cancel",()=>{DialogResult=false;});
        Content=Box(Rows((0,p),(-1,Scroll(list)),(0,result),(0,Row(use,Spacer(8),cancel))),Bg,0,new(22));
        Render();
    }
    void Add(){
        if(Market.Now-Began is <0 or >=900){error.Text="Comparisons expired. Cancel and open a fresh set.";return;}
        if(entries.Count>=25){error.Text="Use the current set or clear the list.";return;}
        string id=seller.Text.Trim();
        if(id==""||id.Length>80||!double.TryParse(price.Text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,Inv,out var ex)||!double.IsFinite(ex)||ex<=0||ex>=1e8){
            error.Text="Enter a seller label and a positive Ex price.";return;}
        if(entries.Any(x=>x.Seller.Is(id))){error.Text="Already counted this seller.";return;}
        try{
            var i=new Parser(c).Parse(copy.Text);new Resolver(c).Resolve(i);
            if(!Manual.Compatible(target,i,out var why)){error.Text=why+". Choose a closer match.";return;}
        }catch(Exception){error.Text="Paste one complete item from the listing.";return;}
        entries.Add(new(id,ex));copy.Clear();seller.Clear();price.Clear();seller.Focus();Render();
    }
    void Render(){
        error.Text="";list.Children.Clear();result.Children.Clear();
        foreach(var x in entries){
            Cols((-1,Txt(x.Seller,14,Ink)),(98,Txt(Quote.Full(x.Ex)+" Ex",13,Mint,true)),(0,Btn("Remove",()=>{entries.Remove(x);Render();},Card,Muted))).WithMargin(M(0,0,2,4)).AddTo(list);
        }
        Chosen=Manual.Evaluate(entries);use.IsEnabled=Chosen.Ex!=null;
        Txt($"{entries.Count} matches  ·  {Chosen.Value}  ·  {Chosen.Confidence} price confidence",15,Ink,true,false,M(0,8)).AddTo(result);
        Txt(Chosen.Evidence+" Only this session, 15 minutes. Seller labels are discarded when you close this window.",13,Muted,false,true,M(0,5,0,12)).AddTo(result);
    }
}
