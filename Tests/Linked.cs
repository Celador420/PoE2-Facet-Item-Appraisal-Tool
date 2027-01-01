using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Text;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Text.Json;
using Facet;
using FacetLink;
using static Facet.UI;
internal static partial class QA{
    [StructLayout(LayoutKind.Sequential)]struct Bounds{public int X,Y,R,B;}
    [DllImport("user32.dll")]static extern bool GetWindowRect(nint hwnd,out Bounds rect);
    static FrameworkElement LinkedIcon(int size){
        var face=new Canvas{Width=64,Height=64};
        void Panel(FrameworkElement field,double x,double y){
            Canvas.SetLeft(field,x);Canvas.SetTop(field,y);face.Children.Add(field);
        }
        Panel(new Border{Background=Paint("#132636"),CornerRadius=new(15),BorderBrush=Paint("#7794ac"),BorderThickness=new(1.3),Width=58,Height=58},1,2);
        Panel(Gem(50),4,5);
        Panel(new Border{Background=Paint("#FFCA6B"),CornerRadius=new(15),BorderBrush=Paint("#131D28"),BorderThickness=new(2.2),Width=29,Height=29},35,35);
        Panel(new Border{Background=Paint("#182330"),CornerRadius=new(1),Width=16,Height=4},41.5,47.5);
        Panel(new Border{Background=Paint("#182330"),CornerRadius=new(1),Width=4,Height=16},47.5,41.5);
        return new Viewbox{Child=face,Width=size,Height=size};
    }
    static void Linked(){
        ForgeChecks();
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        WriteIcon("Sidekick add-on/Verification/Paired.ico",LinkedIcon);
        Render(LinkedIcon(128),"Paired-icon",128,128);
        var d=new Desk(C,new Market("",false),true,true);
        var shell=(FrameworkElement)d.Content;
        int previous=passes;
        Render(shell,"Together");
        d.SettingsView();Render(shell,"Together-settings");
        Render(shell,"Together-settings-narrow",870,558);
        var keys=new PairKeys("Ctrl+Shift+K","F7");
        static void Expect(bool value,string label){if(!value)throw new Exception("Pair regression: "+label);}
        Expect(keys.Valid&&PairKeys.Default.Valid&&!(keys with {Full="F7"}).Valid,"key combinations");
        var buttons=new PairKeys("Mouse 5","Mouse 4");
        Expect(buttons.Valid&&!(buttons with {Quick="Mouse 5"}).Valid&&!PairKeys.Accepted("Mouse 1")&&
            SideButtons.Action(0x40,buttons)==PairAction.Mouse4&&SideButtons.Action(0x100,buttons)==PairAction.Mouse5&&
            new ushort[]{0,1,2,4,0x80,0x140,0x200,0x400}.All(flag=>SideButtons.Action(flag,buttons)==null)&&
            SideButtons.Action(0x40,PairKeys.Default)==null,"only selected side-button down events");
        Expect(Market.Compatible("1.0.0.5.2","1.0.0.5.3")&&!Market.Compatible("1.0.0.5.2","1.0.0.5.4")&&
            Market.Compatible("1.0.1.2.2","1.0.1.2.3")&&!Market.Compatible("1.0.1.2.2","1.0.1.2.4")&&
            !Market.Compatible("1.0.1.2.1","1.0.1.2.3"),"only audited catalogue pairs");
        var attributes=EffectiveStats.Read(["+7% to all Elemental Resistances","+16% to Fire and Cold Resistances",
            "+6% to Chaos Resistance","+10 to all Attributes","+15 to Intelligence","+9 to Strength and Dexterity",
            "+1% to Maximum Cold Resistance","Allies in your Presence have +22% to Fire Resistance",
            "+17% to Cold Resistance while on Full Life","Bonded: +20 to Dexterity"]);
        Expect(attributes.Get(EffectiveStats.ElementalId)==53&&attributes.Get(EffectiveStats.Prefix+"intelligence")==25&&
            attributes.Dexterity==19&&attributes.Strength==19&&attributes.Get("unknown")==null,
            "only unconditional stats count toward trade totals");
        Console.WriteLine("PASS composite attribute and elemental totals, conditional and companion exclusions.");
        Expect(Desk.BindingFor(0x44,System.Windows.Input.ModifierKeys.Control|System.Windows.Input.ModifierKeys.Shift|
            System.Windows.Input.ModifierKeys.Alt)=="Ctrl+Shift+Alt+D","Sidekick modifier order");
        Expect(Desk.BindingFor(0x76,0)=="F7"&&Desk.BindingFor(0x43,System.Windows.Input.ModifierKeys.Control)==null,"copy is reserved");
        Expect(keys.Conflict(["Ctrl+D","F7"],PairKeys.Default)&&!keys.Conflict(["Ctrl+D","F7"],keys),"collisions");
        Expect(new PairCommand(PairAction.Change,keys).Valid&&!new PairCommand(PairAction.Exit,keys).Valid&&
            !new PairCommand((PairAction)88).Valid,"protocol");
        Expect(d.Title.Contains(Release.App)&&d.Title.Contains(Release.Partner),"both versions");
        Console.WriteLine("PASS custom shortcut validation, reserved keys, duplicates, modifier order and version labels.");
        d.Home();
        var analyst=new Analyst(C,new Market("",false));
        var samples=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(Settings.Data("samples.json")))!;
        var sample=samples["fulgent"];
        var book=C.Reference;
        var referenceItems=book.Examples.ToDictionary(x=>x.Label,x=>x.Text);
        File.WriteAllText("Sidekick add-on/Verification/Bridge-catalogues.json",JsonSerializer.Serialize(referenceItems));
        var item=analyst.Read(sample);
        Expect(Cards.Paired(item,"new build") is {Caution:null,CatalogueNotice:not null,CanCompare:true}&&
            Cards.Paired(analyst.Read(Cases["plain-fulgent"]),"new build") is {Caution:not null,CanCompare:false},
            "unknown future version needs verified advanced anchors");
        const string ringText="Item Class: Rings\nRarity: Rare\nStorm Circle\nTopaz Ring\n--------\nQuality (Lightning Modifiers): +10%\n--------\nRequires: Level 32\n--------\nItem Level: 48\n--------\n+24% to Lightning Resistance (implicit)\n--------\nAdds 1 to 13 Lightning damage to Attacks\n19% increased Lightning Damage\n+11% to all Elemental Resistances\n+9% to Lightning Resistance\n";
        var ring=analyst.Read(ringText);
        var summary=Cards.Summarize(ring);
        if(ring.Fit.Count!=4||ring.Fit.Name!="Attack builds"||summary.Basis is not {Catalyst:true, Limit:null, NativeStats.Length:3}
            ||summary.Focus.Length!=0||Trade.Make(ring)?.Filters.Count!=0)
            throw new Exception("Attack + elemental scaling and ID-only catalyst hints");
        File.WriteAllText("Sidekick add-on/Verification/Bridge-ring.json",JsonSerializer.Serialize(new{Text=ringText,Summary=summary}));
        Console.WriteLine("PRICING · catalyst ring, four attack modifiers, no raw thresholds from boosted values.");
        var detailed=samples.ToDictionary(k=>k.Key,k=>k.Value);
        // Optional offline lab. Local samples are never bundled or transmitted.
        if(File.Exists("Verification/ReplayItems.txt")){
            var items=System.Text.RegularExpressions.Regex.Split(File.ReadAllText("Verification/ReplayItems.txt").ReplaceLineEndings("\n"),@"\n{2,}(?=Item Class:)");
            int index=0;
            foreach(var copy in items.Where(Wire.IsItem)){
                detailed.Add("Observed-"+(++index),copy.Trim());
                detailed.Add("Plain-"+index,System.Text.RegularExpressions.Regex.Replace(copy.Trim(),@"\{[^}]+\}\n|\(-?\d+(?:\.\d+)?--?\d+(?:\.\d+)?\)",""));
            }
        }
        File.WriteAllText("Sidekick add-on/Verification/Bridge-detailed.json",JsonSerializer.Serialize(detailed.ToDictionary(k=>k.Key,
            k=>new{Text=k.Value,Summary=Cards.Summarize(analyst.Read(k.Value))})));
        var offers=samples.Where(kv=>kv.Key is "unique" or "base82" or "campaign" or "armour" or "radius" or "rune")
            .ToDictionary(kv=>kv.Key,kv=>{
                var plain=System.Text.RegularExpressions.Regex.Replace(kv.Value,@"\{[^}]+\}\n|\(\d+-\d+\)","");
                return new {Text=plain,Summary=Cards.Summarize(analyst.Read(plain))};
            });
        File.WriteAllText("Sidekick add-on/Verification/Bridge-offers.json",JsonSerializer.Serialize(offers));
        foreach(var kv in samples){
            var r=analyst.Read(kv.Value);
            var contents=Stack(Cards.QuickBar(r,kv.Key=="fulgent",()=>{},()=>{},()=>{}),Cards.QuickBody(r,null));
            contents.Measure(new Size(Cards.QuickWidth,600));
            int height=(int)Math.Ceiling(contents.DesiredSize.Height);
            Check(height>=165&&height<=370,"sensible card height "+height);
            Render(contents,"Quick-"+kv.Key,(int)Cards.QuickWidth,height);
            var brief=Cards.Summarize(r);
            Check(!brief.Metrics.Any(q=>string.IsNullOrEmpty(q.Label)||string.IsNullOrEmpty(q.Value)),"all four readings available "+kv.Key);
        }
        foreach(var area in new[]{new CardArea(0,0,2560,1390,628,238),new CardArea(-1920,-680,0,400,785,291),new CardArea(1700,30,2250,409,548,378),new CardArea(0,0,422,100,422,100)}){
            foreach(int pos in Enumerable.Range(0,4)){
                var p=new Preferences{Position=pos};
                var pt=area.Place(p,24);
                Check(pt==area.ClampPoint(pt.X,pt.Y),"clamp corner "+pos);
                foreach(var (x,y) in new[]{(-10000,-10000),(10000,10000),(area.Left+75,area.Top+125)}){
                    area.Remember(p,x,y);
                    var q=Preferences.Decode(JsonSerializer.Serialize(p));
                    Check(q.Moved&&area.Place(q,24)==area.ClampPoint(x,y),"drag and restore "+pos);
                }
            }
        }
        var suggested=new AskUpdate(42,AskState.Suggested,"16 Ex","Low");
        foreach(var state in Enum.GetValues<AskState>()){
            if(state==AskState.MapAsks){
                Check(!new AskUpdate(42,state).Valid,"map reply requires a complete summary");
                continue;
            }
            var quote=state==AskState.Suggested?suggested:new AskUpdate(42,state);
            var contents=Stack(Cards.QuickBar(item,true,()=>{},()=>{},()=>{}),Cards.QuickBody(item,null,quote));
            contents.Measure(new Size(Cards.QuickWidth,600));
            Render(contents,"Price-"+state,(int)Cards.QuickWidth,(int)Math.Ceiling(contents.DesiredSize.Height));
            Check(quote.Valid==(state!=AskState.Waiting),"valid wire status "+state);
        }
        var contexts=new[]{
            new AskUpdate(42,AskState.Manual,"1–2 Chaos","",AskKind.Filtered,8,AskReason.Properties),
            new AskUpdate(42,AskState.Spread,"14–19 Ex","",AskKind.Similar,6,AskReason.Wide),
            new AskUpdate(42,AskState.Few,"3 Div","",AskKind.Similar,1,AskReason.Few)
        };
        foreach(var context in contexts){
            Expect(context.Valid,"qualifying range");
            var contents=Stack(Cards.QuickBar(item,true,()=>{},()=>{},()=>{}),Cards.QuickBody(item,null,context));
            contents.Measure(new Size(Cards.QuickWidth,600));
            Render(contents,"Price-Range-"+context.Reason,(int)Cards.QuickWidth,(int)Math.Ceiling(contents.DesiredSize.Height));
        }
        var range=contexts[0];
        foreach(var bad in new[]{"0 Ex","4–1 Chaos","1–2–3 Ex","4.35.9 Ex","3.49","12 Ex 3 Div","1 Div\\n","1e3 Div","1–2 Unclear"})
            Expect(!(range with {Amount=bad}).Valid,"bad range "+bad);
        Expect(!(range with {Grade="Medium"}).Valid&&!(range with {Sellers=0}).Valid&&
            !(range with {Sellers=11}).Valid&&!(range with {State=AskState.Suggested}).Valid&&
            !(suggested with {Amount="1–2 Ex"}).Valid,"asking ranges never masquerade as suggested asks");
        Console.WriteLine("PASS distinct filtered, similar, thin and suggested prices, malformed ranges rejected.");
        var invalid=Preferences.Decode("{\"CardX\":10,\"CardY\":0.4}");
        Check(!invalid.Moved,"invalid preferences cleared");
        var test=new Popup{Opacity=0};
        var win=new WindowInteropHelper(d).EnsureHandle();
        var prefs=new Preferences{Seconds=4};
        int activated=0;
        d.Activated+=(_,_)=>activated++;
        test.Activated+=(_,_)=>activated++;
        var before=CopyGesture.GetForegroundWindow();
        test.Appraise(item,win,prefs,null,true);
        var bar=test.Strip!;
        bar.Activated+=(_,_)=>activated++;
        var headerHandle=new WindowInteropHelper(bar).Handle;
        var bodyHandle=new WindowInteropHelper(test).Handle;
        var barStyle=GetStyle(headerHandle,-20).ToInt64();
        var bodyStyle=GetStyle(bodyHandle,-20).ToInt64();
        Check((barStyle&0x80000a0)==0x8000080&&(bodyStyle&0x80000a0)==0x80000a0,"only header receives pointer input");
        bool handled=false;
        Check(Popup.MouseGuard(0,0x21,0,0,ref handled)==3&&handled,"no activation response");
        void CheckActivation(string step){
            var actual=CopyGesture.GetForegroundWindow();
            bool ours=actual==win||actual==headerHandle||actual==bodyHandle;
            bool still=actual==before;
            Check(!d.IsActive&&!bar.IsActive&&!test.IsActive&&activated==0&&!ours,"no fixture window activated at "+step);
            if(!still)Console.WriteLine("Foreground changed during "+step+" · QA window = "+ours+", activation events = "+activated);
            Check(still,"stable foreground during "+step);
        }
        Check(bar.IsVisible&&test.Timed,"card appears with dismiss timer");
        CheckActivation("show");
        test.BeginDrag(7,11);test.DragTo(153,98);test.EndDrag();
        var place=test.At;
        GetWindowRect(headerHandle,out var above);GetWindowRect(bodyHandle,out var below);
        Check(prefs.Moved&&place.X==above.X&&place.Y==above.Y&&above.B==below.Y&&above.X==below.X&&above.R==below.R,"drag moves both windows in lockstep");
        static IEnumerable<Button> Buttons(DependencyObject parent){
            foreach(var next in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>()){
                if(next is Button b)yield return b;
                else foreach(var child in Buttons(next))yield return child;
            }
        }
        void Hit(int index){
            var actual=Buttons(bar).ToArray();
            Check(actual.Length==2&&actual.All(b=>!b.Focusable),"two non-focusing title buttons");
            actual[index].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Hit(0);Check(test.Held&&!test.Timed&&prefs.CardPinned,"pin removes timer");
        test.Appraise(item,win,prefs,null,true);
        Check(test.Held&&test.At==place,"pin and saved location survive next item");
        test.Appraise(item,win,prefs,null,true,42);
        Check(test.Held&&test.WaitingForPrice&&!test.Timed,"wait for offers while pinned");
        var prior=test.Content;
        Check(!test.UpdateAsk(win,suggested with {For=41})&&!test.UpdateAsk(win+1,suggested)&&ReferenceEquals(test.Content,prior),"wrong request and wrong window ignored");
        test.BeginDrag(0,0);test.DragTo(8,4);
        var dragged=test.At;
        Check(test.UpdateAsk(win,suggested)&&!test.WaitingForPrice&&test.Held&&dragged==test.At&&!test.Timed,"in-place price during drag");
        test.EndDrag();
        Check(!test.UpdateAsk(win,suggested)&&!ReferenceEquals(test.Content,prior),"duplicate price ignored");
        CheckActivation("drag, pin and replace");
        Hit(0);Check(!test.Held&&test.Timed,"unpin restarts timer");
        test.Appraise(item,win,prefs,null,true,43);
        Check(!test.Timed&&test.UpdateAsk(win,new(43,AskState.Few))&&test.Timed,"timer starts after final price or reason");
        var stone=analyst.Read("Item Class: Waystones\nRarity: Rare\nSample Road\nWaystone (Tier 15)\n--------\n"+
            "Monster Level: 79\nRevives Available: 0\nPack Size: +9%\nMonster Effectiveness: +13%\n"+
            "Waystone Drop Chance: +40%\n--------\nItem Level: 82\n--------\n"+
            "Monsters have 11% increased Attack, Cast and Movement Speed\nMonsters have 95% increased Stun Buildup\n--------\nCorrupted");
        Check(stone.Map?.Fields[2].Value=="Speed + stun","Waystone risk example");
        test.Appraise(stone,win,prefs,null,true,45);
        Hit(0);
        var mapPrice=new AskUpdate(45,AskState.MapAsks,Map:new(MapRead.Estimate,new AskBand("Ex",9,10,6),Estimate:9,AgeSeconds:720));
        Check(!test.UpdateAsk(win,suggested with{For=45})&&test.UpdateAsk(win,mapPrice)&&test.Held,"pinned map accepts only its own reply");
        var shownMap=test.Content;
        long shownAt=Environment.TickCount64;
        test.AgeMap(shownAt+20_000);
        Check(ReferenceEquals(test.Content,shownMap),"map price steady within a minute");
        test.AgeMap(shownAt+61_000);
        Check(!ReferenceEquals(test.Content,shownMap)&&test.Held,"pinned map updates elapsed time");
        shownMap=test.Content;
        test.AgeMap(shownAt+6500*1000);
        Check(!ReferenceEquals(test.Content,shownMap)&&test.Held&&test.IsVisible&&!test.Timed,"pinned price expired without dismissing grade");
        shownMap=test.Content;
        test.AgeMap(shownAt+7000*1000);
        Check(ReferenceEquals(test.Content,shownMap),"expired price stays cleared");
        Hit(0);
        test.Appraise(item,win,prefs,null,true,44);
        Hit(1);Check(!test.IsVisible&&!bar.IsVisible&&!test.Timed,"close leaves no hit surface or timers");
        Check(!test.UpdateAsk(win,suggested with {For=44})&&!test.IsVisible,"closed card cannot be resurrected");
        test.Close();
        CheckActivation("dismissal");
        var pending=new List<(Request,Brief)>();
        app.Dispatcher.BeginInvoke(new Action(async ()=>{
            try{
                var id=Guid.NewGuid();
                var root=Path.GetFullPath("Sidekick add-on");
                string sdk=Path.Combine(root,"Vendor/sdk/dotnet.exe");
                bool deployed=Guid.TryParseExact(Environment.GetEnvironmentVariable("FACET_QA_RUNTIME_ID"),"N",out var runtimeId);
                var bundle=Path.Combine(root,"Verification","Isolated-"+runtimeId.ToString("N"));
                var start=new ProcessStartInfo(deployed?Path.Combine(bundle,"Facet.Link.Tests.exe"):sdk,deployed?"":"Tests/bin/Release/net10.0/Facet.Link.Tests.dll"){
                    WorkingDirectory=root,CreateNoWindow=true,UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true
                };
                start.Environment[Wire.Variable]=Wire.Session(id);
                if(deployed)start.Environment.Remove("DOTNET_ROOT");
                else start.Environment["DOTNET_ROOT"]=Path.GetDirectoryName(sdk);
                start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
                start.Environment["DOTNET_CLI_HOME"]=Path.Combine(root,"Vendor/dotnet-user");
                using var lifetime=new CancellationTokenSource(30000);
                using var child=Process.Start(start)!;
                var errs=child.StandardError.ReadToEndAsync();
                var txt=child.StandardOutput.ReadToEndAsync();
                var listener=new BriefServer(id,child.Id,r=>app.Dispatcher.InvokeAsync(()=>{
                    var b=d.OnBrief(r);
                    pending.Add((r,b));
                    return b;
                }).Task).Listen(lifetime.Token);
                try{
                    using var control=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                    control.CancelAfter(7400);
                    async Task<PairReply> Send(PairCommand c)=>await PairControl.Send(id,child.Id,c,control.Token);
                    var next=new PairKeys("Ctrl+Shift+K","F7");
                    if(await Send(new(PairAction.Read))!=new PairReply(PairStatus.Ok,PairKeys.Default)||
                       await Send(new(PairAction.Change,new("Ctrl+M","F2")))!=new PairReply(PairStatus.Conflict,PairKeys.Default)||
                       await Send(new(PairAction.Change,new("Mouse 5","Mouse 4")))!=new PairReply(PairStatus.Ok,new("Mouse 5","Mouse 4"))||
                       await Send(new(PairAction.Read))!=new PairReply(PairStatus.Ok,new("Mouse 5","Mouse 4"))||
                       await Send(new(PairAction.Change,next))!=new PairReply(PairStatus.Ok,next)||
                       await Send(new(PairAction.Read))!=new PairReply(PairStatus.Ok,next)||
                       (await Send(new(PairAction.Exit))).Status!=PairStatus.Ok)
                        throw new Exception("Control handshake failed");
                }catch(Exception e){Check(false,"Control channel: "+e);}
                await child.WaitForExitAsync(lifetime.Token);
                Console.WriteLine(await txt);Console.WriteLine(await errs);
                Check(child.ExitCode==0,"child exited "+child.ExitCode);
                lifetime.Cancel();await listener;
                Console.WriteLine("Arrivals "+string.Join(" ",pending.Select(r=>r.Item1.Number+"."+r.Item1.Action)));
                int expectedCount=22+2*referenceItems.Count+3;
                Check(pending.Count==expectedCount,"Checks received incl. empty and advanced copy. Saw "+pending.Count);
                if(pending.Count==expectedCount){
                    Check(pending.Select(p=>p.Item1.Number).SequenceEqual(Enumerable.Range(1,expectedCount).Select(x=>(long)x)),"all messages in click order");
                    int at=22;
                    foreach(var (label,raw) in referenceItems){
                        var normal=pending[at++];var quick=pending[at++];
                        var expected=Cards.Summarize(analyst.Read(raw));
                        Check(normal.Item1.Action==CardAction.Sidekick&&quick.Item1.Action==CardAction.Quick&&normal.Item1.Item==raw&&quick.Item1.Item==raw&&
                            normal.Item2.Name==expected.Name&&normal.Item2.Title==expected.Title&&normal.Item2.Reason==expected.Reason&&normal.Item2.Metrics.SequenceEqual(expected.Metrics)&&
                            quick.Item2.Title==expected.Title&&quick.Item2.Reason==expected.Reason&&normal.Item2.Focus.SequenceEqual(expected.Focus)&&quick.Item2.Focus.SequenceEqual(expected.Focus),
                            "Catalogue reaches Sidekick and quick view · "+label);
                    }
                    Check(pending[at].Item1.Action==CardAction.Sidekick&&pending[at+1].Item1.Action==CardAction.Quick&&
                        pending[at+2].Item1 is {Action:CardAction.Price,Item:"",Update:{State:AskState.Suggested,Amount:"16 Ex",Grade:"Low"} answer}&&
                        answer.For==pending[at+1].Item1.Number&&pending[at+2].Item1.Target==pending[at+1].Item1.Target,"one normal, one advanced and one aggregate through real pipe");
                    Check(pending[0].Item1.Action==CardAction.Sidekick&&pending[1].Item1.Action==CardAction.Quick&&pending[2].Item1.Action==CardAction.Missing,"message order");
                    Check(pending[0].Item2.Name==pending[1].Item2.Name&&pending[1].Item2.Focus.SequenceEqual(pending[0].Item2.Focus)&&pending[0].Item2.Focus.Length==2,"ordinary & advanced agree");
                    Check(pending[2].Item2.Metrics.Length==0&&pending[2].Item2.Name=="","no stale on miss");
                    Check(pending[3].Item1.Action==CardAction.Clear&&pending[3].Item2.Metrics.Length==0,"normal copy miss clears pinned card");
                }
                Check(!Wire.Valid(new Request(1,CardAction.Quick,1,"not an item"))&&!Wire.Valid(new Request(2,CardAction.Quick,1,sample+new string('a',24000)))&&
                    !Wire.Valid(new Request(3,CardAction.Quick,0,sample))&&!Wire.Valid(new Request(1,CardAction.Missing,2,sample))&&!Wire.Valid(new Request(1,(CardAction)77,2,sample)),"invalid and oversized payloads rejected");
                var good=new Request(43,CardAction.Price,1,"",suggested);
                Check(Wire.Valid(good)&&!Wire.Valid(good with {Number=42})&&!Wire.Valid(good with {Item=sample})&&
                    !Wire.Valid(good with {Action=CardAction.Quick,Item=sample})&&!Wire.Valid(good with {Update=null}),"only a matching status can accompany a price message");
                Check(!new AskUpdate(1,AskState.Suggested,"-1 Ex","Medium").Valid&&!new AskUpdate(1,AskState.Suggested,"0 Ex","Low").Valid&&
                    !new AskUpdate(1,AskState.Suggested,"1 Ex","High").Valid&&!new AskUpdate(1,AskState.Busy,"1 Ex").Valid&&
                    !new AskUpdate(1,AskState.Suggested,"https://sample.invalid/","Low").Valid&&!new AskUpdate(1,(AskState)55).Valid,"reject text instead of quote and arbitrary states");
                using var wire=new MemoryStream([0xff,0xff,0x7f,0x7f]);
                try{await Wire.Get<Request>(wire,CancellationToken.None);Check(false,"size guard");}catch(InvalidDataException){Check(true,"size guard");}
                var fake=Guid.NewGuid();
                using var stop=new CancellationTokenSource(1500);
                bool hit=false;
                var denied=new BriefServer(fake,99999999,r=>{hit=true;return Task.FromResult(Brief.Error("bad",""));}).Listen(stop.Token);
                try{await Wire.Exchange(Environment.ProcessId,fake,new Request(1,CardAction.Sidekick,1,sample),stop.Token);Check(false,"wrong caller");}
                catch(Exception e) when(e is IOException or OperationCanceledException or TimeoutException){Check(!hit,"other process rejected");}
                stop.Cancel();await denied;
            }catch(Exception e){Check(false,e.ToString());}
            finally{d.Close();app.Shutdown();}
        }));
        app.Run();
        Console.WriteLine($"Linked integration and overlay · {passes-previous} passed, {failures} failed.");
    }
}
