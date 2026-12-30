using System.Text.Json;
using FacetLink;
using Sidekick.Game;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Game.Parser.Trade.Requests.Filters;
using Sidekick.Modules.Items.FacetLink;
using TradeFilter=Sidekick.Game.Parser.Filters.Types.TradeFilter;

internal static partial class Check
{
    // Exercise the actual paired parser, definitions, filters and HTTP serializer.
    // Use only the item lines involved in each test. Never send a live request.
    static async Task FamilyChecks(IServiceProvider services,HashSet<string> seen,
        Func<Item,Task<List<TradeFilter>>> build,Func<Item,List<TradeFilter>,Task<string>> serialize){
        async Task Case(string itemClass,string name,string type,string text,string id,
            string? definition=null,bool expectNative=false){
            bool unique=name.Length!=0;
            string input="Item Class: "+itemClass+"\r\nRarity: "+(unique?"Unique\r\n"+name:"Rare\r\nTrial Relic")+
                "\r\n"+type+"\r\n--------\r\nItem Level: 82\r\n--------\r\n"+text.ReplaceLineEndings("\r\n");
            var item=await PairedItems.Parse(services,input);
            var fields=await build(item);
            StatPlan.OpenEditor(item,fields);
            var all=StatPlan.Flatten(fields).OfType<StatFilter>().ToArray();
            var parsed=all.Where(f=>f.Stat.Definitions.Any(d=>d.TradeIds?.Contains("explicit.stat_"+id)==true)).ToArray();
            Is(parsed.Length==1,$"Native match on {type} for {id}: "+string.Join(" | ",all.Select(s=>s.Stat.Text)));
            var row=parsed[0];
            var label=definition??row.Stat.Definitions[0].Text.TrimStart('+');
            var family=TradeFamily.All.Single(f=>f.Label==label);
            row.Checked=true;
            if(row.Stat.HasValues){row.Min=1;row.Max=60;}
            var payload=await serialize(item,fields);
            using var document=JsonDocument.Parse(payload);
            var groups=document.RootElement.GetProperty("query").GetProperty("stats").EnumerateArray().ToArray();
            var terms=groups.SelectMany(g=>g.GetProperty("filters").EnumerateArray()).ToArray();
            var ids=terms.Select(t=>t.GetProperty("id").GetString()).ToHashSet();
            if(expectNative){
                Is(ids.SetEquals(family.Ids)&&groups.Single().GetProperty("type").GetString()=="count"&&
                    groups[0].GetProperty("value").GetProperty("min").GetInt32()==1,"Keep unproven alternatives on "+type);
                return;
            }
            Is(terms.Length==1&&ids.SetEquals(["explicit.stat_"+id])&&groups[0].GetProperty("type").GetString()=="and",
                type+" use "+id+" for "+label+" instead got "+string.Join(',',ids));
            if(row.Stat.HasValues){
                var value=terms[0].GetProperty("value");
                Is(value.GetProperty("min").GetDouble()==1&&value.GetProperty("max").GetDouble()==60,type+" manual limits");
            }
            seen.Add(label);
        }
        const string rarity="#% increased Rarity of Items found\nYour other Modifiers to Rarity of Items found do not apply";
        await Case("Gloves","Gravebind","Rope Cuffs",rarity.Replace("#","20"),"1602191394",rarity);
        await Case("Tablet","","Breach Tablet","Map contains an additional Essence","395808938");
        await Case("Tablet","","Ritual Tablet","Map contains an additional Shrine","1468737867");
        await Case("Tablet","","Overseer Tablet","Areas with Powerful Map Bosses contain an additional Essence",
            "2162684861","Map contains an additional Essence");
        await Case("Tablet","","Overseer Tablet","Areas with Powerful Map Bosses contain an additional Shrine",
            "3042527515","Map contains an additional Shrine");
        await Case("Tablet","","Delirium Tablet","Delirium Fog in Map lasts 9 additional seconds before dissipating",
            "3226351972","Delirium Fog in Map lasts # additional seconds before dissipating");
        await Case("Tablet","","Delirium Tablet","Delirium Fog in Map lasts 99 additional seconds before dissipating",
            "3226351972","Delirium Fog in Map lasts # additional seconds before dissipating",true);
        await Case("Waystones","","Waystone (Tier 6)","25% increased Rarity of Items found in Map","2306002879");
        await Case("Amulets","","Gold Amulet","15% increased Rarity of Items found","3917489142");
        await Case("Two Hand Maces","The Hammer of Faith","Giant Maul",
            "Every 10 seconds, gain a random non-damaging Shrine buff for 20 seconds","2879778895");
        await Case("Quarterstaves","Nazir's Judgement","Steelpoint Quarterstaff","Dazes on Hit","2933846633");
        const string blind="Enemies in your Presence are Blinded";
        await Case("Helmets","Sandstorm Visage","Chain Tiara",blind,"1464727508");
        await Case("Helmets","Vestige of Darkness","Tenebrous Crown",blind,"2080373320");
        await Case("Body Armours","Gloomform","Waxed Jacket",blind,"2080373320");
        // The live data already separates both base rarity lines. Both must stay single.
        var missed=TradeFamily.All.Where(r=>!seen.Contains(r.Label)).Select(r=>r.Label).ToArray();
        Is(missed.Length==0,"Unexercised labels: "+string.Join(", ",missed));
        Console.WriteLine($"Paired filter coverage: {seen.Count} labels, {TradeFamily.All.Select(f=>string.Join(',',f.Ids.Order())).Distinct().Count()} candidate sets.");
    }
}
