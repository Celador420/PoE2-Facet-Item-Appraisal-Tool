using System.Net;
using System.Text.Json;
using FacetLink;
using Microsoft.Extensions.DependencyInjection;
using Sidekick.Apis.Poe.Trade.Clients;
using Sidekick.Apis.Poe.Trade.Results;
using Sidekick.Game.Parser;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Modules.Items.FacetLink;
using Sidekick.Modules.Items.Trade;

internal static partial class Check
{
    // An in-process terminal handler exercises the named client, inspection
    // order, exception handling and actual rendered retry button without HTTP.
    sealed class RejectionStub : HttpMessageHandler
    {
        internal HttpStatusCode Code = HttpStatusCode.BadRequest;
        internal string Body = """{"error":{"code":2,"message":"Unknown stat provided: explicit.stat_2262081212"}}""";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(new HttpResponseMessage(Code) { Content = new StringContent(Body) });
    }
    static async Task CheckRecovery(IServiceProvider services, Brief brief)
    {
        var clientServices = new ServiceCollection();
        var terminal = new RejectionStub();
        TradeFailure.Register(clientServices);
        clientServices.AddHttpClient(TradeApiHandler.ClientName).ConfigurePrimaryHttpMessageHandler(() => terminal);
        using var provider = clientServices.BuildServiceProvider();
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(TradeApiHandler.ClientName);
        async Task Fail()
        {
            using var response = await client.PostAsync("https://offline.invalid/api/trade2/search/Offline", null);
            if (await response.Content.ReadAsStringAsync() != terminal.Body) throw new Exception("Error body changed");
        }
        Is(TradeFailure.Parse("""{"error":{"message":"Unknown stat provided: explicit.stat_175767143"}}""") == "explicit.stat_175767143"
            && TradeFailure.Parse("invalid")==null && TradeFailure.Parse("""{"error":{"message":"Unknown stat provided: <b>bad</b>"}}""")==null,
            "Strict unknown stat extraction");
        using (var limit = new TradeFailure())
        {
            terminal.Code = HttpStatusCode.TooManyRequests;
            await Fail();
            Is(limit.UnknownId==null && limit.Describe(null).Contains("limit"), "Rate limit never removes a filter");
            terminal.Code = HttpStatusCode.BadRequest;
            using (var nested = new TradeFailure())
            {
                await Fail();
                Is(nested.UnknownId=="explicit.stat_2262081212" && limit.UnknownId==null,"Independent request state");
            }
        }
        var copy = """
            Item Class: Amulets
            Rarity: Unique
            Igniferis
            Crimson Amulet
            --------
            Item Level: 71
            --------
            Grants Skill: Level 15 Warmth
            --------
            2.5(2-4) Life Regeneration per second
            --------
            +10(10-20)% to Fire Resistance
            28(20-30)% increased Mana Regeneration Rate
            25% increased Light Radius
            Life Recovery from Regeneration is not applied
            Every 4 seconds, Recover 4 Life for every 0.5 Life Recovery per second from Regeneration
            """;
        var parser=services.GetRequiredService<ItemParser>();
        var item=parser.ParseItem(copy.ReplaceLineEndings("\r\n"));
        var trade=services.GetRequiredService<TradeService>();
        var old=qaTrade;
        int calls=0;
        async Task<TradeSearchResult> Search()
        {
            if (++calls==1) { await Fail(); throw new InvalidOperationException("Simulated rejection"); }
            return new TradeSearchResult{Id="recovery",Result=[],Total=0};
        }
        qaTrade=(op,args)=>op=="Search"?Search():throw new Exception("Unexpected API "+op);
        try
        {
            using var renderer=new FilterRenderer(services);
            await renderer.Dispatcher.InvokeAsync(async ()=>{
                await renderer.Attach(item,Task.FromResult(brief with {Focus=[],Basis=null}));
                var rows=renderer.Fields.OfType<StatFilter>().ToArray();
                var fire=rows.Single(x=>x.Text.Contains("Fire Resistance"));
                var effect=rows.Single(x=>x.Text.Contains("Every 4 seconds"));
                fire.Checked=effect.Checked=true;
                fire.Min=9;
                var model=new Query();
                effect.PrepareTradeRequest(model,item);
                Is(model.Stats.SelectMany(g=>g.Filters).Single().Id=="explicit.stat_2262081212","Updated Igniferis mapping");
                await renderer.Press("ButtonPrimary");
                Is(calls==1&&effect.Checked&&trade.Rejected?.Field==effect&&trade.ResultError!.Contains("Every 4 seconds"),
                    "Error identifies the stat and never retries on its own: "+trade.ResultError);
                Is(!trade.Rejected!.Remove(parser.ParseItem(copy.ReplaceLineEndings("\r\n")),rows.Cast<TradeFilter>().ToList())&&effect.Checked,
                    "No removal after item change");
                await renderer.Retry();
                Is(calls==2&&!effect.Checked&&fire.Checked&&fire.Min==9&&trade.Rejected==null&&trade.ResultError==null&&
                    trade.ItemTradeResult?.Id=="recovery","One explicit retry retains other terms");
            });
        }
        finally { qaTrade=old; trade.Clear(); }
        Console.WriteLine("PASS rejected filter · typed error, current mapping, preserved edits, one explicit retry");
    }

    static async Task CheckRitual(IServiceProvider services,Brief sample)
    {
        var omen=sample with { Name="Omen of Greater Exaltation", Caution=null,CatalogueNotice=null,ExchangeEx=4.89m,Units=1 };
        var id=Guid.NewGuid();
        var one=Reward.Read(id,omen,null,"166","")!;
        Is(Reward.Show(one.Rate)=="2.95"&&one.Total==4.89m,"Omen per 100 Tribute");
        var manual=Reward.Read(Guid.NewGuid(),omen with {ExchangeEx=null,Units=3},null,"1000","46.46")!;
        Is(manual.Rate==4.646m&&manual.Units==3&&manual.Source=="Manual","Use total once for a stack");
        Is(Reward.Read(id,omen,null,"0","")==null&&Reward.Read(id,omen,null,"1.4","")==null&&
            Reward.Read(id,omen,null,"4","-9")==null&&Reward.Read(id,omen,null,"4","1,250")==null&&
            Reward.Read(id,omen with {Caution="unverified"},null,"4","")==null,"No invalid tribute or unsafe estimate");
        var noPrice=omen with {ExchangeEx=null};
        Is(Reward.Estimate(noPrice,"12 Div").Ex==null&&Reward.Estimate(noPrice,"2–7 Ex").Ex==null&&
            Reward.Estimate(noPrice,"15 Ex").Ex==15,"Only a single Ex suggestion");
        var list=new RitualList();
        list.Read(0,one);
        Is(list.Read(1,manual).First()==manual&&list.Read(2,one with {Cost=10}) is [{Cost:10},_],"Sort and update in place");
        Is(list.Read(3,remove:id).Single()==manual&&list.Read(1_200_001).Length==0&&list.Read(1_200_002,one).Length==1&&
            list.Read(1_200_003,clear:true).Length==0,"Remove, expire and clear comparisons");
        using(var pane=new ClickRenderer(services)){
            await pane.Dispatcher.InvokeAsync(async ()=>{
                await pane.OpenRitual(omen);
                await pane.Field(0,"166");
                if(!pane.Caption.Contains("2.95"))throw new Exception("Ritual input did not update "+pane.Caption);
                await pane.Click();
                if(RitualList.Session.Read(Environment.TickCount64) is not [{Cost:166, Total:4.89m}])
                    throw new Exception("Compare did not save the reward");
            });
        }
        using(var second=new ClickRenderer(services)){
            await second.Dispatcher.InvokeAsync(async ()=>{
                await second.OpenRitual(noPrice with {Name="Igniferis"});
                await second.Field(0,"1090");
                await second.Field(1,"10.9");
                if(!second.Caption.Contains("Omen of Greater Exaltation")||!second.Caption.Contains("1"))
                    throw new Exception("Lost the first reward while checking another");
            });
        }
        RitualList.Session.Read(Environment.TickCount64,clear:true);
        var render=await Html(services,omen);
        Is(render.Contains("Ritual")&&render.Contains("4.89")&&render.Contains("100 Tribute"),"Ritual inputs render");
        Console.WriteLine("PASS Ritual · whole stacks, comparison order, expiry, no missing-price inference");
    }
}
