using System.Reflection;
using System.Text.Json;
using System.Net;
using System.Runtime.Loader;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sidekick.Common;
using Sidekick.Common.Cache;
using Sidekick.Common.Extensions;
using Sidekick.Common.Platform;
using Sidekick.Common.Settings;
using Sidekick.Common.Ui.Views;
using Sidekick.Modules.Items;
using Sidekick.Modules.Items.FacetLink;
using Sidekick.Modules.Items.Keybinds;
using FacetLink;
using Sidekick.Game;
using Sidekick.Game.Providers;
using Sidekick.Game.Parser;
using Sidekick.Game.Parser.Stats;
using Sidekick.Game.Parser.Filters.AutoSelect;
using Sidekick.Apis.Poe.Trade;

public class Fake:DispatchProxy {
    public Func<string,object?[]?,object?>? Call;
    protected override object? Invoke(MethodInfo? m,object?[]? args)=>Call!(m!.Name,args);
    public static T For<T>(Func<string,object?[]?,object?> f) where T:class{
        T instance=Create<T,Fake>();
        ((Fake)(object)instance).Call=f;
        return instance;
    }
}
internal static partial class Check {
    static int passes;
    static void Is(bool ok,string label){
        if(!ok)throw new Exception(label);
        passes++;
    }
    static async Task<string> Html(IServiceProvider services,Brief b,Sidekick.Game.Parser.Items.Item? subject=null){
        await using var renderer=new HtmlRenderer(services,services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async ()=>{
            var parameters=new Dictionary<string,object?>{{"Reply",Task.FromResult(b)}};
            if(subject!=null){
                var offers=services.GetRequiredService<Sidekick.Modules.Items.Trade.TradeService>();
                offers.Clear();
                parameters.Add("Subject",subject);
                parameters.Add("Offers",offers);
            }
            var args=ParameterView.FromDictionary(parameters);
            var component=await renderer.RenderComponentAsync<FacetBrief>(args);
            return component.ToHtmlString();
        });
    }
    static string[]? catalogueArgs;
    static async Task Main(string[] args){
        if(args is ["--stock-uniques",_] or ["--verify-uniques",_] or ["--unique-checks"] or ["--filter-checks",_]){
            catalogueArgs=args;
            Environment.SetEnvironmentVariable(Wire.Variable,Wire.Session(Guid.NewGuid()));
        }
        if(args is ["--coin"]){
            coin=true;
            Environment.SetEnvironmentVariable(Wire.Variable,Wire.Session(Guid.NewGuid()));
        }
        if(args.SequenceEqual(new[]{"--replay"})||args.SequenceEqual(new[]{"--probe"})){
            replay=true;probe=args[0]=="--probe";
            Environment.SetEnvironmentVariable(Wire.Variable,Wire.Session(Guid.NewGuid()));
        }
        // All Sidekick dependencies are local files. No keyboard hook, network client or real clipboard.
        if(Guid.TryParseExact(Environment.GetEnvironmentVariable("FACET_QA_RUNTIME_ID"),"N",out var id)){
            string here=Path.GetFullPath(Path.Combine("Verification","Isolated-"+id.ToString("N")));
            if(args is ["--session-check"] or ["--tray-exit"]){
                if(!OperatingSystem.IsWindows()||Path.GetDirectoryName(typeof(FacetBrief).Assembly.Location)!=here)
                    throw new InvalidOperationException("Run the session tests in an isolated Windows runtime.");
                try{TestSession(args[0]=="--tray-exit");}
                catch(Exception e){Console.Error.WriteLine(e); Environment.ExitCode=2;}
                return;
            }
            CheckRuntime(here);
        }else{
            var stock=Path.GetFullPath("Vendor/Stock/current");
            AssemblyLoadContext.Default.Resolving+=(ctx,name)=>{
                var path=Path.Combine(stock,name.Name+".dll");
                return File.Exists(path)?ctx.LoadFromAssemblyPath(path):null;
            };
        }
        await Run();
    }
    static bool replay,probe,coin;
    static async Task Run(){
        string assembly=typeof(FacetBrief).Assembly.Location;
        Is(File.ReadAllBytes(assembly).AsSpan().SequenceEqual(File.ReadAllBytes("Build/Module/bin/Release/net10.0/Sidekick.Modules.Items.dll")),"tested assembly");
        Is(FacetSession.Connected,"paired session");
        await TestPairedUpdates();
        Is(Environment.GetEnvironmentVariable(Wire.Variable)==null,"no further inheritance");
        Is(FacetSession.IsPoe2("Path of Exile 2")&&!FacetSession.IsPoe2("Path of Exile")&&!FacetSession.IsPoe2("Editor • Path of Exile 2"),"game title gate");
        var samples=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText("../Data/samples.json"))!;
        var cases=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText("../Tests/cases.json"))!;
        string? text=cases["plain-fulgent"].Replace("\n","\r\n");
        int read=0,adv=0,opens=0,closes=0,clears=0;
        bool active=true;
        string? route=null;
        string shortcut="Ctrl+D";
        var proc=Fake.For<IProcessProvider>((n,_)=>n=="get_IsPathOfExileInFocus"?active:throw new Exception("Unexpected process operation "+n));
        var input=Fake.For<IInputProvider>((n,_)=>n=="get_UsedKeybinds"?
            new HashSet<string?>{"F2","Ctrl+D","Ctrl+Alt+D"}:throw new Exception("Unexpected input "+n));
        var stopped=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var app=Fake.For<IApplicationService>((n,_)=>{
            if(n!="Shutdown")throw new Exception("Unexpected host request "+n);
            stopped.SetResult();return null;
        });
        var config=Fake.For<ISettingsService>((n,args)=>n switch{
            "add_OnSettingsChanged" or "remove_OnSettingsChanged"=>null,
            "GetGameAsync"=>Task.FromResult(GameType.Poe2),
            "GetStringAsync"=>Task.FromResult((string?)args?[0] switch{
                SettingKeys.LanguageParser=>coin?"ru":"en", SettingKeys.KeyOpenPriceCheck=>shortcut,_=>null
            }),
            "GetDoubleAsync"=>Task.FromResult(0.1),
            "GetBoolAsync"=>Task.FromResult((string?)args?[0]==AutoSelectPreferences.DefaultFillMinSettingKey),
            "GetObjectAsync" when (string?)args?[0]==AutoSelectPreferences.DefaultSelectCategoriesSettingKey=>Task.FromResult(new List<StatCategory>{StatCategory.Fractured}),
            "GetObjectAsync"=>Task.FromResult<AutoSelectPreferences?>(null),
            _=>throw new Exception("Unexpected setting "+n)
        });
        var cache=Fake.For<IScopedCacheProvider>((n,_)=>{Is(n=="Clear","cache operation");clears++;return null;});
        var clip=Fake.For<IClipboardProvider>((n,a)=>{
            Is(n=="Copy","Only the Sidekick copy method may run");
            if(a?[0] is true)adv++;else read++;
            return Task.FromResult(text);
        });
        var views=Fake.For<IViewLocator>((n,a)=>{
            Is(a?[0] is SidekickViewType.Overlay,"overlay only");
            if(n=="Open"){opens++;route=(string?)a![1];}
            else if(n=="Close")closes++;
            else if(n=="IsOpened")return true;
            else throw new Exception("unplanned view event "+n);
            return null;
        });
        var registry=new ServiceCollection();
        registry.AddLogging().AddOptions().AddLocalization();
        registry.AddSidekickCommon(SidekickApplicationType.Avalonia);
        registry.AddSingleton(app);registry.AddSingleton(cache);
        registry.AddSingleton(config);registry.AddSingleton(views);registry.AddSingleton(input);registry.AddSingleton(clip);registry.AddSingleton(proc);
        registry.AddSingleton(Fake.For<IItemTradeService>((n,args)=>qaTrade?.Invoke(n,args)??throw new Exception("No network calls allowed in QA "+n)));
        registry.AddScoped<Sidekick.Apis.Poe.Trade.Filters.TradeFilterParser>();
        registry.AddScoped<Sidekick.Common.Ui.Utilities.SafeJsRuntime>();
        registry.AddScoped<Sidekick.Common.Ui.Sections.SectionService>();
        registry.AddSingleton(Fake.For<Sidekick.Apis.PoeWiki.IPoeWikiClient>((n,_)=>throw new Exception("No Wiki calls: "+n)));
        registry.AddSingleton<Microsoft.JSInterop.IJSRuntime,OfflineUi>();
        registry.AddSidekickGameParser().AddSidekickGameProviders().AddSidekickItems();
        if(catalogueArgs is ["--filter-checks",_])RegisterTestSignIn(registry);
        using var services=registry.BuildServiceProvider();
        if(catalogueArgs is ["--filter-checks",var file]){await FilterChecks(services,file);return;}
        if(catalogueArgs!=null){await Catalogue(services,catalogueArgs);return;}
        if(coin){await Coin(services);return;}
        if(replay){await Replay(services);return;}
        var setup=services.GetRequiredService<IOptions<SidekickConfiguration>>().Value;
        Is(setup.InputHandlers.Contains(typeof(QuickCheckKeybindHandler))&&setup.InputHandlers.Contains(typeof(PriceCheckItemKeybindHandler)),"both keybinds registered");
        var assigned=services.GetRequiredService<QuickCheckKeybindHandler>();
        var bound=services.GetRequiredService<PriceCheckItemKeybindHandler>();
        if(!ReferenceEquals(bound,services.GetRequiredService<PriceCheckItemKeybindHandler>())||
            !ReferenceEquals(assigned,services.GetRequiredService<QuickCheckKeybindHandler>()))
            throw new Exception("Must update the same native handlers");
        await bound.Initialize();
        await assigned.Initialize();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(8));
        if(!bound.Keybinds.SequenceEqual(new[]{"Ctrl+Shift+K"})||!assigned.Keybinds.SequenceEqual(new[]{"F7"}))
            throw new Exception("Parent did not set the actual native shortcuts");
        FacetSession.DesktopKeys=null;await bound.Initialize();await assigned.Initialize();
        Console.WriteLine("PASS paired control pipe, change, conflict, restore and simulated exit across processes.");
        Is(assigned.Keybinds.SequenceEqual(new[]{"Ctrl+Alt+D"}),"correct quick shortcut");
        using var normal=new PriceCheckItemKeybindHandler(views,clip,proc,config,cache,input,NullLogger<PriceCheckItemKeybindHandler>.Instance){GameWindow=()=>1644};
        using var quick=new QuickCheckKeybindHandler(config,proc,clip,views){GameWindow=()=>1644};
        await normal.Initialize();await quick.Initialize();
        Is(normal.Keybinds.SequenceEqual(new[]{"Ctrl+D"})&&!normal.Keybinds.Intersect(quick.Keybinds).Any(),"disjoint Ctrl+D");
        FacetSession.DesktopKeys=new("Ctrl+Shift+K","F7");
        await normal.Initialize();await quick.Initialize();
        if(!normal.Keybinds.SequenceEqual(new[]{"Ctrl+Shift+K"})||!quick.Keybinds.SequenceEqual(new[]{"F7"})||
           quick.IsValid("Ctrl+Alt+D")||!quick.IsValid("F7"))throw new Exception("Custom shortcuts did not reach native handlers");
        FacetSession.DesktopKeys=new("Mouse 5","Mouse 4");
        await normal.Initialize();await quick.Initialize();
        if(!normal.Keybinds.SequenceEqual(new[]{"Mouse 5"})||!quick.Keybinds.SequenceEqual(new[]{"Mouse 4"})||
           !normal.IsValid("Mouse 5")||!quick.IsValid("Mouse 4")||quick.IsValid("Mouse 5")||quick.IsValid("F7"))
            throw new Exception("Wrong mouse binding in native handlers");
        active=false;
        if(normal.IsValid("Mouse 5")||quick.IsValid("Mouse 4"))throw new Exception("Side button allowed outside the game");
        active=true;
        Console.WriteLine("PASS both side buttons and foreground guard.");
        FacetSession.DesktopKeys=null;await normal.Initialize();await quick.Initialize();
        Console.WriteLine("PASS custom native item and quick bindings replaced and restored without editing the shared profile.");
        active=false;await quick.Execute("Ctrl+Alt+D");Is(adv==0&&closes==0,"reject outside game");
        active=true;await quick.Execute("Ctrl+D");Is(adv==0,"reject base chord");
        await normal.Execute("Ctrl+D");
        Is(opens==1&&read==0&&adv==1&&clears==1,"one detailed copy one normal window only");
        Is(route!=null&&route.StartsWith("/item/")&&route[6..].DecodeBase64Url()==text,"unaltered CRLF item route");
        var pending=FacetSession.Inbox.Find(route![6..].DecodeBase64Url());
        Is(pending!=null&&FacetSession.Inbox.Find(text+" ")==null,"exact item only");
        var pair=await pending!.Reply;
        Console.WriteLine("Normal "+pair.Title+" "+pair.Reason);
        Is(pair.Name=="Fulgent Vessel"&&pair.Focus.Length==2&&pair.Focus.Any(x=>x.Threshold=="Min 4")&&pair.Focus.Any(x=>x.Threshold=="Min 10")&&pair.Focus.All(x=>!x.Label.Contains("Shades")),"core stats only");
        Is(pair.Metrics.Length==4&&pair.Metrics[3].Value=="Unknown","no inferred sale price");
        await CheckSelection(services,text,pair);
        ExchangeCases();
        await ManualQueries(services);
        await CheckRecovery(services,pair);
        await CheckRitual(services,pair);
        await CheckPriceCards(services,text,pair);
        var samplePath="Verification/Rendered";
        Directory.CreateDirectory(samplePath);
        var html=await Html(services,pair);
        Is(html.Contains("Suggested filters")&&html.Contains("Fulgent Vessel")&&html.Contains("details open")&&!html.Contains("<script"),"actual component rendered");
        File.WriteAllText(samplePath+"/plain-fulgent.html",html);
        text=samples["fulgent"];
        await quick.Execute("Ctrl+Alt+D");
        Is(adv==2&&read==0&&opens==1&&closes==1&&clears==1,"one advanced copy, no new view or trade operation");
        Is(FacetSession.Inbox.Find(cases["plain-fulgent"].Replace("\n","\r\n"))==null,"no stale inline card");
        text=null;await quick.Execute("Ctrl+Alt+D");
        Is(adv==3&&read==0&&opens==1,"miss does not call trade");
        await normal.Execute("Ctrl+D");
        Is(adv==4&&opens==1,"missing paired copy never forwards a keystroke or opens stale item");
        Is(FacetSession.Inbox.Find(samples["fulgent"])==null,"normal copy miss invalidates the previous brief");
        foreach(var kv in samples){
            text=kv.Value;
            await normal.Execute("Ctrl+D");
            var r=await FacetSession.Inbox.Find(text)!.Reply;
            Is(r.Metrics.Length==4&&r.Name.Length>0,kv.Key+" summary "+r.Title);
            if(kv.Key=="fulgent")Is(r.Title==pair.Title&&r.Focus.SequenceEqual(pair.Focus),"plain and advanced agree");
            await CheckOtherComparisons(services,kv.Key,text);
            File.WriteAllText(samplePath+"/"+kv.Key+".html",await Html(services,r));
        }
        var escaped=await Html(services,pair with {Name="<script>alert(1)</script>"});
        var catalogue=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText("Verification/Bridge-catalogues.json"))!;
        Directory.CreateDirectory("Verification/Reference-cards");
        Is(catalogue.Count==27,"complete reference replay");
        int extraCard=0;
        foreach(var kv in catalogue){
            text=kv.Value;
            int prior=opens;
            await normal.Execute("Ctrl+D");
            var result=await FacetSession.Inbox.Find(text)!.Reply;
            var rendered=await Html(services,result);
            File.WriteAllText("Verification/Reference-cards/"+(++extraCard)+".html",rendered);
            Is(result.Metrics.Length==4&&result.Reason.Length>0&&rendered.Contains("Facet appraisal")&&opens==prior+1,"Catalogue inline · "+kv.Key);
            if(kv.Key=="Speed + relics"||kv.Key=="More choices")await CheckRelic(services,text,result);
            if(text.Contains("Rarity: Unique"))await ProbeVariant(services,text,result);
            if(kv.Key=="Prism of Belief")Is(result.Reason=="+2 Ice Shot"&&result.Metrics[3].Value=="Unknown","skill-specific comparison");
            await quick.Execute("Ctrl+Alt+D");
            Is(opens==prior+1,"Quick card opened no extra listing · "+kv.Key);
        }
        Is(!escaped.Contains("<script>")&&escaped.Contains("&lt;script&gt;"),"Razor escapes user content");
        shortcut="Ctrl+Alt+D";await quick.Initialize();
        Is(quick.Keybinds.Count==0,"reserved by price key");
        int fakeSends=0,window=1,copies=0;
        var inbox=new FacetInbox(req=>{fakeSends++;return Task.FromResult(pair);});
        var action=new QuickAction();
        await action.Run(()=>0,()=>throw new Exception(),()=>throw new Exception(),inbox);
        await action.Run(()=>window,()=>{window=2;return Task.FromResult(text);},()=>{},inbox);
        Is(fakeSends==0,"focus change discarded");
        var ready=new TaskCompletionSource<string?>();
        var first=action.Run(()=>1,()=>{copies++;return ready.Task;},()=>{},inbox);
        await action.Run(()=>1,()=>throw new Exception("overlap"),()=>{},inbox);
        ready.SetResult(text);await first;
        Is(copies==1&&fakeSends==1,"overlap rejected");
        var last=Task.FromResult(pair);var old=new TaskCompletionSource<Brief>();
        var drain=new FacetInbox(req=>req.Number==1?old.Task:last);
        drain.Submit(CardAction.Sidekick,1,samples["armour"]);
        drain.Submit(CardAction.Sidekick,1,samples["fulgent"]);
        old.SetResult(Brief.Error("old item",""));
        Is(drain.Find(samples["armour"])==null&&await drain.Find(samples["fulgent"])!.Reply==pair,"old reply cannot win");
        var down=new FacetInbox(_=>throw new IOException());
        down.Submit(CardAction.Sidekick,1,text);
        Is((await down.Find(text)!.Reply).Title=="Facet unavailable","failure leaves Sidekick usable");
        shortcut="Ctrl+D";
        // The paired integration must use the same detailed text on both paths.
        var detailed=samples["fulgent"].ReplaceLineEndings("\r\n");
        using var hot=new QuickCheckKeybindHandler(config,proc,clip,views,services.GetRequiredService<IServiceScopeFactory>()){GameWindow=()=>1644};
        await hot.Initialize();
        int opened=opens,ordinary=read,detailedCopies=adv;
        await CheckSmart(services,detailed,detailed,pair,
            async ()=>{text=detailed;await normal.Execute("Ctrl+D");},
            async ()=>{text=detailed;await hot.Execute("Ctrl+Alt+D");await hot.Latest;});
        Is(opens==opened+1&&read==ordinary&&adv==detailedCopies+2,"one visible route and exactly two advanced copies");
        Console.WriteLine($"PASS {passes} checks. {opens} simulated item routes, {adv} simulated advanced copies. Rendered all {extraCard} catalogue cases.");
    }
}
