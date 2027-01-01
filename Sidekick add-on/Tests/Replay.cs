using FacetLink;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sidekick.Apis.Poe.Trade.Filters;
using Sidekick.Game.Parser;
using Sidekick.Game.Providers;
using Sidekick.Game.Providers.Languages;
using Microsoft.Extensions.Logging.Abstractions;
using Sidekick.Game.Parser.Properties;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Modules.Items.FacetLink;
using Sidekick.Apis.Poe.Trade;
using Sidekick.Apis.Poe.Trade.Models;
using Sidekick.Apis.Poe.Trade.Results;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Stats;
using Sidekick.Modules.Items.Trade;
using ResultRow=Sidekick.Apis.Poe.Trade.Results.TradeResult;
using TradeFilter=Sidekick.Game.Parser.Filters.Types.TradeFilter;

internal static partial class Check {
    // Let the publisher's actual serializer build the final request. This handler
    // never passes the message to a network transport, even on unexpected input.
    sealed class CaptureTradeRequest : HttpMessageHandler,IHttpClientFactory {
        internal string? Body;
        public HttpClient CreateClient(string name)=>new(this,disposeHandler:false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken cancel){
            if(message.Method!=HttpMethod.Post||message.Content==null||Body!=null)throw new Exception("Unexpected QA request");
            Body=await message.Content.ReadAsStringAsync(cancel);
            return new(System.Net.HttpStatusCode.OK){Content=new StringContent("""{"id":"offline","result":[],"total":0}""")};
        }
    }
    // Opt-in private replay. No IPC, windows, keyboard handlers or account data.
    static async Task Replay(IServiceProvider services){
        await InitializeParser(services);
        var leagues=services.GetRequiredService<LeagueProvider>();
        var current=typeof(LeagueProvider).GetProperty("Current")!;
        current.SetValue(leagues,new Sidekick.Game.Leagues.League{Id="Offline",Text="Offline",Game=Sidekick.Game.GameType.Poe2});
        using var capture=new CaptureTradeRequest();
        var api=new ItemTradeService(NullLogger<ItemTradeService>.Instance,services.GetRequiredService<ICurrentGameLanguage>(),capture,leagues);
        var input=JsonSerializer.Deserialize<Dictionary<string,RingCase>>(File.ReadAllText("Verification/Replay.json"))!;
        var output=new List<object>();
        var previews=new Dictionary<string,string>();
        var opts=new JsonSerializerOptions{DefaultIgnoreCondition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull};
        foreach(var (id,fixture) in input){
            Item subject;
            try{subject=await PairedItems.Parse(services,fixture.Text.ReplaceLineEndings("\r\n"));}
            catch(Sidekick.Common.Exceptions.UnparsableException)when(probe){
                output.Add(new{id,fixture.Summary.CanCompare,prepared=false,quick=false,error="parser"});
                continue;
            }
            var fields=await SmartSearch.Build(subject,services.GetRequiredService<PropertyParser>(),
                services.GetRequiredService<StatParser>(),services.GetRequiredService<PseudoParser>(),services.GetRequiredService<TradeFilterParser>(),
                services.GetRequiredService<Sidekick.Common.Settings.ISettingsService>());
            async Task<string> Request(Item? source=null,List<TradeFilter>? selected=null){
                capture.Body=null;
                await api.Search(source??subject,selected??fields);
                return capture.Body??throw new Exception("No request from the Sidekick trade client");
            }
            var brief=fixture.Summary;
            var before=await Request();
            var prepared=SmartSearch.Prepare(subject,fields,brief,out var used,out var plan);
            string? request=null;
            object? offers=null;
            var properties=subject.Properties;
            var quick=prepared&&(plan is not {Count:1}||Spirit.Applies(subject)||properties.TotalDpsWithQuality>0||properties.Armour>0||properties.EvasionRating>0||properties.EnergyShield>0);
            if(prepared){
                plan?.Toggle();
                request=await Request();
                if(!probe)offers=await ReplayOffers(subject,used,fields,id,quick,services,fixture,request,Request);
                plan?.Toggle();
                if(before!=await Request())throw new Exception("Undo failed "+id);
            }
            if(probe){
                object? unresolved=null;
                if(!prepared)unresolved=new{tradeType=subject.TradeItem?.Type,subject.Definition.SupportsTrade,
                    subject.Properties.Unidentified,used.Basis,used.Totals,statPlan=plan?.Count,
                    stats=subject.Stats.Select(x=>new{x.Text,x.HasTradeSupport,category=x.Category.ToString(),x.Values,
                        fuzzy=x.Definitions.Any(d=>d.MatchedFuzzily),ids=x.Definitions.SelectMany(d=>d.TradeIds??[]).Distinct()})};
                object? relic=null;
                if(subject.ItemClass?.Type==Sidekick.Game.ItemClasses.ItemClass.SanctumRelic){
                    StatPlan.OpenEditor(subject,fields);
                    var rows=StatPlan.Flatten(fields).OfType<StatFilter>().ToArray();
                    var reduced=rows.Where(f=>f.Stat.Definitions.Any(d=>Reduction.Is(d.Text))).ToArray();
                    if(reduced is [var first]){
                        first.Checked=true;
                        var manual=await Request();
                        var editorPlan=StatPlan.Create(subject,fields,brief);
                        editorPlan?.Toggle();
                        var suggestion=editorPlan==null?null:await Request();
                        editorPlan?.Toggle();
                        if(manual!=await Request())throw new Exception("Relic undo failed "+id);
                        relic=new{manual,suggestion};
                    }
                }
                output.Add(new{id,brief.CanCompare,prepared,quick,subject.Type,used.Focus,request,unresolved,relic});
                continue;
            }
            var editor=await ManualEditor(services,subject,brief,id);
            previews.Add(id,await Html(services,brief,subject));
            output.Add(new{id,brief.Name,brief.Title,brief.Reason,brief.Metrics,brief.CanCompare,prepared,quick,used.Focus,used.Totals,subject.Type,editor,
                properties.Corrupted,properties.Fractured,properties.Desecrated,properties.RunicWard,
                Native=subject.Stats.Select(x=>new{x.Text,category=x.Category.ToString(),ids=x.Definitions.SelectMany(d=>d.TradeIds??[]).Distinct(),x.Values}),
                Pseudo=subject.PseudoStats,request,offers});
        }
        File.WriteAllText("Verification/Replay-result.json",JsonSerializer.Serialize(output,opts));
        if(!probe)File.WriteAllText("Verification/Replay-cards.json",JsonSerializer.Serialize(previews,opts));
        Console.WriteLine($"Checked {output.Count} items in the native Sidekick parser.");
    }
    // Controlled fixtures test the estimator, not market value. Preserve the
    // parser's merged native lines, item state, quality and calculated totals.
    record CaseChange(string Find,string Replace,bool Expect);
    static async Task<object> ReplayOffers(Item subject,Brief used,List<TradeFilter> fields,string id,bool quick,
        IServiceProvider services,RingCase fixture,string request,Func<Item,List<TradeFilter>,Task<string>> serialize){
        var p=subject.Properties;
        var now=DateTimeOffset.UtcNow;
        List<ApiItemModifier> Mods(params StatCategory[] categories)=>subject.Stats.Where(s=>categories.Contains(s.Category))
            .Select(s=>new ApiItemModifier{Description=s.Text,Flags=new(){
                Fractured=s.Category==StatCategory.Fractured,Crafted=s.Category==StatCategory.Crafted,Desecrated=s.Category==StatCategory.Desecrated}}).ToList();
        var rows=Enumerable.Range(1,8).Select(n=>new ResultRow{
            Id="offline-"+n,Listing=new(){Account=new(){Name="fixture-"+n},Indexed=now-TimeSpan.FromHours(n),
                Price=new(){Currency="exalted",Amount=n<=2?9:n<=6?10:11,Type="~b/o"}},
            Item=new(){Id="offline-"+n,Name=subject.Name,Identified=true,Rarity=p.Rarity,BaseType=used.Basis!.Base,
              TypeLine=used.Basis!.Base,Corrupted=p.Corrupted,Fractured=p.Fractured,ItemLevel=p.ItemLevel,
              Properties=[new(){Name="Quality",Type=6,Values=[[JsonSerializer.SerializeToElement("+"+p.Quality+"%"),JsonSerializer.SerializeToElement(1)]]}],
              ExplicitMods=Mods(StatCategory.Explicit,StatCategory.Fractured,StatCategory.Crafted,StatCategory.Desecrated),
              ImplicitMods=Mods(StatCategory.Implicit),RuneMods=Mods(StatCategory.Rune),
              Sockets=Enumerable.Range(0,p.Sockets?.Count??0).Select(_=>new ApiItemSocket()).ToList(),
              Extended=new(){ArmourAtMax=p.ArmourWithQuality,EvasionAtMax=p.EvasionRatingWithQuality,EnergyShieldAtMax=p.EnergyShieldWithQuality,
                  DamagePerSecondAtMax=p.TotalDpsWithQuality,PhysicalDpsAtMax=p.PhysicalDpsWithQuality,ElementalDpsAtMax=p.ElementalDps}
            }}).ToList();
        if(p.RunicWard>0)foreach(var x in rows)x.Item.Properties!.Add(new(){Name="Runic Ward",Values=[[JsonSerializer.SerializeToElement(p.RunicWard.ToString())]]});
        var service=new TradeService(Fake.For<IItemTradeService>((op,_)=>op switch{
            "Search"=>Task.FromResult(new TradeSearchResult{Id="offline",Result=rows.Select(x=>x.Id).ToList(),Total=rows.Count}),
            "GetResults"=>Task.FromResult(rows),_=>throw new Exception("Unexpected trade call")
        }));
        await service.SearchItems(subject,fields);
        AskCard View()=>AskEvidence.Read(subject,used,service,now)??throw new Exception("No appraisal for "+used.Name);
        var exact=View();
        string? quickState=null;
        if(quick){
            var inbox=new FacetInbox(message=>{
                if(message.Action==CardAction.Price){
                    if(quickState!=null||message.Update is not {Valid:true} reply||reply.State!=exact.Quick(1).State||
                       reply.Amount!=exact.Quick(1).Amount||reply.Grade!=exact.Quick(1).Grade)throw new Exception("Card mismatch "+id);
                    quickState=reply.State.ToString();
                }
                return Task.FromResult(fixture.Summary);
            });
            int calls=0;
            async Task<TradeSearchResult> Capture(object?[] args){
                string actual=await serialize((Item)args[0]!, (List<TradeFilter>)args[1]!);
                if(actual!=request)throw new Exception("Different request on quick card "+id);
                return new TradeSearchResult{Id="offline",Result=rows.Select(x=>x.Id).ToList(),Total=rows.Count};
            }
            qaTrade=(op,args)=>op switch{
                "Search" when ++calls==1=>Capture(args!),
                "GetResults" when ++calls==2=>Task.FromResult(rows),
                _=>throw new Exception("Unexpected trade call")
            };
            try{
                var price=new QuickPricing(services.GetRequiredService<IServiceScopeFactory>(),inbox);
                var job=inbox.Submit(CardAction.Quick,71,fixture.Text)??throw new Exception("Invalid copy "+id);
                await price.Run(job);await price.Run(job);
                if(calls!=2||quickState==null)throw new Exception($"Quick request failed on {id}, {calls} calls, state {quickState}.");
            }finally{qaTrade=null;}
        }
        var alternatives=new List<object>();
        const string changes="Verification/Changes.json";
        if(File.Exists(changes)&&JsonSerializer.Deserialize<Dictionary<string,CaseChange[]>>(File.ReadAllText(changes))!.TryGetValue(id,out var trials)){
            foreach(var test in trials){
                var hits=rows.SelectMany(x=>x.Item.ExplicitMods!.Concat(x.Item.ImplicitMods!).Concat(x.Item.RuneMods!)).Where(x=>x.Description==test.Find).ToArray();
                if(hits.Length!=rows.Count)throw new Exception("Fixture modifier not found "+test.Find);
                foreach(var mod in hits)mod.Description=test.Replace;
                var substitute=View();
                foreach(var mod in hits)mod.Description=test.Find;
                string? five=null;
                bool? four=null;
                if(!test.Expect){
                    // First page sorted by price. Can three cheap but wrong rolls
                    // spoil a group of five, or can a fourth prop up a thin sample?
                    for(int i=0;i<3;i++){hits[i].Description=test.Replace;rows[i].Listing.Price!.Amount=1;}
                    var qualified=View();
                    five=qualified.Suggested?qualified.Price.Value:"withheld";
                    hits[3].Description=test.Replace;
                    for(int i=0;i<3;i++)rows[i].Listing.Price!.Amount=i<2?9:10;
                    four=View().Suggested;
                    foreach(var mod in hits)mod.Description=test.Find;
                }
                alternatives.Add(new {test.Find,test.Replace,test.Expect,substitute.Suggested,substitute.Note,five,four});
            }
        }
        bool? missingWard=null,differentQuality=null;
        if(p.RunicWard>0||p.Corrupted&&p.Quality>0){
            var original=rows.Select(x=>x.Item.Properties).ToArray();
            if(p.RunicWard>0){
                foreach(var x in rows)x.Item.Properties=x.Item.Properties!.Where(m=>m.Name!="Runic Ward").ToList();
                missingWard=View().Suggested;
            }else{
                foreach(var x in rows)x.Item.Properties=x.Item.Properties!.Where(m=>m.Name!="Quality").ToList();
                differentQuality=View().Suggested;
            }
            for(int i=0;i<rows.Count;i++)rows[i].Item.Properties=original[i];
        }
        foreach(var x in rows)x.Listing.Account!.Name="repeated";
        if(View().Suggested)throw new Exception("Repeated seller "+id);
        for(int i=0;i<rows.Count;i++){
            rows[i].Listing.Account!.Name="fixture-"+(i+1);
            rows[i].Listing.Indexed=now-TimeSpan.FromDays(10);
        }
        if(View().Suggested)throw new Exception("Stale offers "+id);
        for(int i=0;i<rows.Count;i++){
            rows[i].Listing.Indexed=now-TimeSpan.FromHours(i+1);
            rows[i].Listing.Price!.Currency=i<4?"chaos":"exalted";
        }
        if(View().Suggested)throw new Exception("No currency consensus "+id);
        foreach(var x in rows)x.Listing.Price!.Currency="exalted";
        foreach(var x in rows.Take(4)){x.Item.ExplicitMods=[];x.Listing.Price!.Amount=1;}
        var mixed=View();
        if(mixed.Suggested)throw new Exception("Four matching sellers must not turn into a suggested price.");
        foreach(var x in rows.Take(4)){
            x.Item.ExplicitMods=Mods(StatCategory.Explicit,StatCategory.Fractured,StatCategory.Crafted,StatCategory.Desecrated);
            x.Listing.Price!.Amount=10;
        }
        foreach(var x in rows)x.Item.Corrupted=!p.Corrupted;
        if(View().Suggested)throw new Exception("Wrong corruption state "+used.Name);
        foreach(var x in rows){x.Item.Corrupted=p.Corrupted;x.Item.ExplicitMods=[];x.Item.ImplicitMods=[];}
        if(View().Suggested)throw new Exception("Unrelated items priced "+used.Name);
        return new{exact.Suggested,exact.Note,exact.Price.Value,confidence=exact.Confidence.Value,quickState,alternatives,
            missingWard,differentQuality,mixed=mixed.Price.Value};
    }
}
