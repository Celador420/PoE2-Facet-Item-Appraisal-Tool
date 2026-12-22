// Feed synthetic, already-loaded Sidekick objects to the same component the user sees.
// No HTTP, trade action, real seller identity, keyboard event or clipboard access.
using System.Text.Json;
using FacetLink;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sidekick.Apis.Poe.Trade;
using Sidekick.Apis.Poe.Trade.Models;
using Sidekick.Apis.Poe.Trade.Results;
using Sidekick.Game.Parser;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Stats;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Modules.Items.FacetLink;
using Sidekick.Modules.Items.Trade;
using ResultRow = Sidekick.Apis.Poe.Trade.Results.TradeResult;
using TradeFilter = Sidekick.Game.Parser.Filters.Types.TradeFilter;

internal static partial class Check {
    record RingCase(string Text, Brief Summary);
    static async Task CheckPriceCards(IServiceProvider services,string text,Brief pair) {
        int count=0;
        void Require(bool ok,string label){
            if(!ok)throw new Exception("Listing test failed · "+label);
            count++;
        }
        var now=DateTimeOffset.UtcNow;
        var parser=services.GetRequiredService<ItemParser>();
        var statParser=services.GetRequiredService<StatParser>();
        var jewel=parser.ParseItem(text);
        var filters=await statParser.GetFilters(jewel);
        var fields=filters.OfType<ExpandableFilter>().SelectMany(g=>g.Filters).OfType<StatFilter>().ToArray();
        var plan=StatPlan.Create(jewel,filters,pair)!;
        plan.Toggle();
        Require(fields.Count(f=>f.Checked)==2,"price with selected key stats");
        Require(pair.Basis is {Jewel:true,Limit:null},"ordinary rare jewel has a basis");
        var fixture=JsonSerializer.Deserialize<RingCase>(File.ReadAllText("Verification/Bridge-ring.json"))!;
        var ring=parser.ParseItem(fixture.Text.Replace("+24%","+22%").Replace("19%","18%").Replace("13 L","12 L")
            .Replace("+11%","+10%").ReplaceLineEndings("\r\n"));
        var rf=await statParser.GetFilters(ring);
        var rb=StatPlan.ForItem(ring,fixture.Summary);
        var choices=StatPlan.Create(ring,rf,rb);
        Require(choices is {Count:3}&&rb.Focus.Length==3,"three unambiguous catalyst stats");
        Require(rb.Focus.Select(x=>x.Minimum).Order().SequenceEqual(new double?[]{5.85,9,16}),"thresholds from matching native lines");
        Require(rb.Focus.All(x=>!x.Label.Contains("to Lightning Resistance")),"do not mix implicit and explicit");
        choices!.Toggle();
        var probe=new Query();
        foreach(var f in rf)f.PrepareTradeRequest(probe,ring);
        var query=probe.Stats.SelectMany(g=>g.Filters).ToList();
        Require(query.Count==3&&rb.Focus.All(c=>query.Any(f=>f.Id==c.StatId&&f.Value?.Min==c.Minimum)),"query uses native roll direction");
        Require(StatPlan.ForItem(jewel,fixture.Summary).Focus.Length==0,"wrong item");
        Require(StatPlan.ForItem(ring,fixture.Summary with {Caution="Check version"}).Focus.Length==0,"stale mapping");
        ring.Stats.Add(ring.Stats[1]);
        Require(StatPlan.ForItem(ring,fixture.Summary).Focus.Length==0,"ambiguous native mapping rejected");
        ring.Stats.RemoveAt(ring.Stats.Count-1);

        int sequence=0;
        static ApiItemModifier Mod(string desc)=>new(){Description=desc};
        ResultRow Offer(decimal price,string currency="exalted",string? account=null,string type="Emerald",
            string damage="11% increased Attack Damage",string speed="4% increased Attack Speed"){
            string id="offer-"+(++sequence);
            return new(){Id=id,Listing=new(){Account=new(){Name=account??"test-"+id},
                Price=new(){Amount=price,Currency=currency,Type="~b/o"},Indexed=now-TimeSpan.FromMinutes(30)},
                Item=new(){Id=id,Name="Sample",Identified=true,Rarity=Rarity.Rare,BaseType=type,TypeLine=type,ItemLevel=55,
                    ExplicitMods=[Mod(damage),Mod(speed),Mod("8% increased Projectile Damage")]}};
        }
        ResultRow Jewellery(bool higher=false){
            var x=Offer(2,"chaos",type:"Topaz Ring");
            x.Item.ImplicitMods=[Mod("+26% to Lightning Resistance")];
            x.Item.ExplicitMods=[Mod(higher?"Adds 1 to 26 Lightning damage to Attacks":"Adds 1 to 13 Lightning damage to Attacks"),
                Mod(higher?"28% increased Lightning Damage":"19% increased Lightning Damage"),Mod("+9% to all Elemental Resistances"),Mod("+20% to Lightning Resistance")];
            return x;
        }
        List<ResultRow> Set(params decimal[] prices)=>prices.Select(x=>Offer(x)).ToList();
        var data=new List<ResultRow>();
        var calls=new List<string>();
        var native=Fake.For<IItemTradeService>((op,parameters)=>{
            calls.Add(op);
            return op switch{
                "Search"=>Task.FromResult(new TradeSearchResult{Id="test-only",Result=data.Select(x=>x.Id).ToList(),Total=159}),
                "GetResults"=>Task.FromResult(data.Where(x=>((List<string>)parameters![2]!).Contains(x.Id)).ToList()),
                _=>throw new Exception("Unexpected API "+op)
            };
        });
        var service=new TradeService(native);
        AskCard Current(Item? subject=null,Brief? brief=null)=>AskEvidence.Read(subject??jewel,brief??pair,service,now)!;
        async Task<AskCard> Use(List<ResultRow> rows){
            data=rows;
            await service.SearchItems(jewel,filters);
            return Current();
        }
        Require(Current().Price.Value=="Click Search"&&calls.Count==0,"no hidden request");
        var priceRows=Set(14,15,16,18,18,18);
        priceRows.Add(Offer(1,account:priceRows[0].Listing.Account.Name!.ToUpperInvariant(),speed:"1% increased Attack Speed"));
        priceRows.Add(Offer(35,account:priceRows[1].Listing.Account.Name));
        priceRows.Add(Offer(1,type:"Ruby"));
        var corrupted=Offer(1);corrupted.Item.Corrupted=true;priceRows.Add(corrupted);
        var view=await Use(priceRows);
        Require(view.Suggested&&view.Price.Value=="16 Ex"&&view.Price.Hint=="15–18 Ex"&&view.Note.Contains("6/6 sellers (100%)")&&view.Details.Contains("14, 15, 16, 18, 18, 18 Ex"),"two-stat sample, six independent prices, no wrong base or weaker/duplicate seller");
        Require(calls.SequenceEqual(new[]{"Search","GetResults"}),"only the manual query and native first page");
        Require(!Current(ring,rb).Suggested&&Current(ring,rb).Price.Value=="Search again","no cross item quote");
        service.TradeItems.Add(Offer(1000));
        Require(Current().Note.Contains("6/6 sellers (100%)"),"unrelated response row ignored");
        service.ItemTradeResult!.Result!.Clear();
        Require(!Current().Suggested,"no response identities");
        service.Clear();
        Require(Current().Price.Value=="Click Search"&&service.FacetSearch==null,"remove price after clear");
        Require(!(await Use([])).Suggested,"no results");
        view=await Use(Set(1,2));
        Require(!view.Suggested&&view.Price.Value=="1–2 Ex"&&!view.Confidence.Hint.Contains('%'),"two prices never yield a suggestion or percentage");
        view=await Use([Offer(1,account:"Seller"),Offer(3,account:"seller"),Offer(4,account:"SeLLeR"),Offer(6,account:" Seller "),Offer(7,account:"SELLER")]);
        Require(!view.Suggested&&view.Price.Value=="1 Ex"&&view.Price.Hint.StartsWith("1 seller"),"no duplicate-vendor confidence");
        view=await Use(Set(1,10,10,10,10,10,10,10,99,500));
        Require(view.Suggested&&view.Price.Value=="10 Ex"&&view.Note.Contains("7/10 sellers (70%)"),"low and high outliers and denominator");
        view=await Use(Set(1,1,1,100,100,100));
        Require(!view.Suggested&&view.Note.Contains("range"),"split market");
        view=await Use([Offer(1,"chaos"),Offer(2,"chaos"),Offer(1,"divine"),Offer(2,"divine"),Offer(3,"divine")]);
        Require(!view.Suggested&&view.Price.Value=="1–3 Div"&&view.Note.Contains("currencies"),"mixed currencies never averaged");
        view=await Use([Offer(-1),Offer(0),Offer(10,"imaginary"),Offer(1,account:" "),Offer(0.00001m)]);
        Require(!view.Suggested&&view.Price.Value=="No match","invalid prices discarded");
        var stale=Set(10,11,11,11,12);
        foreach(var x in stale)x.Listing.Indexed=now-TimeSpan.FromDays(4);
        Require(!(await Use(stale)).Suggested,"older asks cannot set target");
        foreach(var x in stale)x.Listing.Indexed=now-TimeSpan.FromDays(8);
        Require((await Use(stale)).Price.Value=="No match","expired asks ignored");
        var weak=Enumerable.Range(0,6).Select(_=>Offer(1,speed:"3% increased Attack Speed")).ToList();
        Require(!(await Use(weak)).Suggested&&Current().Price.Label=="Filtered asks","exclude weak rolls");
        var wrongHash=Set(12,13,13,13,14);
        foreach(var x in wrongHash)x.Item.ExplicitMods[0].Hash="explicit.stat_000000";
        Require(!(await Use(wrongHash)).Suggested,"conflicting modifier ID rejected");
        var alt=Set(10,10,10,10,10);
        foreach(var x in alt){x.Item.ExplicitMods[0].Description="11% increased [Attack] Damage";x.Item.ExplicitMods[1].Description="4% increased Attack Speed";}
        Require((await Use(alt)).Suggested,"native link markup");
        var old=pair with{Caution="Game data changed"};
        Require(!Current(jewel,old).Suggested,"version warning prevents suggestion");

        string htmlDir="Verification/Rendered";
        Directory.CreateDirectory(htmlDir);
        await using var renderer=new HtmlRenderer(services,services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async ()=>{
            Task<Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent> Render(Item subject,Brief value)=>renderer.RenderComponentAsync<FacetBrief>(
                ParameterView.FromDictionary(new Dictionary<string,object?>{
                    {"Reply",Task.FromResult(value)},{"Subject",subject},{"Offers",service}
                }));
            service.Clear();
            var card=await Render(jewel,pair);
            Require(card.ToHtmlString().Contains("Click Search"),"unsearched component");
            var prices=Set(14,15,16,18,18,18);
            await Use(prices);
            string html=card.ToHtmlString();
            Require(html.Contains("Suggested ask")&&html.Contains("16 Ex")&&html.Contains("100%")&&html.Contains("6/6"),"native change renders price");
            File.WriteAllText(htmlDir+"/price-jewel.html",html);
            service.Clear();
            Require(!card.ToHtmlString().Contains("16 Ex")&&card.ToHtmlString().Contains("Click Search"),"clear resets UI immediately");
            fields.Single(f=>f.Stat.Text.Contains("Shades")).Checked=true;
            data=Set(2,2,4,5,6,10,12);
            foreach(var x in data){
                x.Listing.Price.Currency="divine";
                x.Item.ExplicitMods[2].Description="Shades have 12% increased maximum Life";
            }
            view=await Use(data);
            Require(view.Note.Contains("Extra filters")&&view.Price.Label=="Filtered asks"&&!view.Suggested,"do not recommend an inflated narrow price");
            fields.Single(f=>f.Stat.Text.Contains("Shades")).Checked=false;
            Require(Current().Note.Contains("Extra filters"),"edited filters do not relabel old search");
            File.WriteAllText(htmlDir+"/price-narrow.html",card.ToHtmlString());
            data=Set(1,2,3,4,5,6,7,8,9,10,12,12,12,12,12,12,12,12);
            foreach(var x in data.Take(10))x.Item.BaseType="Ruby";
            await Use(data);
            Require(!Current().Suggested&&service.TradeItems.Count==10,"only loaded results counted");
            await service.LoadMoreItems(jewel.Game);
            Require(Current().Suggested&&Current().Price.Value=="12 Ex"&&Current().Note.Contains("8/8")&&Current().Confidence.Value=="Medium","load more uses new close offers only");
            var ringCard=await Render(ring,fixture.Summary);
            Require(!ringCard.ToHtmlString().Contains("12 Ex"),"no old item's ask during next render");
            data=[Jewellery(true),Jewellery(true)];
            await service.SearchItems(ring,rf);
            Require(!Current(ring,rb).Suggested&&Current(ring,rb).Price.Value=="2 Chaos"&&Current(ring,rb).Price.Label=="Filtered asks","higher rolled 2 Chaos alternatives are context only");
            File.WriteAllText(htmlDir+"/price-ring.html",ringCard.ToHtmlString());
            data=Enumerable.Range(0,7).Select(_=>Jewellery()).ToList();
            await service.SearchItems(ring,rf);
            view=Current(ring,rb);
            Require(view.Suggested&&view.Confidence.Value=="Low"&&view.Price.Value=="2 Chaos","cluster, same denomination, catalyst confidence cap");
            Require(ringCard.ToHtmlString().Contains("Min 5.85")&&ringCard.ToHtmlString().Contains("2 Chaos"),"native catalyst values in component");
            File.WriteAllText(htmlDir+"/price-catalyst.html",ringCard.ToHtmlString());
            service.Clear();
            Require(!ringCard.ToHtmlString().Contains("2 Chaos"),"no stale price after clear");
        });
        var examples=JsonSerializer.Deserialize<Dictionary<string,RingCase>>(File.ReadAllText("Verification/Bridge-offers.json"))!;
        foreach(var (key,src) in examples){
            var original=parser.ParseItem(src.Text.ReplaceLineEndings("\r\n"));
            if(key=="rune"){Require(AskEvidence.Read(original,src.Summary,service,now)==null,"no interference with currency card");continue;}
            if(key=="radius"){Require(src.Summary.Basis?.Limit!=null,"variant has a price guard");continue;}
            var props=original.Properties;
            var rows=Set(12,13,14,14,15,15,15,15,15);
            var basis=src.Summary.Basis!;
            foreach(var x in rows){
                x.Item.Name=props.Rarity==Rarity.Unique?original.Name:"QA comparison";
                x.Item.BaseType=basis.Base;
                x.Item.TypeLine=basis.Base;
                x.Item.ItemLevel=props.ItemLevel;
                x.Item.Rarity=props.Rarity;
                x.Item.ImplicitMods=original.Stats.Where(s=>s.Category==StatCategory.Implicit).Select(s=>Mod(s.Text)).ToList();
                x.Item.ExplicitMods=original.Stats.Where(s=>s.Category==StatCategory.Explicit).Select(s=>Mod(s.Text)).ToList();
                x.Item.Sockets=Enumerable.Range(0,props.Sockets?.Count??0).Select(_=>new ApiItemSocket()).ToList();
                x.Item.Extended=new(){ArmourAtMax=props.ArmourWithQuality,EvasionAtMax=props.EvasionRatingWithQuality,EnergyShieldAtMax=props.EnergyShieldWithQuality};
            }
            data=rows;
            await service.SearchItems(original,[]);
            AskCard Decide()=>Current(original,src.Summary);
            view=Decide();
            Console.WriteLine($"PRICING · {key} {basis.Base} {props.Rarity} {props.ItemLevel} · {view.Price.Label} {view.Price.Value} {view.Note}");
            if(key=="armour"){
                Require(!view.Suggested&&view.Price.Value!="Unknown","combined prefixes cannot generate a precise price");
                continue;
            }
            Require(view.Suggested&&view.Price.Value=="15 Ex","like-for-like sample "+key);
            if(key=="unique"){
                foreach(var x in rows)x.Item.Name="Another unique";
                Require(Decide().Price.Value=="No match","wrong unique, same base");
                foreach(var x in rows){x.Item.Name=original.Name;x.Item.ExplicitMods[^1].Description="+25% to all Elemental Resistances";}
                Require(!Decide().Suggested,"unique roll difference");
            }else if(key=="base82"){
                foreach(var x in rows)x.Item.ItemLevel=81;
                Require(Decide().Price.Value=="No match","exact base level");
                foreach(var x in rows){x.Item.ItemLevel=82;x.Item.Sockets=[new()];}
                Require(Decide().Price.Value=="No match","different socket count");
            }else if(key=="campaign"){
                foreach(var x in rows)x.Item.Extended=null!;
                Require(!Decide().Suggested,"missing defensive totals");
            }
        }
        // Slow and mismatched requests cannot carry their estimates to the next item.
        var late=new TaskCompletionSource<TradeSearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var race=new TradeService(Fake.For<IItemTradeService>((op,parameters)=>op=="Search"?late.Task:
            op=="GetResults"?Task.FromResult(priceRows):throw new Exception("Unexpected API")));
        var pending=race.SearchItems(jewel,filters);
        Require(AskEvidence.Read(jewel,pair,race,now)?.Price.Value=="Loading…","awaiting price rows");
        race.Init();
        late.SetResult(new(){Id="previous",Result=priceRows.Select(x=>x.Id).ToList()});
        await pending;
        Require(AskEvidence.Read(ring,rb,race,now)?.Suggested==false&&race.FacetSearch==null,"stale reply ignored after reset");
        var deferred=new TaskCompletionSource<List<ResultRow>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var incomplete=new TradeService(Fake.For<IItemTradeService>((op,parameters)=>op=="GetResults"?deferred.Task:
            op=="Search"?Task.FromResult(new TradeSearchResult{Id="deferred",Result=priceRows.Select(x=>x.Id).ToList()}):throw new Exception("Unexpected API")));
        var firstPage=incomplete.SearchItems(jewel,filters);
        Require(AskEvidence.Read(jewel,pair,incomplete,now)?.Price.Value=="Loading…","loading first page");
        incomplete.Clear();
        deferred.SetResult(priceRows);
        await firstPage;
        Require(AskEvidence.Read(jewel,pair,incomplete,now)?.Suggested==false,"discard page after clear");
        int before=calls.Count;
        for(int i=0;i<20;i++)_ = Current();
        Require(calls.Count==before,"no reads trigger a query");
        // A single Spirit with a low duration must not be priced from the other eight.
        foreach (var animal in new[]{"Bear","Boar","Cat","Owl","Ox","Primate","Serpent","Stag","Wolf"})
        {
            string duration = animal=="Ox" ? "10" : "18";
            var copy = $$"""
                Item Class: Charms
                Rarity: Unique
                Rite of Passage
                Golden Charm
                --------
                Lasts 1 Second
                Consumes 80 of 80 Charges on use
                Currently has 0 Charges
                15% increased Rarity of Items found
                --------
                Requires: Level 50
                --------
                Item Level: 71
                --------
                { Implicit Modifier }
                Used when you kill a Rare or Unique enemy
                --------
                { Unique Modifier — Charm }
                Possessed by Spirit Of The {{animal}} for {{duration}}(10-20) seconds on use
                """;
            var charm=parser.ParseItem(copy.ReplaceLineEndings("\r\n"));
            var initial=pair with {Name="Rite of Passage",Focus=[],Basis=new("Golden Charm","Unique",1,false,false,null,[]),Caution=null,CatalogueNotice=null};
            var charmFilters=await statParser.GetFilters(charm);
            StatPlan.OpenEditor(charm,charmFilters);
            var identification=StatPlan.ForItem(charm,initial);
            Require(identification.Focus.Length==1&&identification.Title.Contains(animal)&&!StatPlan.Flatten(charmFilters).OfType<StatFilter>().Any(x=>x.Checked),
                $"Optional Spirit mapping {animal}: {identification.Title}, {identification.Caution} ({string.Join(";",charm.Stats.Select(x=>x.Text+" "+x.Category))})");
            Require(SmartSearch.Prepare(charm,charmFilters,initial,out var adjusted,out var spiritPlan)&&spiritPlan!=null,
                "Same Spirit automatic plan "+animal);
            spiritPlan!.Toggle();
            var model=new Query();
            foreach(var f in charmFilters)f.PrepareTradeRequest(model,charm);
            var term=model.Stats.SelectMany(g=>g.Filters).Single();
            Require(term.Id==Spirit.Ids[animal]&&term.Value?.Min==null&&term.Value?.Max==null,"Compare effect before roll "+animal);
            if(animal!="Ox")continue;
            ResultRow SpiritSale(string spirit,int seconds,decimal amount){
                var r=Offer(amount,"divine",type:"Golden Charm");
                r.Item.Name="Rite of Passage"; r.Item.Rarity=Rarity.Unique;
                r.Item.ImplicitMods=charm.Stats.Where(s=>s.Category==StatCategory.Implicit).Select(s=>Mod(s.Text)).ToList();
                r.Item.ExplicitMods=[Mod($"Possessed by Spirit Of The {spirit} for {seconds} seconds on use")];
                return r;
            }
            data=Enumerable.Range(0,7).Select(_=>SpiritSale("Cat",10,1)).ToList();
            await service.SearchItems(charm,charmFilters);
            Require(Current(charm,adjusted) is {Suggested:false,Kind:AskKind.None},"Other Spirits do not establish a range");
            data=[SpiritSale("Owl",10,1),SpiritSale("Ox",18,9),..Enumerable.Range(0,7).Select(_=>SpiritSale("Ox",10,8))];
            await service.SearchItems(charm,charmFilters);
            var matched=Current(charm,adjusted);
            Require(matched.Suggested&&matched.Price.Value=="8 Div","Exact Ox sellers · "+matched);
            foreach(var seller in data)seller.Item.ExplicitMods!.Insert(0,Mod("15% increased Rarity of Items found"));
            await service.SearchItems(charm,charmFilters);
            Require(Current(charm,adjusted) is {Suggested:true,Price.Value:"8 Div"},"Fixed rarity line must not hide an Ox listing");
            Require(!SmartSearch.Prepare(charm,charmFilters,initial with {CatalogueNotice="changed"},out _,out _),"No stale auto search");
        }
        Console.WriteLine("PASS nine Spirits · exact effects, manual opt-in, mixed sellers excluded");
        Console.WriteLine($"PASS listing evidence · {count} local checks. Current item, native results, seller agreement, cutoff, price filtering, render and clear.");
    }
}
