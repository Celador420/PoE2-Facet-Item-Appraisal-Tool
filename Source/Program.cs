[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("Tests")]
namespace Facet;
using FacetLink;
internal static class Program
{
    [STAThread] public static void Main(string[] args){
        if(args.SequenceEqual(new[]{"--self-test"})||args.SequenceEqual(new[]{"--link-self-test"})){
            bool together=args[0]=="--link-self-test";
            if(together&&SidekickHost.CheckInstall()!=null){Environment.ExitCode=4;return;}
            Environment.ExitCode=SelfTest(together);return;
        }
        bool paired=args.SequenceEqual(new[]{"--sidekick"});
        using var single=new Mutex(true,@"Local\Facet.PoE2.Desktop",out bool primary);
        if(!primary){
            if(!Desk.ShowExisting())MessageBox.Show("Facet is starting. Use its diamond icon in the system tray to reopen it.",Release.App,MessageBoxButton.OK,MessageBoxImage.Information);
            return;
        }
        if(paired){
            string? problem=SidekickHost.AlreadyOpen()?"Exit Sidekick from its tray menu and close the separate Facet window, if open. Then start Sidekick + Facet. Your PoE 2 session can stay open.":SidekickHost.CheckInstall();
            if(problem!=null){MessageBox.Show(problem,"Sidekick + Facet",MessageBoxButton.OK,MessageBoxImage.Information);return;}
        }
        CultureInfo.DefaultThreadCurrentCulture=Inv;
        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
        try{
            var cat=Catalogue.Load();
            var market=new Market(Path.Combine(Settings.Local,"Market"));
            var desk=new Desk(cat,market,pair:paired);
            if(paired)desk.StartMode();
            app.Run(desk);
        }catch(Exception e){
            try{Settings.AtomicWrite(Path.Combine(Settings.Local,"error.txt"),DateTimeOffset.Now+"  "+e.GetType().Name+"\n"+e.StackTrace);}catch{}
            MessageBox.Show("Facet could not start or continue. Keep the Data folder beside Facet.exe. Technical details are in Local/error.txt.","Facet",MessageBoxButton.OK,MessageBoxImage.Error);
        }
    }
    static int SelfTest(bool together){
        CultureInfo.DefaultThreadCurrentCulture=Inv;
        try{
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var cat=Catalogue.Load();
            var market=new Market(Path.Combine(Settings.Local,"Market"));
            var samples=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(Settings.Data("samples.json")))!;
            var analyst=new Analyst(cat,new Market("",false));var desk=new Desk(cat,market,true,together);
            var results=new List<string>();
            foreach(var (id,text) in samples){
                var r=analyst.Read(text);
                if(r.Item.Partial||Trade.Make(r)==null||r.Price.Ex!=null)throw new InvalidDataException("Example failed: "+id);
                if(id=="fulgent"){
                    var link=Trade.Make(r)!;
                    if(!r.HighlightPair||r.Verdict!=Verdict.Investigate||link.Filters.Count!=2||
                       !link.Filters.Any(f=>f.Id=="explicit.stat_681332047"&&f.Min==4)||
                       !link.Filters.Any(f=>f.Id=="explicit.stat_2843214518"&&f.Min==10))throw new InvalidDataException("Pair filters failed");
                }
                desk.Example(id);
                var el=(FrameworkElement)desk.Content;
                el.Measure(new Size(1058,736));el.Arrange(new Rect(0,0,1058,736));el.UpdateLayout();
                results.Add(id+" · "+r.Title);
            }
            var book=cat.Reference;
            var integrated=new List<string>();
            desk.ReferenceExamples();
            foreach(var sample in book.Examples){
                var r=analyst.Read(sample.Text);
                var link=Trade.Make(r);
                var inline=Cards.Summarize(r);
                bool ok=sample.Group switch{
                    "Special jewels"=>r.Item.Variant is { Keys.Count:>0 }&&r.Price.Ex==null&&
                        (sample.Label=="Pale Sovereign's Demand"?r.Item.Variant.Review:
                         !r.Item.Variant.Review&&link?.Filters.Count==r.Item.Variant.Keys.Count),
                    "Base thresholds"=>r.Levels.Length>0,
                    "Trial relics"=>r.Item.Kind=="Relic"&&r.Indexed.Length>0&&link?.Filters.Count==2&&
                         link.Filters.All(s=>s.Id.StartsWith("sanctum.stat_",StringComparison.Ordinal)),
                    _=>r.Indexed.Length>0
                };
                if(!ok||link==null||inline.Metrics.Length!=4||inline.Title!=r.Title||inline.Reason!=r.Reason||r.Price.Ex!=null)
                    throw new InvalidDataException("Built-in check failed · "+sample.Label);
                desk.ReferenceExample(sample.Label);
                var page=(FrameworkElement)desk.Content;
                page.Measure(new Size(1058,736));page.Arrange(new Rect(0,0,1058,736));page.UpdateLayout();
                integrated.Add(sample.Label+" · "+r.Title+" · "+r.Reason+" · "+string.Join(" / ",link.Filters.Select(f=>f.Id+" "+f.Threshold)));
            }
            for(int step=0;step<3;step++)desk.Walk(step,step==2);
            desk.SettingsView();desk.Home();desk.Close();app.Shutdown();
            if(samples.Count!=11||!File.Exists(Settings.Data("Guide.html"))||!File.Exists(Settings.Data("Facet.ico"))||
                !File.Exists(Settings.Data("Notices.txt"))||!File.ReadAllText(Settings.Data("Guide.html")).Contains("Facet"))return 3;
            var check=new{app=typeof(Program).Assembly.GetName().Version!.ToString(),at=DateTimeOffset.Now,league=Settings.League,
                game=cat.Build,bases=cat.Bases.Count,mods=cat.Mods.Length,uniques=cat.Uniques.Count,socketables=cat.Runes.Count,
                referenceDigest=ReferenceBook.Digest,referenceBases=book.Bases.Count,referenceModifiers=book.Mods.Count,pairRules=book.Rules.Length,
                specialJewels=book.Jewels.Count,checkedVariants=integrated,
                market=market.Summary(),samples=results,pairedPreflight=together,mode="Local only. No game, clipboard, browser, network or interactive windows."};
            Settings.AtomicWrite(Path.Combine(Settings.Local,"self-test.json"),JsonSerializer.Serialize(check,new JsonSerializerOptions{WriteIndented=true}));
            return 0;
        }catch(Exception e){
            try{Settings.AtomicWrite(Path.Combine(Settings.Local,"self-test-failure.txt"),e.ToString());}catch{}
            return 2;
        }
    }
}
