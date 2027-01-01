using System.Text.Json;
using FacetLink;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sidekick.Apis.Poe.Trade;
using Sidekick.Apis.Poe.Trade.Models;
using Sidekick.Apis.Poe.Trade.Results;
using Sidekick.Game;
using Sidekick.Game.Enums;
using Sidekick.Game.Parser.Items;
using Sidekick.Modules.Items.FacetLink;
using Sidekick.Modules.Items.Trade;
using TradeRow=Sidekick.Apis.Poe.Trade.Results.TradeResult;

internal static partial class Check
{
    private sealed class BookClock(DateTimeOffset start):TimeProvider
    {
        public TimeSpan Elapsed;
        public override DateTimeOffset GetUtcNow()=>start+Elapsed;
        public override long GetTimestamp()=>Elapsed.Ticks;
        public override long TimestampFrequency=>TimeSpan.TicksPerSecond;
    }
    private static ApiItemLineContent PropertyLine(string name,string value,int display=0)=>
        new(){Name=name,DisplayMode=display,Values=[[JsonSerializer.SerializeToElement(value),JsonSerializer.SerializeToElement(1)]]};
    private static ApiItemModifier MapMod(string text)=>new(){Description=text};
    private static ApiItem TestStone()=>new(){
        Rarity=Rarity.Rare,Identified=true,BaseType="Waystone (Tier 15)",TypeLine="Waystone (Tier 15)",Corrupted=true,
        Properties=[PropertyLine("Revives Available","0"),PropertyLine("Monster Effectiveness","+16%"),
            PropertyLine("Item Rarity","+14%"),PropertyLine("Pack Size","+16%"),
            PropertyLine("Monster Rarity","+37%"),PropertyLine("Waystone Drop Chance","+80%")],
        ExplicitMods=[MapMod("Monsters have 215% increased Critical Hit Chance"),MapMod("Monsters have +21% Critical Damage Bonus"),
            MapMod("Monsters deal 17% of Damage as Extra Fire"),MapMod("Monsters Break Armour equal to 26% of Physical Damage dealt"),
            MapMod("Monsters are Armoured"),MapMod("Players gain 32% reduced Flask Charges"),MapMod("+31% Monster Elemental Resistances")]
    };
    private static ApiItem TestTablet()=>new(){
        Rarity=Rarity.Rare,Identified=true,BaseType="Expedition Tablet",TypeLine="Expedition Tablet",
        ImplicitMods=[MapMod("Adds a Kalguuran Expedition to a Map"),MapMod("8 uses remaining")],
        ExplicitMods=[MapMod("16% increased Experience gain in Map"),MapMod("Map has 17% increased Monster Rarity"),
            MapMod("Map contains 20% increased number of Runic Monster Markers"),
            MapMod("Monsters from Verisium Remnants drop 23% increased Verisium")]
    };
    private static async Task CheckMapBook(IServiceProvider services){
        int before=passes;
        const string league="Offline";
        var clock=new BookClock(DateTimeOffset.UtcNow);
        TradeRow Offer(int n,decimal price=5,string currency="exalted",string? name=null,ApiItem? item=null){
            return new(){Id="row"+n,Listing=new(){Account=new(){Name=name??"seller"+n},
                Price=new(){Amount=price,Currency=currency,Type="~b/o"},Indexed=clock.GetUtcNow().AddMinutes(-25)},
                Item=item??TestStone()};
        }
        var target=MapListings.Target(TestStone())!;
        Is(target is {Effects.Length:6,Remaining:0,Rewards:{Effectiveness:16,Monsters:37,Items:14,Pack:16,Drops:80}},
            "trade properties and seven lines recognised as six effects");
        var shifted=TestStone();
        shifted.ExplicitMods[5]=MapMod("Monsters are Evasive");
        shifted.Properties[3]=PropertyLine("Pack Size: %0","+15%",3);
        var similar=MapListings.Target(shifted)!;
        Is(similar!=null&&MapComparison.Compare(target,similar,out _)==MapComparison.Match.Close,
            "new combination with similar rewards");
        void Reject(ApiItem row,string label)=>Is(MapListings.Target(row)==null,label);
        var broken=TestStone();broken.ExplicitMods.RemoveAt(0);Reject(broken,"half a hybrid");
        broken=TestStone();broken.Properties.RemoveAt(0);Reject(broken,"unknown revives");
        broken=TestStone();broken.Properties.RemoveAt(3);Reject(broken,"missing reward");
        broken=TestStone();broken.Properties.Add(PropertyLine("Pack Size","+16%"));Reject(broken,"duplicate reward");
        broken=TestStone();broken.ExplicitMods.Add(MapMod("Unexpected monster bonus"));Reject(broken,"unrecognised roll");
        broken=TestStone();broken.ExplicitMods[2]=MapMod("Monsters deal 60% of Damage as Extra Fire");Reject(broken,"stale range");
        broken=TestStone();broken.TwiceCorrupted=true;Reject(broken,"special corruption");
        broken=TestStone();broken.TypeLine="Waystone (Tier 16)";Reject(broken,"conflicting tier");
        broken=TestStone();broken.BaseType=broken.TypeLine="Waystone (Tier 14)";Reject(broken,"lower tiers");
        var tablet=MapListings.Target(TestTablet())!;
        Is(tablet is {Remaining:8,Rewards:null,Effects.Length:4},"tablet uses and effects");
        broken=TestTablet();broken.ImplicitMods.RemoveAt(1);Reject(broken,"unknown uses");
        broken.AdditionalProperties=[PropertyLine("uses remaining","8",1)];
        Is(MapListings.Target(broken)?.Remaining==8,"uses as a property");
        var variant=TestTablet();variant.ExplicitMods[2]=MapMod("Map contains 25% increased number of Runic Monster Markers");
        var best=MapListings.Target(variant)!;
        Is(best!=null&&MapComparison.Compare(tablet,best,out _)==MapComparison.Match.None,"never equate middle and maximum");
        variant.ExplicitMods[2]=MapMod("Map contains 24% increased number of Runic Monster Markers");
        Is(MapComparison.Compare(best!,MapListings.Target(variant)!,out _)==MapComparison.Match.Wider,"one short of perfect is a wider comparison");
        variant.ExplicitMods.RemoveAt(3);
        Is(MapComparison.Compare(tablet,MapListings.Target(variant)!,out _)==MapComparison.Match.None,"different tablet combination");

        MapBatch Add(MapBook store,params TradeRow[] rows){
            var batch=new MapBatch(league,Guid.NewGuid());
            store.Observe(batch,rows.Select(x=>x.Id).ToArray(),rows);
            return batch;
        }
        using var book=new MapBook(clock);
        MapQuote Quote(MapTarget? subject=null)=>book.Lookup(subject??target,league);
        Is(Quote().State==MapRead.Search&&book.Count==0,"no data on first check");
        var initial=Add(book,Offer(1,1,"chance"),Offer(2,15),Offer(3,14,name:" SELLER2 "));
        var mixed=Quote();
        Is(mixed is {Valid:true,Estimate:null,Main.Sellers:1,Other.Sellers:1}&&mixed.Line.Contains("Chance")&&mixed.Line.Contains("Ex"),
            "currencies stay in separate bands and each seller gets one vote");
        foreach(var different in new[]{target with{Base="Waystone (Tier 16)"},target with{Remaining=1},target with{Corrupted=false},
            target with{Rarity="Magic"},target with{Effects=[..target.Effects,..target.Effects[..2]]},
            target with{Rewards=target.Rewards! with{Effectiveness=30}},tablet})
            Is(Quote(different).Main==null,"strict separation");
        Is(Quote(target with{Rewards=target.Rewards! with{Pack=23}}).State==MapRead.Wider,"wider comparisons are labelled");
        Add(book,Offer(4,item:TestTablet()));
        Is(Quote(tablet).Main?.Sellers==1&&Quote(tablet with{Remaining=7}).Main==null,"tablet uses are exact");
        Is(Quote(tablet with{Base="Overseer Tablet"}).Main==null,"tablet base is exact");
        Add(book,Offer(5,0),Offer(6,1,"invalid"),Offer(7,3,name:" "),Offer(8,3.45678m));
        var old=Offer(9);old.Listing.Indexed=clock.GetUtcNow().AddHours(-25);
        var future=Offer(10);future.Listing.Indexed=clock.GetUtcNow().AddMinutes(8);
        Add(book,old,future);
        book.Observe(initial,["not-a-result"],[Offer(11)]);
        Is(book.Count==4,"discard stale, future, malformed or unrelated rows");
        Is(book.Lookup(target,league,Guid.NewGuid()).State==MapRead.NoMatch,"empty current results suppress history");
        Is(book.Lookup(target,"another").Main==null&&book.Count==0&&Quote().Main==null,"league switch");
        Is(book.Lookup(target,"").State==MapRead.Unavailable,"unknown league");
        Add(book,Offer(1,1),Offer(2),Offer(3),Offer(4),Offer(5,6),Offer(6,6));
        Is(Quote(similar) is {State:MapRead.Estimate,Valid:true,Estimate:5,Main:{Sellers:5,Low:5,High:6}},"one implausible floor ignored");
        Add(book,Offer(7,100),Offer(8,150));
        Is(Quote() is {State:MapRead.Spread,Estimate:null},"no estimate when sellers disagree");
        Add(book,Offer(8,5),Offer(7,5));
        Is(Quote().Main?.Sellers==7&&book.Count==8,"new price replaces old listing");
        Add(book,Offer(7,0),Offer(8,0),Offer(4,0));
        Is(Quote().Estimate==null&&book.Count==5,"unpriced relists removed");
        clock.Elapsed=TimeSpan.FromSeconds(7199);
        Is(Quote().AgeSeconds==7199&&Quote().Valid,"reopening a card cannot refresh a copy");
        book.Observe(initial,["row12"],[Offer(12)]);
        clock.Elapsed=TimeSpan.FromHours(2);
        Is(Quote().Main?.Sellers==1&&book.Count==1,"expire exactly two hours after each page");
        clock.Elapsed+=TimeSpan.FromHours(2);
        Is(Quote().Main==null&&book.Count==0,"expire all");
        clock.Elapsed=TimeSpan.Zero;
        using(var shortBook=new MapBook(clock)){
            Add(shortBook,Offer(17));
            shortBook.Dispose();
            Is(shortBook.Count==0&&shortBook.Lookup(target,league).Main==null,"shutdown clears session");
        }
        using(var emptyBook=new MapBook(clock))Is(emptyBook.Lookup(target,league).Main==null,"no restored history");
        var band=new AskBand("Ex",1,1,6);
        var valid=new MapQuote(MapRead.Estimate,band,Estimate:1);
        Is(valid.Valid&&! (valid with{AgeSeconds=7200}).Valid&&!(valid with{Estimate=2}).Valid&&
           !(valid with{Main=band with{Currency="bogus"}}).Valid&&!(valid with{Main=band with{Sellers=4}}).Valid&&
           !(valid with{Other=band}).Valid&&!(valid with{State=MapRead.NoMatch}).Valid,"wire bounds");
        Is(!new AskUpdate(1,AskState.Suggested,"1 Ex","Medium",Map:valid).Valid&&
           !new AskUpdate(1,AskState.MapAsks).Valid,"no price or action masquerading as a gear quote");

        // End to end through the paired TradeService, rendered editor and the
        // actual quick shortcut. The fake rejects any unexpected request.
        const string example="Item Class: Waystones\nRarity: Rare\nSample Road\nWaystone (Tier 15)\n--------\n"+
            "Monster Level: 79\nRevives Available: 0\nItem Rarity: +14%\nPack Size: +16%\nMonster Rarity: +37%\n"+
            "Monster Effectiveness: +16%\nWaystone Drop Chance: +80%\n--------\nItem Level: 82\n--------\n"+
            "Monsters have 215% increased Critical Hit Chance\nMonsters have +21% Critical Damage Bonus\n"+
            "Monsters deal 17% of Damage as Extra Fire\nMonsters Break Armour equal to 26% of Physical Damage dealt\n"+
            "Monsters are Armoured\nPlayers gain 32% reduced Flask Charges\n+31% Monster Elemental Resistances\n--------\nCorrupted";
        var item=await PairedItems.Parse(services,example.ReplaceLineEndings("\r\n"));
        Is(item.Type==target.Base,"native Waystone identity");
        var brief=new Brief("Sample Road","Tier 15","Keep for Expedition","Sample rewards","mint","",
            [new("Roll quality","Strong","T15"),new("Combination","Effect + rares","6 mods"),
             new("Watch for","Extra fire","Elemental hits"),new("Revives","None","Corrupted")],[],null,Map:target);
        int calls=0;
        bool fail=false;
        List<TradeRow> data=Enumerable.Range(1,12).Select(i=>Offer(i,i<=7?5:6)).ToList();
        var api=Fake.For<IItemTradeService>((op,args)=>{
            calls++;
            if(fail)throw new IOException("Synthetic failure");
            return op switch{
                "Search"=>Task.FromResult(new TradeSearchResult{Id="sample",Result=data.Select(x=>x.Id).ToList(),Total=95000}),
                "GetResults"=>Task.FromResult(data.Where(x=>((List<string>)args![2]!).Contains(x.Id)).ToList()),
                _=>throw new Exception("Unexpected API "+op)
            };
        });
        var service=new TradeService(api,services);
        _=MapBook.Session.Lookup(target,"isolate");
        MapQuote Editor()=>MapBook.Session.Editor(item,target,service,league);
        AskUpdate? answer=null;
        var inbox=new FacetInbox(req=>{
            if(req.Action==CardAction.Price)answer=req.Update;
            return Task.FromResult(brief);
        });
        var quick=new QuickPricing(services.GetRequiredService<IServiceScopeFactory>(),inbox);
        async Task Press(){
            answer=null;
            await quick.Run(inbox.Submit(CardAction.Quick,1,example)!);
            Is(answer is {State:AskState.MapAsks,Valid:true},"quick reply validated");
        }
        await Press();
        Is(answer!.Map?.State==MapRead.Search&&calls==0&&Editor().Main==null,"no automatic query");
        await service.SearchItems(item,[]);
        Is(calls==2&&service.FacetSearch?.Batch?.League==league&&Editor() is {Estimate:5,Main.Sellers:10,Current:true},
            "only loaded sellers from the manual request");
        await service.LoadMoreItems(GameType.Poe2);
        Is(calls==3&&Editor() is {Estimate:5,Main.Sellers:12},"load another page once");
        await service.SearchItems(item,[]);
        Is(calls==5&&Editor().Main?.Sellers==10,"repeat search restricted to current page");
        await Press();
        Is(calls==5&&answer!.Map is {Estimate:5,Current:false,Main.Sellers:12},"quick uses two pages without duplicates");
        await using var renderer=new HtmlRenderer(services,services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async ()=>{
            var card=await renderer.RenderComponentAsync<FacetBrief>(ParameterView.FromDictionary(
                new Dictionary<string,object?>{{"Reply",Task.FromResult(brief)},{"Subject",item},{"Offers",service}}));
            var text=card.ToHtmlString();
            Is(text.Contains("Estimated ask")&&text.Contains("5 Ex")&&text.Contains("10 sellers")&&text.Contains("Revives")&&
                text.Contains("Extra fire")&&text.Contains("Roll quality")&&calls==5,"map ask next to unchanged danger and revives");
            Is(text.Contains("This search loaded 10 listings.")&&text.Contains("vary. At least five sellers"),"evidence states loaded count and readable context");
            service.Clear();
            Is(card.ToHtmlString().Contains("12 sellers")&&calls==5,"reopened card reuses manual pages");
            fail=true;
            await service.SearchItems(item,[]);
            Is(Editor().State==MapRead.Failed&&!card.ToHtmlString().Contains("5 Ex"),"search failure suppresses the old estimate");
            fail=false;data=[];
            await service.SearchItems(item,[]);
            Is(Editor().State==MapRead.NoMatch&&!card.ToHtmlString().Contains("5 Ex"),"empty result hides the old price");
        });
        _=MapBook.Session.Lookup(target,"clear");
        Console.WriteLine($"Map history checks passed: {passes-before}. Manual pages, mixed asks, expiry, editor and quick card.");
    }
}
