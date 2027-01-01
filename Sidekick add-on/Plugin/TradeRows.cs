using FacetLink;
using Sidekick.Game;
using Sidekick.Game.ItemClasses;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Stats;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Game.Parser.Trade.Requests.Filters;
using TradeFilter=Sidekick.Game.Parser.Filters.Types.TradeFilter;
namespace Sidekick.Modules.Items.FacetLink;

// One checked line can generate several API terms. Replace a row only when
// the independent evidence and the complete set of native alternatives agree.
// Never mutate the parsed item, a shared definition or a settings object.
internal static partial class TradeRows
{
    // A narrowed filter is still the same line on this exact item. Evidence
    // compares those references so that an unrelated extra roll is detected.
    private sealed class ResolvedStat(Stat source,StatCategory category):Stat(category,source.Text){
        internal Stat Original {get;}=source;
    }
    internal static Stat Original(Stat stat)=>stat is ResolvedStat copy?copy.Original:stat;

    private static bool SameItem(Item item,Brief reply){
        if(reply.Caution!=null||reply.Resolved is not {Length:>0 and <=12}||
           reply.Identity is not {Base.Length:>0,Level:>0} s||item.TradeItem?.Type!=s.Base||
           item.Properties.ItemLevel!=s.Level||s.Rarity!=item.Properties.Rarity.ToString()||
           item.Properties.TwiceCorrupted||item.Properties.Mirrored||
           s.Corrupted!=item.Properties.Corrupted||s.Fractured!=item.Properties.Fractured||
           s.Desecrated!=item.Properties.Desecrated||s.Ward!=item.Properties.RunicWard||
           s.Runes!=item.Stats.Any(x=>x.Category==StatCategory.Rune))return false;
        if(s.Rarity!="Magic"&&(item.Type!=s.Base||item.Name!=reply.Name))return false;
        if(s.Rarity=="Unique"&&item.TradeItem.Name!=item.Name)return false;
        if(reply.Basis is {} basis){
            if(basis.Limit!=null||basis.Catalyst!=(s.CatalystLine!=null)||basis.Base!=s.Base||basis.Rarity!=s.Rarity||
               basis.Jewel!=(s.Kind=="Jewel")||basis.State is not {} state||
               state.Corrupted!=s.Corrupted||state.Fractured!=s.Fractured||state.Ward!=s.Ward||
               state.Desecrated!=s.Desecrated||state.HasRunes!=s.Runes)return false;
            if(s.Kind is "Ring" or "Amulet"){
                var quality=item.Text.Text.ReplaceLineEndings("\n").Split('\n').Where(x=>x.StartsWith("Quality (",StringComparison.Ordinal)).ToArray();
                if(quality.Length>1||quality.FirstOrDefault()!=s.CatalystLine)return false;
            }else if(basis.Catalyst)return false;
        }else if(s.Kind is not ("Charm" or "Flask"))return false;
        return s.Kind switch{
            "Charm"=>item.ItemClass?.Type==ItemClass.Charms,
            "Jewel"=>item.ItemClass?.Type==ItemClass.Jewel,
            "Flask"=>item.ItemClass?.Type is ItemClass.LifeFlask or ItemClass.ManaFlask or ItemClass.Flask,
            "Shield"=>item.ItemClass?.Type is ItemClass.Shield or ItemClass.Buckler,
            "Quarterstaff"=>item.ItemClass?.Type==ItemClass.Warstaff,
            _=>item.ItemClass?.Type.ToString()==s.Kind.Replace(" ","")
        };
    }

    internal static bool Resolve(Item item,List<TradeFilter> filters,Brief? answer){
        if(item.Game!=GameType.Poe2||item.ItemClass==null||item.Properties.Unidentified||
           item.Properties.Rarity is not (Rarity.Magic or Rarity.Rare or Rarity.Unique)||
           answer!=null&&!SameItem(item,answer))return false;
        var all=StatPlan.Flatten(filters).OfType<StatFilter>().ToArray();
        var changed=false;
        void Visit(List<TradeFilter> list){
            for(int k=0;k<list.Count;k++){
                if(list[k] is ExpandableFilter g){Visit(g.Filters);continue;}
                if(list[k] is not StatFilter row||row.Stat is not {Category:StatCategory.Explicit,HasTradeSupport:true} s||
                   s.Definitions.Count==0||string.IsNullOrWhiteSpace(s.Text)||
                   s.Definitions.Any(d=>d.MatchedFuzzily||d.Negate&&!Reduction.Is(d.Text)||d.TradeIds is not {Count:>0})||
                   s.Values.Any(v=>!double.IsFinite(v)))continue;
                if(s.Definitions.Any(d=>d.Negate)&&
                   (s.Values is not [<0]||s.Definitions.Any(d=>!d.Negate||d.Pattern?.IsMatch(s.Text)!=true)))continue;
                var candidates=s.Definitions.SelectMany(d=>d.TradeIds!).Distinct().ToArray();
                var ids=candidates.Where(id=>id.StartsWith("explicit.",StringComparison.Ordinal)).ToHashSet();
                bool relic=answer==null&&item.ItemClass.Type==ItemClass.SanctumRelic&&item.Properties.Rarity!=Rarity.Unique;
                string? id;
                if(relic){
                    var scoped=candidates.Where(x=>x.StartsWith("sanctum.",StringComparison.Ordinal)).ToArray();
                    if(scoped is not [var single]||!System.Text.RegularExpressions.Regex.IsMatch(single,@"\Asanctum\.stat_[0-9]+\z"))continue;
                    id=single;
                }else{
                    var family=TradeFamily.Match(s.Definitions[0].Text,ids);
                    if(family==null||s.Definitions.Any(d=>!family.Accepts(d.Text))||candidates.Any(t=>t.Contains('#')))continue;
                    if(answer==null)id=Intrinsic(item,s,family);
                    else{
                        if(s.Values.Count!=1||s.Values[0]==0||s.Values[0]<0&&!s.Definitions.All(d=>d.Negate))continue;
                        var matches=answer.Resolved!.Where(r=>r.Value==Math.Abs(s.Values[0])&&ids.Contains(r.StatId)&&
                            string.Equals(r.Label.Trim(),s.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
                        id=matches.Length==1?matches[0].StatId:null;
                    }
                    if(id==null||!ids.Contains(id)||all.Count(other=>other.Stat.Category==s.Category&&
                        other.Stat.Definitions.Any(d=>d.TradeIds?.Any(ids.Contains)==true))!=1)continue;
                }
                if(Copy(item,row,id,relic,ids) is not {} exact)continue;
                list[k]=exact;
                changed=true;
            }
        }
        Visit(filters);
        return changed;
    }

    private static StatFilter? Copy(Item item,StatFilter row,string id,bool relic,HashSet<string> ids){
        var s=row.Stat;
        var defs=s.Definitions.Where(d=>d.TradeIds!.Contains(id)).ToArray();
        if(defs.Length==0)return null;
        var def=defs[0];
        if(defs.Length>1){
            // The same tablet line can be parsed twice, as Map and Area.
            // Accept only this spelling alias, never two different meanings.
            if(relic||item.ItemClass?.Type!=ItemClass.Tablet||defs.Length!=2||
               defs[0].Text==defs[1].Text||defs[0].Text.Replace("Area","Map")!=defs[1].Text.Replace("Area","Map")||
               defs.Any(d=>d.Value!=def.Value||d.Lines!=def.Lines||d.Pattern?.IsMatch(s.Text)!=true))return null;
        }
        var stat=new ResolvedStat(Original(s),relic?StatCategory.Sanctum:s.Category){
            LineIndex=s.LineIndex,BlockIndex=s.BlockIndex,Values=[..s.Values],
            Definitions=[new(){Text=def.Text,TradeIds=[id],Lines=def.Lines,Value=def.Value,Negate=def.Negate,
                Pattern=def.Pattern,AnnointRecipeIngredientIds=def.AnnointRecipeIngredientIds}]
        };
        var exact=new StatFilter(stat,item.Game){
            Checked=true,Min=row.Min,Max=row.Max,UsePrimaryCategory=relic||row.UsePrimaryCategory,
            Text=row.Text,Hint=row.Hint,Augmented=row.Augmented,AutoSelectSettingKey=row.AutoSelectSettingKey,
            CustomAutoSelect=row.CustomAutoSelect,DefaultAutoSelect=row.DefaultAutoSelect
        };
        // Compare what this exact native SDK will serialize, including fixed
        // values and ranges. Never drop an option or infer a numeric threshold.
        var native=new StatFilter(s,item.Game){Checked=true,Min=row.Min,Max=row.Max,UsePrimaryCategory=row.UsePrimaryCategory};
        var before=new Query();native.PrepareTradeRequest(before,item);
        var after=new Query();exact.PrepareTradeRequest(after,item);
        if(after.Stats is not [{Type:StatType.And,Filters:[var term]}]||term.Id!=id)return null;
        if(!relic&&(before.Stats is not [{Type:StatType.Count,Value.Min:1,Value.Max:null} group]||
            !ids.SetEquals(group.Filters.Select(t=>t.Id??""))||group.Filters.Any(t=>t.Value?.Option!=null||
              t.Value?.Min!=term.Value?.Min||t.Value?.Max!=term.Value?.Max)))return null;
        exact.Checked=row.Checked;
        return exact;
    }

    // These cases are determined by exact native definitions or fixed effects.
    // A base can roll several different versions of the same text. Ordinary
    // gear, jewels and charms otherwise wait for Facet's verified pool match.
    internal static string? Intrinsic(Item item,Stat s,TradeFamily family){
        var kind=item.ItemClass!.Type;
        var name=item.TradeItem?.Type;
        var rarity=item.Properties.Rarity;
        if(string.IsNullOrWhiteSpace(name)||item.Properties.TwiceCorrupted||item.Properties.Mirrored||
           rarity!=Rarity.Magic&&item.Type!=name)return null;
        var def=s.Definitions[0];
        if(def.Pattern!=null&&!def.Pattern.IsMatch(s.Text))return null;
        double? roll=s.Values.Count switch{0=>def.Value,1=>s.Values[0],_=>null};
        if(s.Values.Count>1||roll!=null&&!double.IsFinite(roll.Value))return null;
        if(def.Negate&&roll<0&&Reduction.Is(def.Text)){
            // Restrict only when the item itself identifies the meaning.
            if(family.Label=="#% increased Duration"){
                if(kind==ItemClass.Charms)return "explicit.stat_2541588185";
                if(kind is ItemClass.LifeFlask or ItemClass.ManaFlask)return "explicit.stat_1256719186";
            }
            if(family.Label=="#% increased Attack Speed"&&kind is ItemClass.Gloves or ItemClass.Quiver)
                return "explicit.stat_681332047";
            return null;
        }
        if(roll<=0)return null;
        var label=family.Label;
        if(kind==ItemClass.Gloves&&rarity!=Rarity.Unique&&label=="#% increased Attack Speed"&&roll>0)
            return "explicit.stat_681332047";
        if(rarity==Rarity.Unique){
            if(item.Name==null||item.TradeItem!.Name!=item.Name||item.Properties.Corrupted)return null;
            var match=(kind,item.Name,name,label) switch{
                (ItemClass.Helmet,"Sandstorm Visage","Chain Tiara","Enemies in your Presence are Blinded")=>"1464727508",
                (ItemClass.Helmet,"Vestige of Darkness","Tenebrous Crown","Enemies in your Presence are Blinded") or
                (ItemClass.BodyArmour,"Gloomform","Waxed Jacket","Enemies in your Presence are Blinded")=>"2080373320",
                (ItemClass.TwoHandMace,"The Hammer of Faith","Giant Maul",
                    "Every 10 seconds, gain a random non-damaging Shrine buff for 20 seconds")=>"2879778895",
                (ItemClass.Warstaff,"Nazir's Judgement","Steelpoint Quarterstaff","Dazes on Hit")
                    when s.Text=="Dazes on Hit"&&roll==100=>"2933846633",
                (ItemClass.Gloves,"Gravebind","Rope Cuffs",_) when family.First=="2261942307"&&roll==20=>"1602191394",
                (ItemClass.BodyArmour,"Loreweave","Ornate Ringmail",_) when family.First=="2261942307"&&roll>0=>"2261942307",
                _=>null
            };
            return match==null?null:TradeFamily.Prefix+match;
        }
        if(kind==ItemClass.Map&&label=="#% increased Rarity of Items found in Map"&&roll>0)return "explicit.stat_2306002879";
        if(kind!=ItemClass.Tablet||item.Properties.Corrupted||name is not ("Breach Tablet" or "Expedition Tablet" or
            "Delirium Tablet" or "Ritual Tablet" or "Irradiated Tablet" or "Overseer Tablet" or "Abyss Tablet" or "Temple Tablet"))return null;
        if(label=="Delirium Fog in Map lasts # additional seconds before dissipating")
            return name=="Delirium Tablet"&&roll is >=6 and <=12?"explicit.stat_3226351972":null;
        if(label is "#% increased Rarity of Items found" or "#% increased Rarity of Items found in Map")
            return roll>0?"explicit.stat_2306002879":null;
        if(label is not ("Map contains an additional Essence" or "Map contains an additional Shrine"))return null;
        // Boss and ordinary effects can coexist on the same tablet. The name
        // alone never proves the boss version of a generic one-count line.
        var boss=def.Text.StartsWith("Areas with ",StringComparison.Ordinal);
        if(boss)return name=="Overseer Tablet"&&roll is 1 or 2?TradeFamily.Prefix+family.First:null;
        return roll==1?TradeFamily.Prefix+family.Second:null;
    }
}
