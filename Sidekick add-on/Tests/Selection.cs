using FacetLink;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sidekick.Common.Initialization;
using Sidekick.Game;
using Sidekick.Game.Parser;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Properties;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Game.Providers;
using Sidekick.Game.Providers.Languages;
using Sidekick.Modules.Items.FacetLink;

internal static partial class Check {
    static async Task CheckRelic(IServiceProvider services,string text,Brief brief){
        string plain=System.Text.RegularExpressions.Regex.Replace(text,@"\{[^}]+\}\n|\(\d+-\d+\)","");
        var item=services.GetRequiredService<ItemParser>().ParseItem(plain.Replace("\n","\r\n"));
        var filters=await services.GetRequiredService<StatParser>().GetFilters(item);
        var all=filters.OfType<ExpandableFilter>().SelectMany(g=>g.Filters).OfType<StatFilter>().Concat(filters.OfType<StatFilter>()).ToArray();
        Console.WriteLine("Relic controls · "+string.Join(" | ",all.Select(f=>f.Stat.Category+" "+f.Stat.Text+" "+string.Join(",",f.Stat.Definitions.SelectMany(d=>d.TradeIds??[])))));
        Is(brief.Focus.Length==2&&brief.Focus.All(c=>c.StatId.StartsWith("sanctum.stat_")),"same relic, two relic-only stats");
        var plan=StatPlan.Create(item,filters,brief);
        foreach(var f in all){
            var probe=new StatFilter(f.Stat,item.Game){Checked=true,Min=1};
            var model=new Query();probe.PrepareTradeRequest(model,item);
            Console.WriteLine("Relic actual request · "+item.ItemClass?.Type+" · "+f.Stat.Category+" · "+string.Join(" ",model.Stats.SelectMany(grp=>grp.Filters).Select(ff=>ff.Id)));
        }
        Console.WriteLine("Relic mapping "+brief.Title+" · "+(plan==null?"manual":"exact"));
        if(brief.Title=="Faster relic runs"){
            Is(plan==null,"generic gear movement speed cannot be applied as a relic filter");
            await using var renderer=new HtmlRenderer(services,services.GetRequiredService<ILoggerFactory>());
            string tip=await renderer.Dispatcher.InvokeAsync(async ()=>{
                var args=ParameterView.FromDictionary(new Dictionary<string,object?>{{"Reply",Task.FromResult(brief)},{"Item",item},{"Filters",filters}});
                var comp=await renderer.RenderComponentAsync<FacetSelection>(args);
                return comp.ToHtmlString();
            });
            Is(tip.Contains("different filter")&&!tip.Contains("<button"),"fallback explains how to open the relic comparison");
            return;
        }
        Is(plan!=null,"exact merchant relic mapping");
        Is(!plan!.Applied&&plan.Count==2,"relic plan is available on exact controls");
        var before=all.Select(f=>(f.Checked,f.Min,f.Max)).ToArray();
        plan!.Toggle();
        var query=new Query();foreach(var f in filters)f.PrepareTradeRequest(query,item);
        var terms=query.Stats.SelectMany(g=>g.Filters).ToList();
        Is(terms.Count==2&&brief.Focus.All(c=>terms.Any(f=>f.Id==c.StatId&&f.Value?.Min==c.Minimum&&f.Value?.Max==c.Maximum)),"relic filters use signed and checked trade terms");
        plan.Toggle();Is(before.SequenceEqual(all.Select(f=>(f.Checked,f.Min,f.Max))),"relic controls restored");
        Is(StatPlan.Create(item,filters,brief with {Focus=[brief.Focus[0] with {StatId="explicit.stat_2250533757"}]})==null,"ordinary movement speed cannot stand in for relic speed");
    }
    static async Task ProbeVariant(IServiceProvider services,string text,Brief brief){
        Item item;
        try{item=services.GetRequiredService<ItemParser>().ParseItem(text.Replace("\n","\r\n"));}
        catch(Sidekick.Common.Exceptions.UnparsableException) when(brief.Name=="Pale Sovereign's Demand"){
            Console.WriteLine("Variant-model Pale Sovereign's Demand · Sidekick cannot parse this synthetic copy. Facet keeps the two affinity labels for review.");return;
        }
        var filters=await services.GetRequiredService<StatParser>().GetFilters(item);
        var all=filters.OfType<ExpandableFilter>().SelectMany(g=>g.Filters).OfType<StatFilter>().Concat(filters.OfType<StatFilter>()).ToArray();
        var query=new Query();
        foreach(var f in all){
            var probe=new StatFilter(f.Stat,item.Game){Checked=true};
            probe.PrepareTradeRequest(query,item);
        }
        var terms=query.Stats.SelectMany(grp=>grp.Filters).ToList();
        Console.WriteLine("Variant-model "+brief.Name+" · "+string.Join(" ",terms.Select(ff=>ff.Id+" opt="+ff.Value?.Option+" min="+ff.Value?.Min)));
        if(brief.Name=="Prism of Belief")Is(terms.Any(t=>t.Id=="explicit.stat_448592698|61"),"Prism skill ID independently confirmed");
        if(brief.Name=="From Nothing")Is(terms.Any(t=>t.Id=="explicit.stat_2422708892|45918"),"centre ID independently confirmed");
        if(brief.Name=="Megalomaniac")Is(terms.Any(t=>t.Id=="explicit.stat_2954116742|60764")&&terms.Any(t=>t.Id=="explicit.stat_2954116742|8904"),"both notables independently confirmed");
    }
    // Exercise the new stat pattern and both currency identities directly on
    // the publisher's packaged parser. These are local text fixtures only.
    static async Task CheckReleaseParsing(IServiceProvider services){
        var parser=services.GetRequiredService<ItemParser>();
        var skill=parser.ParseItem("Item Class: Amulets\r\nRarity: Rare\r\nQA Charm\r\nJade Amulet\r\n--------\r\nItem Level: 80\r\n--------\r\n+2 to Level of all Trap Skills\r\n");
        var groups=await services.GetRequiredService<StatParser>().GetFilters(skill);
        var stats=groups.OfType<ExpandableFilter>().SelectMany(g=>g.Filters).OfType<StatFilter>()
            .Concat(groups.OfType<StatFilter>()).ToArray();
        var query=new Query();
        foreach(var f in stats){f.Checked=true;f.Min=2;f.PrepareTradeRequest(query,skill);}
        Is(stats.Any(f=>f.Stat.Values.Count==1&&f.Stat.Values.First()==2&&f.Stat.Definitions.Any(d=>!d.MatchedFuzzily&&d.TradeIds?.Contains("explicit.stat_239953100")==true))&&
           query.Stats.SelectMany(g=>g.Filters).Any(f=>f.Id=="explicit.stat_239953100"&&f.Value?.Min==2),"positive trap levels mapped to exact stat filter");
        var currency=parser.ParseItem("Item Class: Stackable Currency\r\nRarity: Currency\r\nRegal Orb\r\n--------\r\nStack Size: 1/20\r\n--------\r\nUpgrades a magic item to a rare item\r\n");
        var def=currency.Definition;
        Is(def.TradeStaticId=="regal"&&def.ScoutItemIds?.Contains(289)==true&&def.NinjaExchangeItemIds?.Contains("regal-orb")==true,"Regal Orb Scout, Ninja and static trade IDs");
        Console.WriteLine("Release parser verified +2 Trap Skills and Regal Orb · Scout 289 / Ninja regal-orb / trade regal");
    }
    static async Task InitializeParser(IServiceProvider services){
        async Task Init<T>()where T:class,IInitializableService=>await services.GetRequiredService<T>().Initialize();
        await Init<ICurrentGameLanguage>();
        await Init<GameTextProvider>();
        await Init<ItemClassProvider>();
        await Init<BaseItemProvider>();
        await Init<TradeFilterProvider>();
        await Init<NinjaProvider>();
        await Init<ScoutProvider>();
        await Init<ItemDefinitionProvider>();
        await Init<TextParser>();
        await Init<PropertyParser>();
        await Init<PseudoParser>();
        await Init<StatParser>();
        await Init<ItemDefinitionParser>();
        await Init<ItemParser>();
    }
    static async Task CheckSelection(IServiceProvider services,string text,Brief brief){
        await InitializeParser(services);
        await CheckReleaseParsing(services);
        var item=services.GetRequiredService<ItemParser>().ParseItem(text);
        Is(item.Game==GameType.Poe2&&item.Stats.Count==3,"publisher parsed three stats");
        var filters=await services.GetRequiredService<StatParser>().GetFilters(item);
        var group=filters.OfType<ExpandableFilter>().Single();
        var rows=group.Filters.OfType<StatFilter>().ToArray();
        Is(rows.Length==3,"Sidekick built three separate stat controls");
        Console.WriteLine("Sidekick parsed "+item.Name+" · "+string.Join(" / ",rows.Select(f=>f.Stat.Text)));
        var property=new IntPropertyFilter{Value=22,Checked=true,Min=15,NormalizeEnabled=false};
        filters.Add(property);
        var pseudo=new PseudoFilter(new ItemPseudoStat{Id="test",Text="dummy pseudo for undo test",Value=4}){Checked=true,Min=3};
        filters.Add(pseudo);
        group.Checked=false;
        foreach(var f in rows){f.Checked=true;f.Min=1;f.Max=200;}
        foreach(var f in rows){
            var q=new Query();f.PrepareTradeRequest(q,item);
            Console.WriteLine(f.Stat.Category+" values "+string.Join(",",f.Stat.Values)+" "+f.Stat.HasTradeSupport+" "+f.Stat.HasValues+" defs "+string.Join(" | ",f.Stat.Definitions.Select(x=>x.Text+" fuzzy="+x.MatchedFuzzily+" ids="+string.Join(",",x.TradeIds??[])))+" model "+string.Join(";",q.Stats.SelectMany(g=>g.Filters.Select(z=>g.Type+" "+z.Id))));
        }
        Console.WriteLine("Cues "+string.Join(" ",brief.Focus.Select(f=>f.StatId)));
        var plan=StatPlan.Create(item,filters,brief)??throw new InvalidOperationException("No mapping for Fulgent Vessel");
        Is(plan.Count==2&&!plan.Applied&&rows.All(f=>f.Checked&&f.Min==1)&&!group.Checked,"no mutation on load");
        string html;
        await using(var sr=new HtmlRenderer(services,services.GetRequiredService<ILoggerFactory>())){
            html=await sr.Dispatcher.InvokeAsync(async ()=>{
                var parameters=ParameterView.FromDictionary(new Dictionary<string,object?>{{"Reply",Task.FromResult(brief)},{"Item",item},{"Filters",filters}});
                var comp=await sr.RenderComponentAsync<FacetSelection>(parameters);
                return comp.ToHtmlString();
            });
        }
        Is(html.Contains("Use 2 Facet stats"),"filter control visible for exact mapping");
        File.WriteAllText("Verification/FacetSelection.html",html);
        await TestClicks(services,item,filters,brief,rows);
        plan.Toggle();
        Is(group.Checked&&plan.Applied&&property.Checked&&property.Min==15&&!pseudo.Checked,"base/property preserved, irrelevant pseudo off");
        Is(rows.Count(q=>q.Checked)==2&&!rows.Single(x=>x.Text.Contains("Shades")).Checked,"shade excluded");
        var query=new Query();
        foreach(var f in filters)f.PrepareTradeRequest(query,item);
        var terms=query.Stats.SelectMany(g=>g.Filters).ToList();
        Is(terms.Count==3&&query.Stats.Count==2&&
            query.Stats.Any(g=>g.Type==Sidekick.Game.Parser.Trade.Requests.Filters.StatType.Count&&g.Value?.Min==1&&g.Filters.Count==2&&
                g.Filters.All(t=>t.Id is "explicit.stat_681332047" or "explicit.stat_210067635"&&t.Value?.Min==4&&t.Value.Max==null))&&
            terms.Any(t=>t.Id=="explicit.stat_2843214518"&&t.Value?.Min==10&&t.Value.Max==null)&&terms.All(t=>t.Id!="explicit.stat_3725547027"),"damage and Sidekick's one-of speed variants, no Shade life");
        Is(StatPlan.Create(item,filters,brief with {Focus=[brief.Focus.Single(x=>x.Minimum==4) with {Label="wrong item"}]})==null,"multiple ids require matching displayed stat text");
        Console.WriteLine("Local stat model · "+string.Join(", ",terms.Select(f=>f.Id+" min "+f.Value?.Min)));
        plan.Toggle();
        Is(!plan.Applied&&!group.Checked&&rows.All(f=>f.Checked&&f.Min==1&&f.Max==200)&&pseudo.Checked&&pseudo.Min==3,"undo exactly restores");
        filters.Add(rows[0]);
        Is(StatPlan.Create(item,filters,brief)==null,"ambiguous match rejected");
        filters.RemoveAt(filters.Count-1);
        Is(StatPlan.Create(item,filters,brief with {Caution="new data"})==null,"patch warning blocks optional selection");
        Is(StatPlan.Create(item,filters,brief with {Focus=[brief.Focus[0],brief.Focus[0]]})==null,"duplicate stat suggestions rejected");
        Is(StatPlan.Create(item,filters,brief with {Focus=[brief.Focus[0],brief.Focus[1] with {StatId="explicit.stat_123"}]})==null,"incomplete mapping never clears other filters");
        Is(StatPlan.Create(item,filters,brief with {Focus=[]})==null,"no blind selection");
    }
}
