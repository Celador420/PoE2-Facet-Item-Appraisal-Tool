using System.Text.Json;
using FacetLink;
using Sidekick.Game;
using Sidekick.Game.Parser.Filters.AutoSelect;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Stats;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Game.Stats;
using Sidekick.Modules.Items.FacetLink;
using TradeFilter=Sidekick.Game.Parser.Filters.Types.TradeFilter;

internal static partial class Check
{
    // Use real parsers, category selection, bound defaults and request serialization
    // with an in-memory endpoint. No real account, prices or game actions.
    static async Task ReducedChecks(IServiceProvider services,Func<Item,Task<List<TradeFilter>>> build,
        Func<Item,List<TradeFilter>,Task<string>> serialize){
        int count=0;
        async Task<(Item,List<TradeFilter>,StatFilter)> Case(string cls,string name,string text,string expected,
            double? min,double? max,string second="",string rarity="Magic"){
            string input=$"Item Class: {cls}\r\nRarity: {rarity}\r\n{name}\r\n--------\r\nItem Level: 82\r\n--------\r\n{text}"+
                (second.Length==0?"":"\r\n"+second);
            var item=await PairedItems.Parse(services,input);
            var fields=await build(item);
            StatPlan.OpenEditor(item,fields);
            var controls=StatPlan.Flatten(fields).OfType<StatFilter>().ToArray();
            Is(!controls.Any(r=>r.Checked),name+" wait for manual selection");
            var row=controls.SingleOrDefault(r=>r.Stat.Text==text)??throw new InvalidDataException(
                name+" missing "+text+" got "+string.Join(", ",controls.Select(r=>r.Stat.Text)));
            row.Checked=true;
            var payload=await serialize(item,fields);
            using var doc=JsonDocument.Parse(payload);
            var terms=doc.RootElement.GetProperty("query").GetProperty("stats").EnumerateArray()
                .SelectMany(g=>g.GetProperty("filters").EnumerateArray()).ToArray();
            Is(terms.Length==1&&terms[0].GetProperty("id").GetString()==expected,
                name+" wrong category for "+text+" "+string.Join(" ",terms.Select(t=>t.ToString())));
            var value=terms[0].GetProperty("value");
            double? Value(string k)=>value.TryGetProperty(k,out var n)?n.GetDouble():null;
            Is(row.Min==min&&row.Max==max&&Value("min")==min&&Value("max")==max,
                name+" "+text+" expected "+min+".."+max+" sent "+value);
            count++;
            return (item,fields,row);
        }
        const string avoid="9% chance to Avoid gaining an Affliction";
        const string speed="sanctum.stat_3909654181";
        foreach(var type in new[]{"Coffer","Incense","Vase"})
        foreach(var (prefix,roll) in new[]{("Time-warping",4),("Chronomancy",5),("Temporal",6),("Temporal",7)}){
            var (i,f,row)=await Case("Relics",$"{prefix} {type} Relic of Prestige",
                $"Monsters have {roll}% reduced Attack, Cast and Movement Speed",speed,null,-roll,avoid);
            Is(row.Stat.Category==StatCategory.Sanctum&&row.Stat.Values is [<0],"negative relic row");
            Is(TradeRows.RangeHint(row)?.Contains("Max -"+roll)==true,"negative range hint");
            Brief Pick(double? low,double? high)=>Brief.Error("","") with {Focus=[
                new(row.Stat.Text,"",speed,low,high),new(avoid,"","sanctum.stat_1960517795",9,null)]};
            Is(StatPlan.Create(i,f,Pick(-roll,null))==null&&StatPlan.Create(i,f,Pick(null,roll))==null&&
               StatPlan.Create(i,f,Pick(null,-roll-1))==null,"reject reversed, unsigned and over-tight suggestions");
            var choice=StatPlan.Create(i,f,Pick(null,-roll))??throw new InvalidDataException("Missing two-stat relic option");
            var before=await serialize(i,f);
            choice.Toggle();
            var applied=await serialize(i,f);
            Is(applied.Contains("sanctum.stat_1960517795")&&applied.Contains(speed)&&applied.Contains("\"max\":-"+roll)&&
                !applied.Contains("explicit.stat_3909654181"),"both suggested relic filters serialize");
            choice.Toggle();
            Is(before==await serialize(i,f),"undo exact relic selection");
            row.Min=-7;row.Max=-4;
            StatPlan.OpenEditor(i,f);
            row.Checked=true;
            var terms=await serialize(i,f);
            Is(row.Min==-7&&row.Max==-4&&terms.Contains("\"min\":-7")&&terms.Contains("\"max\":-4"),"manual endpoints retained");
            row.Checked=false;
            StatPlan.OpenEditor(i,f);
            Is(!(await serialize(i,f)).Contains(speed),"unchecked relic stat omitted");
        }
        foreach(string type in new[]{"Urn","Seal"}){
            await Case("Relics",type+" Relic of the Pathfinder","18% reduced Slowing Potency of Debuffs on You","sanctum.stat_978111083",null,-18);
        }
        foreach(var (line,id,amount) in new[]{
            ("Monsters deal 6% reduced Damage","1890519597",-6),
            ("Bosses deal 5% reduced Damage","2207905451",-5),
            ("Rare Monsters deal 5% reduced Damage","199414195",-5),
            ("Traps deal 8% reduced Damage","3554921410",-8),
            ("6% reduced Merchant Prices","3096446459",-6),
            ("Hits against you have 12% reduced Critical Damage Bonus","2948404493",12)})
            await Case("Relics","Coffer Relic of Prestige",line,"sanctum.stat_"+id,amount>0?amount:null,amount<0?amount:null);

        var (item,fields,signed)=await Case("Gloves","Trial Grip\r\nPolished Bracers","20% reduced Attribute Requirements",
            "explicit.stat_3639275092",null,-18,rarity:"Rare");
        var old=signed.Stat;
        var custom=new StatFilter(old,item.Game){Min=-12,Max=null,CustomAutoSelect=new(){Mode=(AutoSelectMode)99}};
        Is(TradeRows.ReductionDefault(custom,item,.10)==custom&&custom.Min==-12&&custom.Max==null,"saved rules preserved");
        var blank=new StatFilter(old,item.Game);
        Is(TradeRows.ReductionDefault(blank,item,.10) is {Min:null,Max:null},"blank range preserved");
        var manual=new StatFilter(old,item.Game){Min=-30,Max=-10};
        Is(TradeRows.ReductionDefault(manual,item,.10) is {Min:-30,Max:-10},"two bounds preserved");
        var uncertain=new Stat(StatCategory.Explicit,old.Text){
            Values=[-20],Definitions=[new(){Text="#% reduced Attribute Requirements",Negate=true,MatchedFuzzily=true,TradeIds=["explicit.stat_3639275092"]}]};
        Is(TradeRows.ReductionDefault(new(uncertain,item.Game){Min=-22},item,.10) is {Min:-22,Max:null},"fuzzy row untouched");
        await Case("Bows","Test Bow\r\nZealot Bow","20% reduced Physical Damage","explicit.stat_1509134228",-22,null,rarity:"Rare");
        await Case("Waystones","Trial Map\r\nWaystone (Tier 6)","20% reduced Pack Size in Map","explicit.stat_2017682521",-22,null,rarity:"Rare");
        await Case("Charms","Amethyst Charm","20% reduced Charges per use","explicit.stat_388617051",null,-18);
        await Case("Charms","Amethyst Charm","20% reduced Duration","explicit.stat_2541588185",-22,null);
        await Case("Life Flasks","Gargantuan Life Flask","20% reduced Duration","explicit.stat_1256719186",-22,null);
        await Case("Life Flasks","Gargantuan Life Flask","20% reduced Amount Recovered","explicit.stat_700317374",-22,null);
        await Case("Quivers","Trial Quiver\r\nTwo-Point Quiver","10% reduced Attack Speed","explicit.stat_681332047",-11,null,rarity:"Rare");
        await Case("Body Armours","Trial Armour\r\nVile Robe","40% reduced Ignite Duration on you","explicit.stat_986397080",36,null,rarity:"Rare");
        await Case("Belts","Trial Belt\r\nHeavy Belt","20% reduced Flask Charges used","explicit.stat_644456512",18,null,rarity:"Rare");
        await Case("Belts","Trial Belt\r\nHeavy Belt","20% reduced Charm Charges used","explicit.stat_1570770415",18,null,rarity:"Rare");
        await Case("Rings","Trial Band\r\nIron Ring","20% reduced Effect of Chill on you","explicit.stat_1478653032",18,null,rarity:"Rare");
        await Case("Jewels","Trial Gem\r\nRuby","20% reduced effect of Curses on you","explicit.stat_3407849389",18,null,rarity:"Rare");
        await Case("Waystones","Trial Map\r\nWaystone (Tier 6)","Players gain 20% reduced Flask Charges","explicit.stat_2549889921",null,22,rarity:"Rare");
        await Case("Rings","Trial Band\r\nIron Ring","20% reduced Duration of Ailments on You","explicit.stat_548070846",null,-18,rarity:"Rare");
        await Case("Crossbows","Trial Crossbow\r\nSturdy Crossbow","20% reduced Reload Speed","explicit.stat_710476746",-22,null,rarity:"Rare");
        await Case("Crossbows","Trial Crossbow\r\nSturdy Crossbow","20% reduced Crossbow Reload Speed","explicit.stat_3192728503",-22,null,rarity:"Rare");
        await Case("Jewels","Trial Gem\r\nRuby","20% reduced Pin duration","explicit.stat_3985867204",-22,-18,rarity:"Rare");
        await Case("Jewels","Trial Gem\r\nRuby","20% reduced Immobilisation buildup","explicit.stat_330530785",-22,-18,rarity:"Rare");
        Is(!Reduction.MatchesTradeWording("#% reduced Duration of Ailments on Beasts","explicit.stat_548070846")
           &&!Reduction.MatchesTradeWording("#% reduced Blind duration","explicit.stat_3985867204"),
           "shared IDs cannot make an unrelated label exact");
        Console.WriteLine($"Reduced modifier requests: {count} constructed item checks passed.");
        AuditReducedCatalogue(item);
    }

    static void AuditReducedCatalogue(Item sample){
        const string data="Vendor/Stock/current/_data/poe2/en/";
        var options=new JsonSerializerOptions{PropertyNameCaseInsensitive=true};
        var source=JsonSerializer.Deserialize<StatDefinition[]>(File.ReadAllText(data+"stats.json"),options)!;
        using var catalogue=JsonDocument.Parse(File.ReadAllText(data+"trade-stats.json"));
        var labels=catalogue.RootElement.EnumerateArray().ToLookup(x=>x.GetProperty("id").GetString()!,x=>x.GetProperty("text").GetString()!);
        int named=0, mapped=0, exact=0, aliases=0, positive=0, negative=0, mixed=0, fuzzy=0, inversions=0;
        var unique=new HashSet<string>();
        var ids=new HashSet<string>();
        foreach(var d in source.Where(d=>d.Text.Contains(" reduced ",StringComparison.OrdinalIgnoreCase))){
            named++;
            if(d.TradeIds is not {Count:>0})continue;
            mapped++;
            unique.Add(d.Text);
            ids.UnionWith(d.TradeIds);
            var line=d.Text.Replace("#","20");
            Is(Reduction.Is(d.Text)&&d.Pattern?.IsMatch(line)==true,"review reduced template "+d.Text);
            var stat=new Stat(StatCategory.Explicit,line){Definitions=[d],Values=[d.Negate?-20:20]};
            var native=new StatFilter(stat,GameType.Poe2){Checked=true,Min=d.Negate?-22:18};
            var row=TradeRows.ReductionDefault(native,sample,.10);
            Is(stat.Values.Single()==(d.Negate?-20:20),"original value unchanged");
            var official=d.TradeIds.SelectMany(id=>labels[id]).Select(x=>x.Split(" (")[0]).Distinct().ToArray();
            var matches=official.Where(x=>string.Equals(x,d.Text,StringComparison.OrdinalIgnoreCase)||
                string.Equals(x,d.Text.Replace(" reduced "," increased "),StringComparison.OrdinalIgnoreCase)).ToArray();
            bool manual=d.MatchedFuzzily&&(matches.Length==0||matches.Length!=official.Length);
            if(manual){
                fuzzy++;
                Is(ReferenceEquals(native,row)&&row.Min==(d.Negate?-22:18)&&row.Max==null,
                   "preserve unsupported fuzzy controls "+d.Text);
            }else if(matches.Length>0){
                exact++;
                var sign=matches[0].Contains(" reduced ",StringComparison.OrdinalIgnoreCase)?1:-1;
                Is(row.Stat.Values[0]==sign*20,"catalogue sign mismatch "+d.Text);
                if(sign==1)positive++;else negative++;
            }else aliases++;
            var q=new Query();
            row.PrepareTradeRequest(q,sample);
            var terms=q.Stats.SelectMany(x=>x.Filters).ToArray();
            var signs=official.Select(x=>x.Contains(" reduced ",StringComparison.OrdinalIgnoreCase)?1:
                x.Contains(" increased ",StringComparison.OrdinalIgnoreCase)?-1:0).Distinct().ToArray();
            if(!manual&&signs is [1] or [-1]){
                if(signs[0]!=(d.Negate?-1:1))inversions++;
                Is(row.Stat.Values[0]==signs[0]*20,"numeric sign for "+d.Text);
                var dir=Reduction.Preference(d.Text)*signs[0];
                Is(row.Min==(dir<0?(double?)null:signs[0]>0?18:-22)&&
                   row.Max==(dir>0?(double?)null:signs[0]>0?22:-18),"direction or two-sided range for "+d.Text);
            }else if(!manual){
                Is(row.Min==null&&row.Max==null,"unrelated or mixed forms use no numeric default");
                mixed++;
            }
            Is(terms.Length>0&&terms.All(x=>d.TradeIds.Contains(x.Id!)&&x.Value?.Min==row.Min&&x.Value?.Max==row.Max),
                "serialized bounds and IDs "+d.Text);
            Is(!(row.Min>row.Max)&&(!row.Min.HasValue||!row.Max.HasValue||Math.Sign(row.Min.Value)==Math.Sign(row.Max.Value)),
                "ordered range "+d.Text);
        }
        Console.WriteLine($"Reduction audit: {named} definitions, {mapped} searchable, {unique.Count} labels, {ids.Count} IDs, "+
            $"{exact} direct text matches ({positive} positive, {negative} negative), {aliases} native aliases, {fuzzy} fuzzy left manual, "+
            $"{inversions} sign corrections, {mixed} with no automatic range.");
        Is(mapped>950&&exact>500&&positive>0&&negative>0,"full English trade data exercised");
    }
}
