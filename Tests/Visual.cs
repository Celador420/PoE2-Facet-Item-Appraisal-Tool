using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.IO;
using System.Runtime.InteropServices;
using Facet;
using static Facet.TextUtil;
internal static partial class QA{
    static void Render(FrameworkElement el,string name,int width=1058,int height=736){
        el.Measure(new Size(width,height));
        el.Arrange(new Rect(0,0,width,height));el.UpdateLayout();
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bmp.Render(el);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using var file=File.Create("Verification/Screens/"+name+".png");enc.Save(file);
    }
    static void PopupImage(Result a,string name){
        var b=Cards.Toast(a);b.Measure(new Size(500,500));
        Render(b,name,482,(int)Math.Ceiling(b.DesiredSize.Height));
    }
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern IntPtr GetStyle(IntPtr hwnd,int index);
    static void Visual(){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var m=new Market("Local/Market");
        var d=new Desk(C,m,true);var shell=(FrameworkElement)d.Content;
        Render(shell,"Home");Render(shell,"Narrow",878,589);
        Hit("Walk me through one");Render(shell,"Walk-1");
        Hit("Compare the rolls");Render(shell,"Walk-2");Render(shell,"Walk-2-narrow",870,558);
        Hit("Check the price");Render(shell,"Walk-3");
        Hit("Try fictional prices");Render(shell,"Walk-4");Render(shell,"Walk-4-narrow",870,558);
        Check(Desc<System.Windows.Controls.TextBlock>(shell).Any(t=>t.Text=="19–20 Ex   ·   Low price confidence"),"Practice range follows the real estimator");
        Hit("Back");Hit("Check the price");Hit("Finish");
        d.Example("bow-jewel");Render(shell,"Example");
        var analysis=new Analyst(C,m);
        using var snapshot=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes("Research/scout-pairs.json"));
        var replay=new Market("",false);
        replay.Put(new Snapshot(Settings.League,"Exchange",Market.Now-3600,Market.ReadPairs(snapshot.RootElement)),false);
        var guideRune=new Analyst(C,replay).Read(Cases["rune"]);
        var guide=Cards.Summarize(guideRune);
        Check(guide.Market is { Conflict:true,Rates.Length:>=2 }&&guide.ExchangeEx==null&&guide.Metrics[2].Value=="None"&&
            guide.Metrics[0].Value!=guide.Metrics[1].Value&&guide.Metrics[3].Value=="Check orders","Historical conflict displays separate markets");
        PopupImage(guideRune,"Historical-rune");
        var fn=typeof(Desk).GetMethod("AddCopy",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
        bool VisibleLabel(string text)=>Desc<System.Windows.Controls.TextBlock>(shell).Any(t=>t.Text==text);
        Hit("Examples");Hit("Fulgent Vessel · find the valuable pair");Render(shell,"Pair-demo");
        Check(VisibleLabel("Example · offline")&&!VisibleLabel("Compare · 2 stats"),"Offline pair example cannot open a live link");
        var pair=(Result)fn.Invoke(d,[Cases["fulgent"],false])!;
        Render(shell,"Fulgent");Render(shell,"Fulgent-small",870,558);
        PopupImage(pair,"Card-Fulgent");
        Hit("Edit search  →");Render(shell,"Fulgent-search");
        Check(VisibleLabel("Min 10")&&VisibleLabel("Min 4")&&VisibleLabel("Excluded")&&VisibleLabel("Compare · 2 stats"),"Two minimums and unselected Shade in search editor");
        Hit("Shades have 12% increased maximum Life");Render(shell,"Pair-all");
        Check(VisibleLabel("Compare · 3 stats")&&!VisibleLabel("Excluded"),"Switch Shade into the search");
        Hit("Pair only");Hit("My rolls");Hit("Match open prefix");Render(shell,"Fulgent-tight");
        Check(VisibleLabel("Min 11")&&VisibleLabel("Min 4")&&VisibleLabel("Compare · 3 stats")&&VisibleLabel("Excluded"),"Own roll minima plus free prefix");
        Hit("Modifiers");Hit("Search & price");Render(shell,"Fulgent-search-small",870,558);
        Check(VisibleLabel("Min 11"),"Keep selection when changing tabs");
        Hit("All stats");Hit("Nearby");Render(shell,"Pair-custom");
        Check(VisibleLabel("Min 10")&&VisibleLabel("Compare · 4 stats"),"All stats and optional open prefix");
        Hit("Reset");Render(shell,"Pair-reset");
        Check(VisibleLabel("Suggested filters")&&VisibleLabel("Compare · 2 stats"),"Return to automatic search");
        Hit("Crafting");Render(shell,"Fulgent-craft");
        Hit("Pin");Check(d.Topmost,"Pin full window");Hit("Pinned");Check(!d.Topmost,"Unpin full window");
        foreach(string name in new[]{"chance","base82","low-roll","split-jewel","caster-jewel","armour","unique","bow-jewel","rune","high-bow","minions"}){
            var r=(Result?)fn.Invoke(d,[Cases[name],false]);Check(r!=null,"Session "+name);
            if(name is "base82" or "chance")d.SwitchTab(1);
            if(name=="unique")d.SwitchTab(2);
            if(name=="rune"){d.SwitchTab(0);Render(shell,"Effects");d.SwitchTab(2);}
            if(name=="high-bow"){d.SwitchTab(2);Render(shell,"Price");Render(shell,"Price-narrow",870,562);d.SwitchTab(0);}
            if(name is "bow-jewel" or "armour" or "base82" or "unique" or "rune" or "high-bow")Render(shell,name);
            if(name is "bow-jewel" or "armour" or "base82" or "unique" or "rune" or "high-bow" or "split-jewel" or "low-roll")PopupImage(r!,"Card-"+name);
        }
        static IEnumerable<T> Desc<T>(DependencyObject root) where T:DependencyObject{
            int n=VisualTreeHelper.GetChildrenCount(root);
            for(int i=0;i<n;i++){
                var child=VisualTreeHelper.GetChild(root,i);
                if(child is T val)yield return val;
                foreach(var k in Desc<T>(child))yield return k;
            }
        }
        void Hit(string label){
            shell.Measure(new Size(1058,736));shell.Arrange(new Rect(0,0,1058,736));shell.UpdateLayout();
            var button=Desc<System.Windows.Controls.Button>(shell).FirstOrDefault(b=>Desc<System.Windows.Controls.TextBlock>(b).Any(t=>t.Text==label));
            Check(button!=null,"Button "+label);
            button?.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }
        Hit("Save");Hit("Review");Render(shell,"Review");
        Hit("Saved");Render(shell,"Saved");
        Check(Desc<System.Windows.Controls.TextBlock>(shell).Any(t=>t.Text=="Grave Gleam"),"Saved item displayed");
        Hit("Recent");Hit("Examples");
        Hit("Campaign boots");Render(shell,"Campaign",1058,806);
        Check(Desc<System.Windows.Controls.TextBlock>(shell).Any(t=>t.Text=="Strong for levelling"),"Levelling example displays campaign-specific verdict");
        Hit("Examples");Hit("Time-Lost jewel");Render(shell,"Radius",1058,806);
        Check(Desc<System.Windows.Controls.TextBlock>(shell).Any(t=>t.Text=="Check radius bonuses"),"Time-Lost jewel verdict");
        Hit("Examples");Hit("Bow jewel");
        Check(((FrameworkElement)d.Content).IsVisible==false,"Main QA window never shown on desktop");
        var history=typeof(Desk).GetField("history",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
        for(int t=0;t<90;t++)fn.Invoke(d,[Cases["bow-jewel"].Replace("Gale Eye","Test "+t),true]);
        fn.Invoke(d,[Cases["bow-jewel"].Replace("Gale Eye","Test 89"),true]);
        var recent=(List<Desk.Entry>)history.GetValue(d)!;
        Check(recent.Count==80&&recent.First().Item.Name=="Test 89"&&recent.Last().Item.Name=="Test 10","Recent caps and deduplicates");
        var flagged=(List<Desk.Entry>)typeof(Desk).GetField("reviewed",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(d)!;
        Check(flagged.Count==80&&flagged.First().Item.Name=="Test 89","Review buffer bounded and deduplicated");
        for(int t=0;t<94;t++)fn.Invoke(d,[Cases["low-roll"].Replace("Rune Turn","Low "+t),true]);
        Check(recent.Count==80&&recent.All(e=>e.Item.Name.StartsWith("Low "))&&flagged.Count==80&&flagged.Last().Item.Name=="Test 10","Ordinary items cannot erase flags");
        Hit("Review");
        shell.Measure(new Size(1058,736));shell.Arrange(new Rect(0,0,1058,736));shell.UpdateLayout();
        Check(Desc<System.Windows.Controls.TextBlock>(shell).Any(t=>t.Text=="Test 89"),"Earlier flags accessible from Review after a fresh batch");
        Hit("Recent");
        d.SettingsView();Render(shell,"Settings");
        Hit("Custom");Render(shell,"Shortcut");Render(shell,"Shortcut-small",870,558);
        Check(VisibleLabel("Set keys")&&VisibleLabel("Ctrl + C → F7"),"Custom confirmation setting");
        Hit("Until next");Hit("Window only");Render(shell,"Window-only");
        Check(!VisibleLabel("Preview card")&&!VisibleLabel("Until next")&&VisibleLabel("Show card"),"Window only hides card settings");
        Hit("Show card");Hit("Advanced only");Hit("Ctrl + C");Hit("6 s");
        Hit("Highlights");Render(shell,"Highlights");Hit("Review only");Hit("All items");
        Hit("Offline");Hit("Paste only");Hit("Done");Hit("Examples");Render(shell,"Offline");
        Check(Desc<System.Windows.Controls.TextBlock>(shell).Any(t=>t.Text=="Offline mode"),"Offline UI");
        Check(Desc<System.Windows.Controls.TextBlock>(shell).Any(t=>t.Text.Contains("Paste only")),"Paste only UI");
        var comps=new Comps(C,Case("armour"));Render((FrameworkElement)comps.Content,"Comparisons",640,661);
        var fields=Desc<System.Windows.Controls.TextBox>((FrameworkElement)comps.Content).ToArray();
        Check(fields.Length==3,"Comparison form fields");
        var amount=fields[1];var box=fields[2];
        box.Text=Cases["armour"]+"\n--------\nNote: ~b/o 17 exalted";
        Check(amount.Text=="17","Price note fills comparison");
        box.Text=Cases["armour"];
        Check(amount.Text=="","No previous listing price left behind");
        amount.Text="18";
        box.Text=Cases["armour"]+"\n--------\nNote: ~price 100 exalted";
        Check(amount.Text=="18","Preserve hand-entered asking price");
        var before=CopyGesture.GetForegroundWindow();
        var test=new Popup{Opacity=0};
        var owner=new WindowInteropHelper(d).EnsureHandle();
        test.Present(Cards.Toast(analysis.Read(Cases["armour"])),owner,new Preferences());
        for(int pos=0;pos<4;pos++){
            test.Present(Cards.Toast(analysis.Read(Cases["rune"])),owner,new Preferences{Position=pos});
            Check(!test.IsActive&&test.IsVisible&&test.Opacity==0,"Hidden card reposition "+pos);
            test.Dismiss();
        }
        var duration=(System.Windows.Threading.DispatcherTimer)typeof(Popup).GetField("timer",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(test)!;
        test.Present(Cards.Toast(pair),owner,new Preferences{Seconds=0});
        Check(!duration.IsEnabled&&test.IsVisible&&!test.IsActive,"Until next never starts a timer or captures focus");
        test.Present(Cards.ErrorToast("Example only"),owner,new Preferences{Seconds=0},temporary:true);
        Check(duration.IsEnabled&&duration.Interval.TotalSeconds==4,"Errors expire even with Until next");
        test.Present(Cards.ErrorToast("Example only"),owner,new Preferences());
        Check(duration.IsEnabled&&duration.Interval.TotalSeconds==6,"Normal timer restored");
        var handle=new WindowInteropHelper(test).Handle;
        var flags=GetStyle(handle,-20).ToInt64();
        Check((flags&0x80000a0)==0x80000a0,"Nonactivating, transparent and tool window flags");
        Check(!test.IsActive&&!test.IsHitTestVisible&&before==CopyGesture.GetForegroundWindow(),"Invisible test did not take focus");
        test.Dismiss();test.Close();comps.Close();d.Close();
        Console.WriteLine($"Render tests · {passes} passed, {failures} failed.");
        app.Shutdown();
    }
}
