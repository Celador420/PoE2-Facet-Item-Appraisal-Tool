using System.Net;
using System.Text.Json;
using FacetLink;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Sidekick.Apis.Poe.Trade;
using Sidekick.Apis.Poe.Trade.Authentication;
using Sidekick.Apis.Poe.Trade.Clients;
using Sidekick.Apis.Poe.Trade.Filters;
using Sidekick.Game.Parser;
using Sidekick.Game.Parser.Filters.AutoSelect;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Properties;
using Sidekick.Game.Parser.Properties.Definitions;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Game.Parser.Trade.Requests.Filters;
using Sidekick.Apis.PoeNinja.Exchange;
using Sidekick.Apis.PoeNinja.Stash;
using Sidekick.Apis.Poe2Scout.History.Models;
using Sidekick.Game.Providers;
using Sidekick.Game.Providers.Languages;
using Sidekick.Modules.Items.FacetLink;
using Sidekick.Modules.Items.Trade;
using Sidekick.Modules.Items.Authentication;
using TradeFilter=Sidekick.Game.Parser.Filters.Types.TradeFilter;

internal static partial class Check
{
    static AuthenticationState demoState=AuthenticationState.Unauthenticated;
    static DateTimeOffset? testExpiry;
    static Action? loginChange;
    static object? UpdateLogin(object?[]? args,bool subscribe){
        if(subscribe)loginChange+=(Action)args![0]!;
        else loginChange-=(Action)args![0]!;
        return null;
    }
    static int loginCalls;
    static void RegisterTestSignIn(IServiceCollection registry){
        registry.AddSingleton(Fake.For<IAuthenticationService>((operation,args)=>operation switch{
            "add_OnStateChanged"=>UpdateLogin(args,true),
            "remove_OnStateChanged"=>UpdateLogin(args,false),
            "GetCurrentState"=>Task.FromResult(demoState),
            "GetExpiration"=>Task.FromResult(testExpiry),
            _=>throw new InvalidOperationException("Unexpected sign-in call "+(++loginCalls))
        }));
    }
    static async Task TestSignIn(IServiceProvider services){
        var saved=System.Globalization.CultureInfo.CurrentUICulture;
        try{
            System.Globalization.CultureInfo.CurrentUICulture=System.Globalization.CultureInfo.GetCultureInfo("en-US");
            foreach(var state in new[]{AuthenticationState.Unauthenticated,AuthenticationState.Authenticated,AuthenticationState.InProgress}){
                demoState=state;
                testExpiry=state==AuthenticationState.Authenticated?DateTimeOffset.UtcNow.AddHours(30):null;
                await using var renderer=new HtmlRenderer(services,services.GetRequiredService<ILoggerFactory>());
                var markup=await renderer.Dispatcher.InvokeAsync(async()=>
                    (await renderer.RenderComponentAsync<AuthenticationStatus>()).ToHtmlString());
                Is(markup.Contains("Sign in for more filters")== (state==AuthenticationState.Unauthenticated)
                    &&loginCalls==0,"Optional sign-in shown only when signed out");
                if(state==AuthenticationState.Authenticated)
                    Is(markup.Contains("30:00 left")&&markup.Contains("Saved in your Windows profile until"),"Saved login shows remaining time and local deadline");
            }
            demoState=AuthenticationState.Unauthenticated;
            testExpiry=DateTimeOffset.UtcNow.AddMinutes(-1);
            await using(var renderer=new HtmlRenderer(services,services.GetRequiredService<ILoggerFactory>())){
                await renderer.Dispatcher.InvokeAsync(async()=>{
                    var view=await renderer.RenderComponentAsync<AuthenticationStatus>();
                    Is(view.ToHtmlString().Contains("Session expired"),"Existing expired session distinguished from first use");
                    demoState=AuthenticationState.InProgress;
                    loginChange?.Invoke();
                    Is(!view.ToHtmlString().Contains("Session expired"),"Do not offer another login while signing in");
                    testExpiry=DateTimeOffset.UtcNow.AddMinutes(120);
                    demoState=AuthenticationState.Authenticated;
                    loginChange?.Invoke();
                    Is(view.ToHtmlString().Contains("02:00 left"),"Login refresh on the open panel");
                    testExpiry=null;
                    loginChange?.Invoke();
                    Is(view.ToHtmlString().Contains("Authenticated")&&!view.ToHtmlString().Contains("left)"),"No cached countdown for missing expiry");
                    demoState=AuthenticationState.Unauthenticated;
                    loginChange?.Invoke();
                    Is(view.ToHtmlString().Contains("Sign in for more filters"),"Clean profile has no expiry warning");
                });
            }
            demoState=AuthenticationState.Unauthenticated;
            await using(var renderer=new HtmlRenderer(services,services.GetRequiredService<ILoggerFactory>())){
                await renderer.Dispatcher.InvokeAsync(async()=>{
                    var view=await renderer.RenderComponentAsync<FilterLoginHint>();
                    Is(view.ToHtmlString().Contains("Sign in below"),"Complexity hint for signed-out state");
                    foreach(var state in new[]{AuthenticationState.InProgress,AuthenticationState.Authenticated,AuthenticationState.Unauthenticated}){
                        demoState=state;
                        loginChange?.Invoke();
                        Is(view.ToHtmlString().Contains("Sign in below")== (state==AuthenticationState.Unauthenticated),
                            "Open error follows changed login "+state);
                    }
                });
            }
            Is(loginChange==null&&loginCalls==0,"Hint unsubscribed and never initiated authentication");
            Console.WriteLine("Saved session checks passed.");
        }finally{System.Globalization.CultureInfo.CurrentUICulture=saved;}
    }
    static async Task FilterChecks(IServiceProvider services,string file)
    {
        await InitializeParser(services);
        await TestSignIn(services);
        var leagues=services.GetRequiredService<LeagueProvider>();
        typeof(LeagueProvider).GetProperty("Current")!.SetValue(leagues,
            new Sidekick.Game.Leagues.League{Id="Offline",Text="Offline",Game=Sidekick.Game.GameType.Poe2});
        using var capture=new CaptureTradeRequest();
        var api=new ItemTradeService(NullLogger<ItemTradeService>.Instance,
            services.GetRequiredService<ICurrentGameLanguage>(),capture,leagues);
        var samples=JsonSerializer.Deserialize<Dictionary<string,RingCase>>(File.ReadAllText(file))!;
        Task<List<TradeFilter>> Build(Item item)=>SmartSearch.Build(item,services.GetRequiredService<PropertyParser>(),
            services.GetRequiredService<StatParser>(),services.GetRequiredService<PseudoParser>(),services.GetRequiredService<TradeFilterParser>(),
                services.GetRequiredService<Sidekick.Common.Settings.ISettingsService>());
        async Task<string> Payload(Item item,List<TradeFilter> filters){
            capture.Body=null;
            await api.Search(item,filters);
            return capture.Body??throw new InvalidOperationException("No local request");
        }
        var seen=new HashSet<string>();
        foreach(var (name,fixture) in samples)
        {
            var item=await PairedItems.Parse(services,fixture.Text.ReplaceLineEndings("\r\n"));
            var brief=fixture.Summary;
            var filters=await Build(item);
            StatPlan.OpenEditor(item,filters);
            TradeFilter[] All()=>StatPlan.Flatten(filters).ToArray();
            StatFilter[] Rows()=>All().OfType<StatFilter>().ToArray();
            string Ids(StatFilter f)=>string.Join(',',f.Stat.Definitions.SelectMany(d=>d.TradeIds??[]).Where(s=>s.StartsWith("explicit.")));
            var native=Rows().ToDictionary(row=>row,Ids);
            var proof=brief.Resolved??[];
            Console.WriteLine($"{name} · {item.ItemClass?.Type} {item.TradeItem?.Type} · {proof.Length} pool rows.");
            Is(proof.Length>0,name+" supplied resolved rows");
            if(name=="runic"){
                var other=brief.Identity! with {Ward=83};
                Is(!StatPlan.ResolveRolls(item,filters,brief with {Identity=other})&&
                   !StatPlan.ResolveRolls(item,filters,brief with {Identity=brief.Identity! with {Runes=false}}),
                   "A different Ward value or rune state leaves all controls unchanged");
            }
            if(name=="lifeQuality"){
                var other=brief.Identity! with {CatalystLine="Quality (Life Modifiers): +3% (augmented)"};
                Is(!StatPlan.ResolveRolls(item,filters,brief with {Identity=other})&&
                   !StatPlan.ResolveRolls(item,filters,brief with {Identity=brief.Identity! with {CatalystLine=null},
                       Basis=brief.Basis! with {Catalyst=false}}),
                   "A different or missing catalyst header cannot narrow a native trade filter");
            }
            bool local=name is "gloves" or "shield";
            bool totals=local||name=="bow";
            if(local){
                var first=Rows()[0];
                first.Checked=true;first.Min=71;first.Max=115;
                Is(!StatPlan.ResolveRolls(item,filters,brief with {Resolved=null})&&
                   !StatPlan.ResolveRolls(item,filters,brief with {Resolved=[..proof,..proof]})&&
                   !StatPlan.ResolveRolls(item,filters,brief with {Caution="Unknown"})&&
                   !StatPlan.ResolveRolls(item,filters,brief with {Basis=brief.Basis! with {Base="Wrong"}})&&
                   !StatPlan.ResolveRolls(item,filters,brief with {Resolved=proof.Select(r=>r with {Value=r.Value+.1}).ToArray()}),
                   name+" unmatched, ambiguous and cautious retain native rows");
                Is(first==Rows()[0]&&first.Min==71&&first.Max==115&&first.Checked,name+" unchanged selection before the match");
            }
            using var renderer=new ClickRenderer(services);
            await renderer.Dispatcher.InvokeAsync(async ()=>{
                int changes=0;
                var ready=new TaskCompletionSource<Brief>(TaskCreationOptions.RunContinuationsAsynchronously);
                var attaching=renderer.Attach(ParameterView.FromDictionary(new Dictionary<string,object?>{
                    {"Reply",ready.Task},{"Item",item},{"Filters",filters},
                    {"Edited",EventCallback.Factory.Create(new object(),(Action)(()=>changes++))}
                }));
                Is(!attaching.IsCompleted,name+" deferred assessment");
                ready.SetResult(brief);
                await attaching;
                foreach(var roll in proof){
                    var row=Rows().Single(r=>r.Stat.Text.Equals(roll.Label,StringComparison.OrdinalIgnoreCase));
                    Is(Ids(row)==roll.StatId,name+" mapped "+roll.Label+" instead got "+Ids(row));
                    Is(item.Stats.Contains(TradeRows.Original(row.Stat)),name+" direct link back to original price evidence");
                    var family=TradeFamily.All.Single(f=>f.Accepts(row.Stat.Definitions[0].Text)&&f.Ids.Contains(roll.StatId));
                    var query=new Query();
                    new StatFilter(row.Stat,item.Game){Checked=true,Min=roll.Value,Max=roll.Value}.PrepareTradeRequest(query,item);
                    Is(query.Stats is [{Type:StatType.And,Filters:[var one]}]&&one.Id==roll.StatId&&
                        one.Value?.Min==roll.Value&&one.Value.Max==roll.Value,name+" only the intended ID");
                    seen.Add(family.Label);
                }
                Is(native.All(entry=>entry.Value==Ids(entry.Key)),name+" no shared definition changes");
                if(name=="belt")Is(Ids(Rows()[1]).Contains(','),"special ES keeps its choices");
                Is(!StatPlan.ResolveRolls(item,filters,brief),name+" applying the same proof is idempotent");
                if(name is "ruby" or "charm"){
                    bool gem=name=="ruby";
                    var level=All().OfType<ItemLevelFilter>().Single();
                    level.Checked=true;level.Min=gem?82:83;
                    var expected=gem?new Dictionary<string,double?>{
                        ["explicit.stat_1315743832"]=14,["explicit.stat_4147897060"]=4,
                        ["explicit.stat_2968503605"]=12,["explicit.stat_2745872050"]=5
                    }:new Dictionary<string,double?>{
                        ["implicit.stat_3310778564"]=null,["explicit.stat_2541588185"]=30,["explicit.stat_1873752457"]=.18
                    };
                    foreach(var f in Rows()){
                        var key=f.Stat.Definitions.SelectMany(d=>d.TradeIds??[]).SingleOrDefault(expected.ContainsKey);
                        f.Checked=key!=null;
                        if(key!=null){f.Min=expected[key];f.Max=null;}
                    }
                    var manual=await Payload(item,filters);
                    using var document=JsonDocument.Parse(manual);
                    var request=document.RootElement.GetProperty("query");
                    var terms=request.GetProperty("stats").EnumerateArray().SelectMany(g=>g.GetProperty("filters").EnumerateArray()).ToArray();
                    var flags=request.GetProperty("filters").GetProperty("misc_filters").GetProperty("filters");
                    var types=request.GetProperty("filters").GetProperty("type_filters").GetProperty("filters");
                    Is(request.GetProperty("type").GetString()==(gem?"Ruby":"Amethyst Charm")&&
                       types.GetProperty("ilvl").GetProperty("min").GetInt32()==level.Min&&
                       flags.EnumerateObject().Select(t=>t.Name).Order().SequenceEqual(["corrupted","mirrored"]),
                       name+" exact base, chosen item level and two remaining restrictions");
                    Is(terms.Length==expected.Count&&expected.All(k=>terms.Count(t=>t.GetProperty("id").GetString()==k.Key&&
                       (t.GetProperty("value").TryGetProperty("min",out var val)?val.GetDouble():(double?)null)==k.Value)==1)&&
                       request.GetProperty("stats").EnumerateArray().All(g=>g.GetProperty("type").GetString()=="and"),
                       name+" one term per selected row with manual thresholds preserved");
                    Console.WriteLine($"{name} · {terms.Length} exact manual terms, item level {level.Min}, two conditions.");
                    if(!gem){
                        Is(renderer.Caption.Contains("Use 2"),"Both rolls offered on the charm");
                        await renderer.Click();
                        using var compared=JsonDocument.Parse(await Payload(item,filters));
                        var cq=compared.RootElement.GetProperty("query");
                        Is(cq.GetProperty("stats").EnumerateArray().Single().GetProperty("filters").GetArrayLength()==2&&
                           !cq.GetRawText().Contains("3310778564")&&level.Checked,"Optional comparison leaves the fixed trigger off");
                        await renderer.Click();
                        Is(manual==await Payload(item,filters),"Undo restores the player's explicit trigger");
                    }
                    foreach(var field in All().OfType<TriStatePropertyFilter>().Where(f=>f is SplitFilter or FracturedFilter or DesecratedFilter)){
                        var saved=field.CustomAutoSelect;
                        field.CustomAutoSelect=new(){Mode=AutoSelectMode.Custom};
                        foreach(var value in new bool?[]{true,false,null}){
                            field.Checked=value;
                            StatPlan.ComparisonDefaults(item,filters);
                            Is(field.Checked==value,"Respect saved Yes, No and Any "+field.GetType().Name);
                        }
                        field.CustomAutoSelect=saved;
                    }
                }
                if(local){
                    Is(changes==1&&Rows()[0] is {Checked:true,Min:71,Max:115}&&!Rows()[1].Checked&&Rows()[0].UsePrimaryCategory==native.Keys.First().UsePrimaryCategory,
                        name+" deferred reply retained manual state and unchecked row");
                    var terms=name=="shield"?new[]{0,1,2,4,6}:new[]{0,1,2,4,5};
                    double[] values=name=="shield"?[81,26,123,34,27]:[72,22,26,20.25,32];
                    for(int n=0;n<terms.Length;n++){
                        var f=Rows()[terms[n]];f.Checked=true;f.Min=values[n];f.Max=null;
                        var old=native.Keys.ElementAt(terms[n]);old.Checked=true;old.Min=f.Min;old.Max=null;
                    }
                    var before=new Query();
                    foreach(var f in native.Keys.Where(r=>r.Checked))f.PrepareTradeRequest(before,item);
                    var original=before.Stats.SelectMany(g=>g.Filters).Count();
                    var current=new Query();
                    foreach(var f in Rows().Where(r=>r.Checked))f.PrepareTradeRequest(current,item);
                    var now=current.Stats.SelectMany(g=>g.Filters).ToArray();
                    Is(original==7&&now.Length==5&&current.Stats.All(s=>s.Type==StatType.And)&&
                        now.Select(t=>t.Value!.Min).Order().SequenceEqual(values.Order().Select(v=>(double?)v)),
                        name+" seven alternatives become five exact terms with original minima");
                    var wire=await Payload(item,filters);
                    Is(wire.Contains("explicit.stat_3484657501")&&wire.Contains("explicit.stat_4052037485")&&
                        !wire.Contains("explicit.stat_809229260")&&!wire.Contains("explicit.stat_3489782002"),name+" local IDs on wire");
                    // Separate miscellaneous exclusions from stat cost without
                    // removing the player's preferences or contacting Trade.
                    var misc=All().OfType<TriStatePropertyFilter>().Where(f=>f.Checked==false).ToArray();
                    using(var full=JsonDocument.Parse(wire)){
                        var block=full.RootElement.GetProperty("query").GetProperty("filters").GetProperty("misc_filters").GetProperty("filters");
                        Is(block.EnumerateObject().Select(t=>t.Name).Order().SequenceEqual(["corrupted","mirrored"])&&misc.Length==2,
                            name+" only corruption and mirroring remain excluded");
                        var flags=All().OfType<TriStatePropertyFilter>().Where(f=>f is SplitFilter or FracturedFilter or DesecratedFilter).ToArray();
                        Is(flags.Length==2&&flags.OfType<DesecratedFilter>().Count()==1&&flags.OfType<FracturedFilter>().Count()==1&&
                           flags.All(f=>f.Checked==null),name+" two optional restrictions, no unsupported PoE 2 split");
                        foreach(var f in flags)f.Checked=f is DesecratedFilter;
                        using(var edited=JsonDocument.Parse(await Payload(item,filters))){
                            var manualFlags=edited.RootElement.GetProperty("query").GetProperty("filters").GetProperty("misc_filters").GetProperty("filters");
                            Is(!manualFlags.TryGetProperty("split",out _)&&
                               manualFlags.GetProperty("desecrated").GetProperty("option").GetString()=="true"&&
                               manualFlags.GetProperty("fractured_item").GetProperty("option").GetString()=="false",name+" manual Yes and No sent");
                        }
                        foreach(var f in flags)f.Checked=null;
                        foreach(var f in misc)f.Checked=null;
                        try{
                            using var reduced=JsonDocument.Parse(await Payload(item,filters));
                            var q=reduced.RootElement.GetProperty("query");
                            Is(!q.GetProperty("filters").TryGetProperty("misc_filters",out _)&&
                                q.GetProperty("stats").GetRawText()==full.RootElement.GetProperty("query").GetProperty("stats").GetRawText(),
                                name+" optional restrictions independent of modifier terms");
                        }finally{foreach(var f in misc)f.Checked=false;}
                    }
                    await ComplexityChecks(filters);
                    Console.WriteLine($"{name} · 7 → 5 native terms, five original ranges retained.");
                }
                if(!totals)return;
                Is(renderer.Caption.Contains("Use ")&&renderer.Caption.Contains("gear minimum"),name+" offers totals");
                var fracture=All().OfType<FracturedFilter>().Single();
                fracture.Checked=true;
                var initial=await Payload(item,filters);
                var initialStats=Rows().Select(f=>(f.Checked,f.Min,f.Max)).ToArray();
                await renderer.Click();
                Is(renderer.Caption.Contains("Undo"),name+" applied");
                Is(fracture.Checked==true,name+" manual restriction survives applying Facet");
                void CheckPayload(string payload){
                    using var doc=JsonDocument.Parse(payload);
                    var q=doc.RootElement.GetProperty("query");
                    Is(q.GetProperty("type").GetString()==brief.Basis!.Base,name+" same base");
                    var selected=q.GetProperty("stats").EnumerateArray().SelectMany(g=>g.GetProperty("filters").EnumerateArray()).ToArray();
                    Is(selected.Length==brief.Focus.Length&&brief.Focus.All(cue=>selected.Any(row=>
                        row.GetProperty("id").GetString()==cue.StatId&&row.GetProperty("value").GetProperty("min").GetDouble()==cue.Minimum)),
                        name+" exact suggested terms");
                    var props=q.GetProperty("filters").GetProperty("equipment_filters").GetProperty("filters");
                    Is(brief.Totals!.All(p=>props.GetProperty(p.Property).GetProperty("min").GetDouble()==p.Minimum),
                        name+" totals reach Sidekick serializer");
                }
                CheckPayload(await Payload(item,filters));
                await renderer.Click();
                Is((await Payload(item,filters))==initial&&Rows().Select(f=>(f.Checked,f.Min,f.Max)).SequenceEqual(initialStats),
                    name+" Undo restores full request");
                fracture.Checked=null;
                if(name=="shield"){
                    var ar=All().OfType<ArmourFilter>().Single();
                    var es=All().OfType<EnergyShieldFilter>().Single();
                    Is(ar.Value==555&&ar.OriginalValue==490&&es.Value==165&&es.OriginalValue==146,"Shield current versus projected at 20%");
                    ar.Min=401;ar.Max=525;ar.Checked=true;
                    es.Min=120;es.Max=159;es.Checked=false;
                    await renderer.Click();
                    Is(ar is {Checked:true,Min:401,Max:525}&&es is {Checked:true,Min:131,Max:null},"Apply respects enabled totals");
                    await renderer.Click();
                    Is(ar is {Checked:true,Min:401,Max:525}&&es is {Checked:false,Min:120,Max:159},"Undo restores inactive ranges");
                }
                var quick=await Build(item);
                bool ok=SmartSearch.Prepare(item,quick,brief,out _,out var plan);
                Is(ok&&plan!=null,name+" quick comparison");
                plan!.Toggle();
                CheckPayload(await Payload(item,quick));
            });
            if(totals){
                await ManualEditor(services,item,brief,name);
                using var rendered=new FilterRenderer(services);
                await rendered.Dispatcher.InvokeAsync(async()=>{
                    await rendered.Attach(item,Task.FromResult(brief));
                    Is(rendered.Caption.Contains("gear minimum"),name+" gear button inside full editor");
                    if(local)Is(rendered.Fields.OfType<StatFilter>().Count(f=>Ids(f) is "explicit.stat_3484657501" or "explicit.stat_4052037485")==2,
                        name+" both defence rows inside full editor");
                    if(name=="shield")Is(rendered.Shown("490 → 555 (20%)")&&rendered.Shown("146 → 165 (20%)"),"Both projected values labelled");
                    await rendered.Click();
                    Is(rendered.Caption.Contains("Undo"),name+" editor applies the comparison");
                    await rendered.Click();
                    Is(rendered.Fields.Where(f=>f is StatFilter or PseudoFilter).All(f=>!f.Checked),name+" full editor undo");
                });
            }
        }
        await FamilyChecks(services,seen,Build,Payload);
        await ReducedChecks(services,Build,Payload);
        await GuardChecks(services,samples);
        await CheckMapBook(services);
        Console.WriteLine($"Paired comparison checks passed: {passes}.");
    }
    static async Task ComplexityChecks(List<TradeFilter> fields)
    {
        var registry=new ServiceCollection();
        var stub=new RejectionStub();
        TradeFailure.Register(registry);
        registry.AddHttpClient(TradeApiHandler.ClientName).ConfigurePrimaryHttpMessageHandler(()=>stub);
        using var scope=registry.BuildServiceProvider();
        using var client=scope.GetRequiredService<IHttpClientFactory>().CreateClient(TradeApiHandler.ClientName);
        foreach(var (code,reason,complex,login) in new[]{
            (400,"Query is too complex. Please reduce the amount of filters used.\nLogging in will increase this limit.",true,true),
            (400,"Query is too complex. Please reduce the amount of filters used.",true,false),
            (400,"Unknown stat provided: explicit.stat_123456",false,false),
            (400,"Incorrect filter",false,false),(401,"Unauthorized",false,false),(429,"Rate limit",false,false)}){
            using var failure=new TradeFailure();
            stub.Code=(HttpStatusCode)code;
            stub.Body=JsonSerializer.Serialize(new{error=new{code=2,message=reason}});
            using var response=await client.PostAsync("https://offline.invalid/api/trade2/search/Offline",null);
            var message=failure.Describe(null,fields);
            Is(failure.Status==stub.Code&&failure.TooComplex==complex&&failure.LoginHelps==login&&!message.Contains("Sign in below")&&
                message.Contains("total defences")==complex&&await response.Content.ReadAsStringAsync()==stub.Body,
                "Specific complexity advice and unchanged response "+code);
        }
    }
    static async Task GuardChecks(IServiceProvider services,Dictionary<string,RingCase> samples)
    {
        const string league="Offline";
        const string text="Item Class: Stackable Currency\r\nRarity: Currency\r\nOmen of Gambling\r\n--------\r\nStack Size: 1/10";
        var item=await PairedItems.Parse(services,text);
        var now=DateTimeOffset.UtcNow;
        var brief=samples["gloves"].Summary with {Name="Omen of Gambling",Caution=null,ExchangeEx=null,Market=new(league,now.ToUnixTimeSeconds(),[],false,true)};
        var feed=ExchangeFeed.For(item);
        var view=PriceReads.For(item,league);
        Is(ReferenceEquals(view,PriceReads.For(item,league)),"Same view for an item");
        string file=Path.Combine("Verification",Guid.NewGuid().ToString("N")+".fixture");
        File.WriteAllText(file,"Locked for a synthetic expiry check");
        try{
            using(var a=File.OpenRead(file))
            using(var b=File.OpenRead(file)){
                int calls=0;
                Task<List<NinjaCurrency>> Expiry(){
                    calls++;File.Delete(file);
                    throw new InvalidOperationException("Expected a sharing violation");
                }
                var failed=await view.Exchange(Expiry);
                Is(failed==null&&File.Exists(file)&&await view.Exchange(Expiry)==null&&calls==1,
                    "Windows cache lock is isolated, no automatic retry");
            }
            File.Delete(file);
            Is(!File.Exists(file),"Expiry succeeds when both readers close");
        }finally{if(File.Exists(file))File.Delete(file);}
        int histories=0;
        var complete=new TaskCompletionSource<List<ScoutHistory>>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<List<ScoutHistory>> Fetch(){histories++;return complete.Task;}
        var one=view.Scout(Fetch);
        var two=PriceReads.For(item,league).Scout(Fetch);
        Is(histories==1&&ReferenceEquals(one,two)&&!two.IsCompleted,"Two views share one Scout history");
        complete.SetResult([]);
        Is((await one) is {Count:0}&&(await two) is {Count:0},"No results is distinct from an unavailable source");
        Is(feed.Compare(brief,now,league).Card.Metrics.All(m=>m.Hint!="Checking…"),"Both pending states cleared");
        var recopy=await PairedItems.Parse(services,text);
        var fresh=PriceReads.For(recopy,league);
        Is(!ReferenceEquals(view,fresh)&&await fresh.Exchange(()=>Task.FromResult(new List<NinjaCurrency>())) is {Count:0},
            "New item can retry normally");
        Is(await fresh.Scout(()=>throw new HttpRequestException())==null,"Scout failure is isolated");
        var delayed=new TaskCompletionSource<List<ScoutHistory>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var old=PriceReads.For(recopy,"Earlier");
        var late=old.Scout(()=>delayed.Task);
        var next=PriceReads.For(recopy,league);
        var switched=ExchangeFeed.For(recopy);
        switched.Ninja(null);
        switched.Scout(new(8.70m,22,now));
        delayed.SetResult([]);
        await late;
        Is(!old.Current&&next.Current&&switched.Compare(brief,now,league).Card.Metrics[1].Value.Contains("8.7"),
            "A delayed result cannot replace the new league's quote");
        Is(!feed.Compare(brief,now,league).Card.Metrics[1].Value.Contains("8.7"),"Separate item feed");
        foreach(var source in new[]{"exchange","stash"}){
            int active=0,finished=0;
            bool overlap=false;
            async Task<List<int>> FetchOnce(){
                if(Interlocked.Increment(ref active)>1)overlap=true;
                try{await Task.Delay(2);return [1];}
                finally{Interlocked.Decrement(ref active);}
            }
            var pending=Enumerable.Range(0,12).Select(i=>PriceReads.Guard(league,source,
                i%2==0?["Ritual","Currency","Ritual"]:["Currency","Ritual"],FetchOnce,_=>Interlocked.Increment(ref finished)));
            await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(5));
            Is(finished==12&&!overlap,source+" overlapping cache categories serialized without deadlock");
        }
        await NativePricePanel(services,item,text);
    }

    static async Task NativePricePanel(IServiceProvider services,Item first,string copy)
    {
        // Exercise the compiled Razor lifecycle method with isolated, failing providers.
        var panel=new Sidekick.Modules.Items.PoeNinja.PoeNinjaResults{Item=first};
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic;
        var type=panel.GetType();
        void Set(string name,object value)=>type.GetProperty(name,flags)!.SetValue(panel,value);
        object Get(string name)=>type.GetProperty(name,flags)?.GetValue(panel)??type.GetField(name,flags)!.GetValue(panel)!;
        Task Update()=>(Task)type.GetMethod("OnParametersSetAsync",flags)!.Invoke(panel,null)!;
        int calls=0;
        var slow=new TaskCompletionSource<List<NinjaCurrency>>(TaskCreationOptions.RunContinuationsAsynchronously);
        Set("PriceServices",services);
        Set("NinjaExchangeProvider",Fake.For<INinjaExchangeProvider>((method,args)=>{
            if(method!="GetInfo")throw new InvalidOperationException(method);
            calls++;
            if(calls==1)throw new IOException("Locked test cache");
            if(calls==2)return slow.Task;
            return Task.FromResult(new List<NinjaCurrency>());
        }));
        Set("NinjaStashProvider",Fake.For<INinjaStashProvider>((_,_)=>throw new IOException("Locked stash")));
        Set("Item",await PairedItems.Parse(services,copy));
        await Update();await Update();
        Is(calls==1&&(bool)Get("Unavailable")&&!(bool)Get("Loading"),"Compiled Omen panel clears loading after IO exception");
        Set("Item",await PairedItems.Parse(services,copy));
        var old=Update();
        Is(!old.IsCompleted&&(bool)Get("Loading"),"Second manual Omen check starts a new lookup");
        Set("Item",await PairedItems.Parse(services,copy.Replace("Omen of Gambling","Regal Orb")));
        await Update();
        slow.SetException(new IOException("Previous item"));
        await old;
        Is(calls==3&&!(bool)Get("Unavailable")&&!(bool)Get("Loading")&&Get("Currencies") is List<NinjaCurrency>{Count:0},
            "Late failure cannot clear the new item or mark it unavailable");
        var robe=await PairedItems.Parse(services,"Item Class: Body Armours\r\nRarity: Unique\r\nThe Black Doubt\r\nHexer's Robe\r\n--------\r\nItem Level: 44");
        Is(robe.InvariantDefinition?.NinjaStashItems is {Count:>0},"Stash item routes to poe.ninja");
        Set("Item",robe);
        await Update();
        Is((bool)Get("Unavailable")&&!(bool)Get("Loading")&&Get("Stashes") is List<NinjaStash>{Count:0},
            "Stash failure leaves the panel usable");
        Console.WriteLine("Ritual cache checks passed. Exchange and stash failures isolated. Repeated Scout lookup shared.");
    }
}
