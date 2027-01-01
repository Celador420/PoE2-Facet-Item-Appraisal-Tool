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

using Sidekick.Game.Parser.Properties.Definitions;
using Sidekick.Apis.Poe2Scout.History.Models;
using Sidekick.Game.Scout;

internal static partial class Check {
    static void ExchangeCases(){
        var now=DateTimeOffset.UtcNow;
        const string league="Test season";
        var feed=new ExchangeFeed();
        var market=new ExchangeInfo(league,now.AddMinutes(-80).ToUnixTimeSeconds(),[],false,true);
        Reading blank=new("","—","");
        var original=new Brief("Support","","Lineage support","","gold","",[blank,blank,blank,blank],[],null,Market:market);
        var forge=original with {Name="Auric Gold",Reason="poe.ninja estimate",Title="Worth checking",
            Metrics=[new("Unit estimate","1.9 Div","poe.ninja"),new("Stack","1","Forgemarks"),
                new("Price confidence","Low","Reference only"),new("Stack estimate","≈665 Ex","Before gold")],
            Market=market with {Lineage=false,Hour=0,ForgeUnit=665m}};
        var forgeFeed=new ExchangeFeed();
        forgeFeed.BeginScout();
        var forgeShown=forgeFeed.Compare(forge,now,league).Card;
        if(forgeShown.Metrics[0].Value!="1.9 Div"||forgeShown.ExchangeEx!=null||Reward.Estimate(forgeShown,null).Ex!=null)
            throw new InvalidDataException("Pending market feed hid an exact reference or promoted it to a trade.");
        forgeFeed.Scout(null);
        if(forgeFeed.Compare(forge,now,league).Card.Metrics[3].Value!="≈665 Ex"||
            forgeFeed.Compare(forge,now,"Other").Card.Metrics[3].Value!="—")
            throw new InvalidDataException("Lost reference or reused across leagues.");
        forgeFeed.Scout(new(80,18,now));
        var different=forgeFeed.Compare(forge,now,league).Card;
        if(different.ExchangeEx!=null||different.Metrics[0].Value!="665 Ex"||different.Metrics[1].Value!="80 Ex"||
           different.Metrics[3].Value!="Check orders")throw new InvalidDataException("Combined conflicting public references.");
        var card=feed.Compare(original,now,league).Card;
        Is(card.ExchangeEx==null&&card.Metrics[2].Value=="None","No rate on an empty feed");
        feed.Ninja(new(.95m,0,now.AddMinutes(-12)));
        card=feed.Compare(original,now,league).Card;
        Is(card.Metrics[0].Value=="0.95 Ex"&&card.Metrics[0].Hint.Contains("Volume 0")&&
            card.Metrics[2].Value=="None"&&card.Metrics[3].Value=="Check orders"&&Reward.Estimate(card,null).Ex==null,"Zero-volume source stays a reference");
        feed.Ninja(new(.96m,0,now.AddMinutes(-3)));
        feed.Scout(new(1m,2,now.AddMinutes(-90)));
        card=feed.Compare(original,now,league).Card;
        Is(card.Metrics[3].Value=="≈1 Ex"&&card.Metrics[1].Hint=="2 listings · 1h ago"&&
            card.Metrics[2].Value=="Low"&&card.ExchangeEx==null,"Two thin observations cannot fill Ritual");
        var clash=original with {Market=market with {Lineage=false,Conflict=true,Rates=[new("Chaos",215,.21,2.5),new("Ex",160,6.1,6.1)]}};
        foreach(var (n,s,quantity,gap) in new[]{(2.12m,12.9m,441,"6.08×"),(.89m,2.67m,587,"3×")}){
            feed.Ninja(new(n,1,now.AddMinutes(-3)));
            feed.Scout(new(s,quantity,now.AddMinutes(-22)));
            var shown=feed.Compare(clash,now,league);
            var c=shown.Card;
            Is(c.Metrics[0].Value==n+" Ex"&&c.Metrics[1].Value==s+" Ex"&&c.Metrics[0].Hint.StartsWith("Volume 1")&&
                c.Metrics[1].Hint.StartsWith(quantity+" listings")&&c.Reason.Contains(gap)&&
                shown.History!.Contains("Chaos market 2.5 Ex (215 traded)")&&shown.History.Contains("Ex market 6.1 Ex (160 traded)")&&
                c.Metrics[3].Value=="Check orders"&&Reward.Estimate(c,null).Ex==null,"External disagreement and separate exchanges · "+gap);
            Is(feed.Compare(original with {ExchangeEx=n},now,league).Card.ExchangeEx==null,"External conflict excludes a single internal amount");
            Is(Reward.Read(Guid.NewGuid(),c,null,"166","11")?.Source=="Manual","Explicit manual amount remains available");
        }
        feed.Scout(new(.93m,20,now.AddMinutes(-15)));
        var priced=original with {ExchangeEx=.91m};
        Is(Reward.Estimate(feed.Compare(priced,now,league).Card,null).Ex==.91m,"Consistent references preserve eligible hourly evidence");
        Is(feed.Compare(priced,now,"Different").Card.ExchangeEx==null,"No cross-league price");
        Is(feed.Compare(clash,now,league).Card.ExchangeEx==null,"Provider agreement cannot bypass a pair dispute");
        feed.Ninja(new(1m,350,now.AddHours(-17)));
        card=feed.Compare(original,now,league).Card;
        Is(card.Metrics[0].Hint.Contains("stale")&&card.Metrics[3].Value=="Check orders","Stale references isolated");
        var id=feed.BeginScout();
        Is(feed.Compare(priced,now,league).Card.ExchangeEx==null,"Pending history holds the suggested amount");
        List<ScoutHistoryLog> logs=[new(){Price=99,Quantity=57,Time=now.AddHours(-10)},new(){Price=2,Quantity=19,Time=now}];
        Is(ExchangeFeed.Latest(logs) is {Price:2,Quantity:19}&&ExchangeFeed.Latest(logs.AsEnumerable().Reverse().ToList())?.Price==2&&
            ExchangeFeed.Latest([])==null,"Current price and count are from the same observation in either order");
        feed.Ninja(new(.003m,1,now));
        feed.Scout(new(.0031m,2,now));
        Is(ExchangeFeed.Price(.0031m)=="<0.01"&&ExchangeFeed.Price(.005m)=="0.01"&&
            feed.Compare(original,now,league).Card.Metrics[3].Value=="<0.01 Ex","Small fractions remain visible");
    }

    static async Task ManualQueries(IServiceProvider services){
        var leagues=services.GetRequiredService<LeagueProvider>();
        var current=typeof(LeagueProvider).GetProperty("Current")!;
        current.SetValue(leagues,new Sidekick.Game.Leagues.League{Id="Offline",Text="Offline",Game=Sidekick.Game.GameType.Poe2});
        using var capture=new CaptureTradeRequest();
        var api=new ItemTradeService(NullLogger<ItemTradeService>.Instance,services.GetRequiredService<ICurrentGameLanguage>(),capture,leagues);
        async Task<(Item,List<TradeFilter>)> Editor(string text){
            var item=services.GetRequiredService<ItemParser>().ParseItem(text.ReplaceLineEndings("\r\n"));
            var fields=await SmartSearch.Build(item,services.GetRequiredService<PropertyParser>(),services.GetRequiredService<StatParser>(),
                services.GetRequiredService<PseudoParser>(),services.GetRequiredService<TradeFilterParser>(),
                services.GetRequiredService<Sidekick.Common.Settings.ISettingsService>());
            StatPlan.OpenEditor(item,fields);
            Is(!StatPlan.Flatten(fields).Any(f=>f is StatFilter or PseudoFilter&&f.Checked),"Editor opens with unchecked stats");
            return(item,fields);
        }
        async Task<string> Request(Item item,List<TradeFilter> fields){
            capture.Body=null;await api.Search(item,fields);
            return capture.Body??throw new Exception("Missing outbound query");
        }
        var (urn,controls)=await Editor("""
Item Class: Relics
Rarity: Magic
Reinforced Urn Relic of Overflowing
--------
Item Level: 63
--------
21% increased Armour, Evasion and Energy Shield
Fountains have 9% chance to grant double Sacred Water
--------
Place this item on the Relic Altar at the start of the Trial of the Sekhemas
""");
        var rows=StatPlan.Flatten(controls).OfType<StatFilter>().ToArray();
        Is(rows.Length==2&&rows.All(x=>x.Stat.Category==StatCategory.Sanctum),"Both Urn controls are Sanctum filters");
        for(int mask=0;mask<4;mask++){
            for(int k=0;k<2;k++){rows[k].Checked=(mask&(1<<k))!=0;rows[k].Min=1;}
            var body=await Request(urn,controls);
            Is(body.Contains("Urn Relic")&&body.Contains("sanctum.stat_1016362888")==((mask&1)!=0)&&
               body.Contains("sanctum.stat_2363402715")==((mask&2)!=0)&&!body.Contains("explicit.stat_3523867985"),
               "Actual manual Urn request mask "+mask+" · "+body);
        }
        var (gloves,fields)=await Editor("""
Item Class: Gloves
Rarity: Rare
Iron Guard
Polished Bracers
--------
Evasion Rating: 340 (augmented)
--------
Requires: Level 80, 101 Dex
--------
Item Level: 82
--------
+170 to Evasion Rating
+218 to Accuracy Rating
Adds 1 to 41 Lightning Damage to Attacks
16% increased Attack Speed
+41% to Cold Resistance
+2 to Level of all Melee Skills
""");
        var sameDefence=new Stat(StatCategory.Explicit,"21% increased Armour, Evasion and Energy Shield"){
            Values=[21],Definitions=[new(){Text="#% increased Armour, Evasion and Energy Shield",
                TradeIds=["explicit.stat_3523867985","sanctum.stat_1016362888"]}]};
        var original=new StatFilter(sameDefence,gloves.Game){Checked=true};
        List<TradeFilter> check=[original];
        StatPlan.ResolveClassStats(gloves,check);
        var ordinary=await Request(gloves,check);
        Is(check[0]==original&&ordinary.Contains("explicit.stat_3523867985")&&!ordinary.Contains("sanctum.stat_"),"Normal gear retains the same-named explicit defence ID");
        sameDefence.Definitions[0].TradeIds!.Add("sanctum.stat_99999");
        StatPlan.ResolveClassStats(urn,check);
        Is(check[0]==original,"Ambiguous relic rows are not guessed");
        var reply=new Brief("Iron Guard","","","","","",[],[
            new("+2 to Level of all Melee Skills","Min 2","explicit.stat_9187492",2,null),
            new("16% increased Attack Speed","Min 15","explicit.stat_681332047",15,null),
            new("+41% to Cold Resistance","Min 35","explicit.stat_4220027924",35,null)],null,
            Basis:new("Polished Bracers","Rare",6,false,false,null,[]),
            Gear:new("","",[],new("","",true)));
        var start=await Request(gloves,fields);
        var plan=StatPlan.Create(gloves,fields,reply);
        Is(plan is {AcrossGloves:true,Applied:false}&&start.Contains("Polished Bracers"),"User opts in to the glove comparison");
        plan!.Toggle();
        var wider=await Request(gloves,fields);
        var query=JsonDocument.Parse(wider).RootElement.GetProperty("query");
        var terms=query.GetProperty("stats").EnumerateArray().SelectMany(g=>g.GetProperty("filters").EnumerateArray()).ToArray();
        Is(terms.Length==3&&reply.Focus.All(c=>terms.Any(t=>t.GetProperty("id").GetString()==c.StatId&&
            t.GetProperty("value").GetProperty("min").GetDouble()==c.Minimum))&&wider.Contains("armour.gloves")&&
            !wider.Contains("ilvl")&&!wider.Contains("Polished Bracers"),"Across glove bases, only skill 2, speed 15, resist 35 · "+wider);
        plan.Toggle();
        Is(await Request(gloves,fields)==start,"Undo restores the whole native query");
        Console.WriteLine("PASS serialized queries · four Urn masks, ordinary gear, broader gloves and Undo.");
    }
}
