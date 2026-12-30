using FacetLink;
using Sidekick.Game;
using Sidekick.Game.ItemClasses;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Properties.Definitions;
using Sidekick.Game.Parser.Stats;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Game.Parser.Trade.Requests.Filters;
using TradeFilter=Sidekick.Game.Parser.Filters.Types.TradeFilter;
namespace Sidekick.Modules.Items.FacetLink;

// Apply a reversible choice to a single item, only on explicit opt-in or in the quick scope.
// No price request or saved settings. Resolve by ID using Sidekick's own in-memory filter model.
public sealed class StatPlan
{
    private sealed record Choice(TradeFilter Filter,Comparison Cue);
    private readonly TradeFilter[] fields;
    private readonly List<(TradeFilter Field,int Minimum)> totals=[];
    private TriStatePropertyFilter[] origins=[];
    private ItemClassFilter? across;
    private TradeFilter[] narrow=[];
    internal bool AcrossGloves=>across!=null;
    internal int TotalCount=>totals.Count;
    // The local damage roll has already been replaced by a total in Facet.
    // Send it as a native property only when its class and units match. Never
    // overwrite a manually enabled range. Undo restores even unchecked ranges.
    internal bool IncludeTotals(List<TradeFilter> filters,Brief reply){
        if(reply.Totals is not {Length:>0} requests)return true;
        if(requests.Length>5||requests.Select(x=>x.Property).Distinct().Count()!=requests.Length)return false;
        var controls=Flatten(filters).ToList();
        var changes=new List<(TradeFilter,int)>();
        foreach(var request in requests){
            TradeFilter? control=request.Property switch{
                "pdps"=>controls.OfType<PhysicalDpsFilter>().SingleOrDefault(),
                "edps"=>controls.OfType<ElementalDpsFilter>().SingleOrDefault(),
                "ar"=>controls.OfType<ArmourFilter>().SingleOrDefault(),
                "ev"=>controls.OfType<EvasionRatingFilter>().SingleOrDefault(),
                "es"=>controls.OfType<EnergyShieldFilter>().SingleOrDefault(),
                _=>null
            };
            var min=request.Minimum;
            double actual=control switch{
                IntPropertyFilter i=>i.Value,
                DoublePropertyFilter d=>d.Value,
                _=>0
            };
            if(control==null||!double.IsFinite(actual)||min<=0||min>actual+1||min<actual*.60)return false;
            changes.Add((control,min));
        }
        totals.AddRange(changes);
        return true;
    }
    private readonly Choice[] chosen;
    private readonly ExpandableFilter[] groups;
    private Action? restore;
    internal int Count=>chosen.Length;
    internal bool Applied=>restore!=null;
    private StatPlan(TradeFilter[] all,Choice[] choices){
        fields=all.Where(f=>f is StatFilter or PseudoFilter).ToArray();
        chosen=choices;
        groups=all.OfType<ExpandableFilter>().Where(g=>Flatten(g.Filters).Any(x=>choices.Any(c=>c.Filter==x))).ToArray();
    }
    // Each pair has been checked against the ordinary PoE 2 pools and trade definitions.
    // Never choose an ID just because it comes first or the item has an armour property.
    private static readonly (string Local,string Global)[] LocalPairs=[
        ("3484657501","809229260"), ("4052037485","3489782002"), ("53045048","2144192055"),
        ("1062208444","2866361420"), ("124859000","2106365538"),
        ("691932474","803737631"), ("210067635","681332047"), ("2375316951","587431675")
    ];
    // Collapse identical text only when Facet matched the exact base, tier, affix and value,
    // and Sidekick independently supplied exactly the known pair. Keep the original Stat
    // and shared definitions intact. This also covers rows outside the suggested comparison.
    internal static bool ResolveRolls(Item item,List<TradeFilter> filters,Brief answer){
        if(answer.Caution!=null||answer.Resolved is not {Length:>0 and <=12} rolls||
           answer.Basis is not {Limit:null,Jewel:false,Catalyst:false} basis||item.Game!=GameType.Poe2||
           item.Properties.Unidentified||item.Properties.Rarity is not (Rarity.Rare or Rarity.Magic)||
           item.Properties.Rarity.ToString()!=basis.Rarity||item.TradeItem?.Type!=basis.Base||
           string.IsNullOrEmpty(basis.Base)||item.Properties.Rarity==Rarity.Rare&&(item.Type!=basis.Base||item.Name!=answer.Name))return false;
        if(basis.State is not {} state||state.Corrupted!=item.Properties.Corrupted||state.Fractured!=item.Properties.Fractured||
           state.Desecrated!=item.Properties.Desecrated||item.Properties.TwiceCorrupted||item.Properties.Mirrored||
           state.Ward!=item.Properties.RunicWard||state.HasRunes!=item.Stats.Any(s=>s.Category==StatCategory.Rune))return false;
        var changed=false;
        var all=Flatten(filters).OfType<StatFilter>().ToArray();
        void Visit(List<TradeFilter> list){
            for(int k=0;k<list.Count;k++){
                if(list[k] is ExpandableFilter group){Visit(group.Filters);continue;}
                if(list[k] is not StatFilter row||row.Stat is not {Category:StatCategory.Explicit,HasTradeSupport:true} s||
                   s.Values is not [var value]||!double.IsFinite(value)||value<=0||s.Definitions.Count==0||
                   s.Definitions.Any(d=>d.MatchedFuzzily||d.Negate)||string.IsNullOrWhiteSpace(s.Text))continue;
                var ids=s.Definitions.SelectMany(d=>d.TradeIds??[]).Where(id=>id.StartsWith("explicit.",StringComparison.Ordinal)).ToHashSet();
                if(ids.Count!=2||!LocalPairs.Any(pair=>ids.Contains("explicit.stat_"+pair.Local)&&ids.Contains("explicit.stat_"+pair.Global)))continue;
                var matches=rolls.Where(r=>r.Value==value&&ids.Contains(r.StatId)&&
                    string.Equals(r.Label.Trim(),s.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
                if(matches.Length!=1||all.Count(other=>other.Stat.Category==s.Category&&
                    other.Stat.Definitions.Any(d=>d.TradeIds?.Contains(matches[0].StatId)==true))!=1)continue;
                var id=matches[0].StatId;
                var defs=s.Definitions.Where(d=>d.TradeIds?.Contains(id)==true).ToArray();
                if(defs.Length!=1)continue;
                var def=defs[0];
                var copy=new Stat(s.Category,s.Text){
                    BlockIndex=s.BlockIndex,LineIndex=s.LineIndex,Values=[..s.Values],
                    Definitions=[new(){Text=def.Text,TradeIds=[id],Value=def.Value,Lines=def.Lines}]
                };
                var exact=new StatFilter(copy,item.Game){Checked=true,Min=row.Min,Max=row.Max,UsePrimaryCategory=row.UsePrimaryCategory};
                var query=new Query();
                exact.PrepareTradeRequest(query,item);
                if(query.Stats is not [{Type:StatType.And,Filters:[var term]}]||term.Id!=id||
                   term.Value?.Min!=row.Min||term.Value?.Max!=row.Max)continue;
                exact.Checked=row.Checked;
                list[k]=exact;
                changed=true;
            }
        }
        Visit(filters);
        return changed;
    }
    // The same wording may exist as an equipment stat and a Sanctum stat.
    // A replacement belongs only to this relic's editor, never to the shared
    // provider definition or a future pair of gloves with that defence roll.
    internal static void ResolveClassStats(Item item,List<TradeFilter> filters){
        bool gloves=item.ItemClass?.Type==ItemClass.Gloves;
        if(item.Game!=GameType.Poe2||(!gloves&&item.ItemClass?.Type!=ItemClass.SanctumRelic)||
           item.Properties.Rarity is not (Rarity.Magic or Rarity.Rare))return;
        for(int k=0;k<filters.Count;k++){
            if(filters[k] is ExpandableFilter group){ResolveClassStats(item,group.Filters);continue;}
            if(filters[k] is not StatFilter row||row.Stat is not {HasTradeSupport:true,Category:StatCategory.Explicit} s||
               s.Definitions.Count==0||s.Definitions.Any(d=>d.MatchedFuzzily||d.Negate))continue;
            // A native "one of" on gloves otherwise also sends weapon-local
            // attack speed (210067635). Resolve this known pair only.
            if(gloves){
                var activeIds=s.Definitions.SelectMany(d=>d.TradeIds??[]).Where(t=>t.StartsWith("explicit.stat_",StringComparison.Ordinal)).ToHashSet();
                if(!activeIds.SetEquals(["explicit.stat_681332047","explicit.stat_210067635"]))continue;
            }
            var candidates=s.Definitions.SelectMany(d=>(d.TradeIds??[]).Where(id=>gloves?id=="explicit.stat_681332047":id.StartsWith("sanctum.stat_",StringComparison.Ordinal))
                .Select(id=>(d,id))).ToArray();
            if(candidates.Length!=1)continue;
            var (definition,statId)=candidates[0];
            if(!gloves&&!System.Text.RegularExpressions.Regex.IsMatch(statId,@"\Asanctum\.stat_[0-9]+\z"))continue;
            var stat=new Stat(gloves?StatCategory.Explicit:StatCategory.Sanctum,s.Text){
                BlockIndex=s.BlockIndex,LineIndex=s.LineIndex,Values=[..s.Values],
                Definitions=[new(){Text=definition.Text,TradeIds=[statId],Value=definition.Value,Lines=definition.Lines}]
            };
            var exact=new StatFilter(stat,item.Game){Min=row.Min,Max=row.Max,Checked=true,UsePrimaryCategory=true};
            var probe=new Query();
            exact.PrepareTradeRequest(probe,item);
            var ids=probe.Stats.SelectMany(g=>g.Filters).ToArray();
            if(ids.Length!=1||ids[0].Id!=statId)continue;
            exact.Checked=row.Checked;
            filters[k]=exact;
        }
    }
    // Drop even Sidekick's default stat-category checks (such as fractured stats)
    // in the paired PoE 2 editor only. Keep the saved profile and non-stat preferences.
    internal static void OpenEditor(Item item,List<TradeFilter> filters){
        if(!FacetSession.Connected||item.Game!=GameType.Poe2)return;
        ResolveClassStats(item,filters);
        foreach(var field in Flatten(filters))
            if(field is StatFilter or PseudoFilter)field.Checked=false;
    }
    internal static IEnumerable<TradeFilter> Flatten(IEnumerable<TradeFilter> roots){
        foreach(var entry in roots){
            yield return entry;
            if(entry is ExpandableFilter group)
                foreach(var nested in Flatten(group.Filters))yield return nested;
        }
    }
    // For catalyst jewellery Facet can name the important affixes but cannot
    // reconstruct the unboosted roll. Use only a single exact native definition
    // and the values Sidekick actually put in its own stat controls.
    internal static Brief ForItem(Item item,Brief reply){
        if(Spirit.Applies(item))return Spirit.Identify(item,reply);
        if(reply.Basis is not {Catalyst:true, Limit:null, NativeStats.Length:>=2} basis||
           reply.Focus.Length!=0||reply.Caution!=null||item.Game!=GameType.Poe2||
           item.Properties.Rarity!=Rarity.Rare||item.Properties.Unidentified||
           !string.Equals(item.Type,basis.Base,StringComparison.OrdinalIgnoreCase))return reply;
        var cues=new List<Comparison>();
        foreach(string id in basis.NativeStats){
            var rows=item.Stats.Where(s=>s.Category==StatCategory.Explicit&&s.HasTradeSupport&&s.HasValues&&
                s.Definitions.Count==1&&!s.Definitions[0].MatchedFuzzily&&s.Definitions[0].TradeIds?.Contains(id)==true).ToArray();
            if(rows.Length!=1)return reply;
            var stat=rows[0];
            if(stat.Values.Any(v=>!double.IsFinite(v)||v<=0||v>100000)||stat.Values.Count is <1 or >2||
                stat.Values.Count==2&&!stat.Text.StartsWith("Adds ",StringComparison.OrdinalIgnoreCase))return reply;
            double v=stat.AverageValue;
            double min=stat.Values.Count==2||v!=Math.Floor(v)?Math.Round(v*.9,2):Math.Max(1,Math.Floor(v*.9));
            if(min<=0)return reply;
            cues.Add(new(stat.Text,"Min "+min.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture),id,min,null));
        }
        return reply with {Focus=cues.ToArray()};
    }
    private static bool Exact(StatFilter row,Item item,Comparison cue,bool nativeRange){
        var s=row.Stat;
        bool relic=cue.StatId.StartsWith("sanctum.stat_",StringComparison.Ordinal);
        if(!s.HasTradeSupport||s.Category!=(relic?StatCategory.Sanctum:StatCategory.Explicit)||s.Definitions.Count==0||
           s.Definitions.Any(d=>d.MatchedFuzzily||d.TradeIds?.Any(t=>t.Contains('#'))==true))return false;
        if(!s.Definitions.Any(d=>d.TradeIds?.Contains(cue.StatId)==true))return false;
        var added=s.Values is [>0,>0]&&s.Values[1]>=s.Values[0]&&
            s.Text.StartsWith("Adds ",StringComparison.OrdinalIgnoreCase)&&
            string.Equals(s.Text.Trim(),cue.Label.Trim(),StringComparison.OrdinalIgnoreCase)&&
            (nativeRange||item.ItemClass?.Type==ItemClass.Gloves&&s.Text.EndsWith(" damage to Attacks",StringComparison.OrdinalIgnoreCase)&&
                cue.Maximum==null&&cue.Minimum==Math.Round(s.AverageValue*.90,2));
        if((cue.Minimum!=null||cue.Maximum!=null)&&(!s.HasValues||s.Values.Count!=1&&!added))return false;
        var probe=new StatFilter(s,item.Game){Checked=true,Min=cue.Minimum,Max=cue.Maximum};
        var q=new Query();
        probe.PrepareTradeRequest(q,item);
        if(q.Stats.Count!=1)return false;
        var group=q.Stats[0];
        if(group.Filters.Count(x=>x.Id==cue.StatId)!=1||
           group.Filters.Any(f=>f.Value is not {Option:null} v||v.Min!=cue.Minimum||v.Max!=cue.Maximum))return false;
        if(group.Type==StatType.And)return group.Filters.Count==1;
        // One displayed line may have local and global IDs. Sidekick expresses this
        // as a one-of set. Keep that row's native meaning when the full text,
        // numeric roll, single exact definition and requested ID all agree.
        return !relic&&group.Type==StatType.Count&&group.Value?.Min==1&&s.Definitions.Count==1&&
            group.Filters.All(f=>f.Id?.StartsWith("explicit.stat_",StringComparison.Ordinal)==true)&&
            string.Equals(s.Text.Trim(),cue.Label.Trim(),StringComparison.OrdinalIgnoreCase);
    }
    internal static StatPlan? Create(Item item,List<TradeFilter> filters,Brief reply,bool editor=true){
        var focus=reply.Focus;
        if(item.Game!=GameType.Poe2||focus.Length is 0 or >4||reply.Caution!=null||
           focus.Select(c=>c.StatId).Distinct(StringComparer.Ordinal).Count()!=focus.Length)return null;
        var all=Flatten(filters).ToArray();
        var choices=new List<Choice>();
        foreach(var cue in focus){
            if(cue.Total!=null){
                if(cue.Total is not >0||cue.Minimum is not >0||cue.Minimum>cue.Total||cue.Maximum!=null||
                   EffectiveStats.Read(item.Stats.Where(s=>s.Category is StatCategory.Implicit or StatCategory.Explicit or
                       StatCategory.Crafted or StatCategory.Desecrated or StatCategory.Fractured).Select(s=>s.Text)).Get(cue.StatId)!=cue.Total)return null;
                var matching=all.OfType<PseudoFilter>().Where(f=>f.Stat.Id==cue.StatId&&f.Stat.Value==cue.Total).ToArray();
                if(matching.Length!=1)return null;
                var query=new Query();
                new PseudoFilter(matching[0].Stat){Checked=true,Min=cue.Minimum,Max=null}.PrepareTradeRequest(query,item);
                var terms=query.Stats.SelectMany(g=>g.Filters).ToArray();
                if(terms.Length!=1||terms[0].Id!=cue.StatId||terms[0].Value?.Min!=cue.Minimum||terms[0].Value?.Max!=null)return null;
                choices.Add(new Choice(matching[0],cue));
                continue;
            }
            if(!cue.StatId.StartsWith("explicit.stat_",StringComparison.Ordinal)&&!cue.StatId.StartsWith("sanctum.stat_",StringComparison.Ordinal))return null;
            var hits=all.OfType<StatFilter>().Where(f=>Exact(f,item,cue,reply.Basis?.Catalyst==true)).ToArray();
            if(hits.Length!=1||choices.Any(c=>c.Filter==hits[0]))return null;
            if((cue.Combined||reply.CatalogueNotice!=null)&&!string.Equals(hits[0].Stat.Text.Trim(),cue.Label.Trim(),StringComparison.OrdinalIgnoreCase))return null;
            choices.Add(new Choice(hits[0],cue));
        }
        var plan=new StatPlan(all,choices.ToArray());
        if(editor&&reply.Gear?.Advice is {AcrossGloves:true}){
            var classes=all.OfType<ItemClassFilter>().ToArray();
            if(item.ItemClass?.Type!=ItemClass.Gloves||item.Properties.Rarity!=Rarity.Rare||
               classes.Length!=1||classes[0].BaseType!=item.TradeItem?.Type||reply.Basis?.Base!=classes[0].BaseType||
               focus.Length!=3||!focus.All(c=>c.Minimum>0&&c.Maximum==null))return null;
            plan.across=classes[0];
            plan.narrow=all.Where(x=>x is ItemLevelFilter or EvasionRatingFilter or ArmourFilter or EnergyShieldFilter).ToArray();
        }
        // Compare equipped value first. A coincidental fracture or desecration
        // must not make all other equipped alternatives disappear. Keep
        // corruption, the actual base and every manually chosen range intact.
        if(reply.Basis is {Rarity:"Rare",Jewel:false,State:{} state})
            plan.origins=all.OfType<TriStatePropertyFilter>().Where(x=>
                x.Checked==true&&(x is FracturedFilter&&state.Fractured||x is DesecratedFilter&&state.Desecrated)).ToArray();
        return plan;
    }
    internal void Toggle(){
        if(restore!=null){restore();restore=null;return;}
        var checks=fields.Concat(groups).Concat(narrow).Concat(across==null?[]:new TradeFilter[]{across}).Concat(totals.Select(x=>x.Field)).Select(f=>(f,f.Checked)).ToArray();
        var states=origins.Select(f=>(f,f.Checked)).ToArray();
        var integers=totals.Select(x=>x.Field).OfType<IntPropertyFilter>().Select(f=>(f,f.Min,f.Max)).ToArray();
        var doubles=totals.Select(x=>x.Field).OfType<DoublePropertyFilter>().Select(f=>(f,f.Min,f.Max)).ToArray();
        var rolls=fields.OfType<StatFilter>().Select(f=>(f,f.Min,f.Max)).ToArray();
        var pseudos=fields.OfType<PseudoFilter>().Select(f=>(f,f.Min,f.Max)).ToArray();
        restore=()=>{
            foreach(var x in checks)x.f.Checked=x.Checked;
            foreach(var x in states)x.f.Checked=x.Checked;
            foreach(var x in integers){x.f.Min=x.Min;x.f.Max=x.Max;}
            foreach(var x in doubles){x.f.Min=x.Min;x.f.Max=x.Max;}
            foreach(var x in rolls){x.f.Min=x.Min;x.f.Max=x.Max;}
            foreach(var x in pseudos){x.f.Min=x.Min;x.f.Max=x.Max;}
        };
        foreach(var (f,min) in totals){
            // A player can enable or edit a range while the brief is still arriving.
            if(f.Checked)continue;
            if(f is IntPropertyFilter i){i.Min=min;i.Max=null;}
            if(f is DoublePropertyFilter d){d.Min=min;d.Max=null;}
            f.Checked=true;
        }
        if(across!=null)across.Checked=true;
        foreach(var f in narrow)f.Checked=false;
        foreach(var f in fields)f.Checked=false;
        foreach(var f in origins)f.Checked=null;
        foreach(var g in groups)g.Checked=true;
        foreach(var c in chosen){
            if(c.Filter is StatFilter s){s.Min=c.Cue.Minimum;s.Max=c.Cue.Maximum;}
            else if(c.Filter is PseudoFilter p){p.Min=c.Cue.Minimum;p.Max=c.Cue.Maximum;}
            c.Filter.Checked=true;
        }
    }
}
