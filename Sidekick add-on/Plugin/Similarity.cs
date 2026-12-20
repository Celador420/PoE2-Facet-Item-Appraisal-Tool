using FacetLink;
using Sidekick.Apis.Poe.Trade.Models;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Stats;
using Sidekick.Game.Providers.Extensions;

namespace Sidekick.Modules.Items.FacetLink;

internal static partial class AskEvidence
{
    // The trade API's extended defence block omits Ward. Require its own
    // displayed property instead of guessing it from the evasion total.
    static bool WardMatches(Item item,ApiItem row){
        var ward=item.Properties.RunicWard;
        var seen=row.Properties?.Where(p=>Eq(p.Name?.RemoveSquareBrackets(),"Runic Ward")).ToList();
        if(ward<=0)return seen is not {Count:>0};
        return seen is {Count:1}&&seen[0].Values?.FirstOrDefault() is {Count:>0} values&&
            int.TryParse(values[0].ToString(),out var value)&&value>=.85*ward&&value<=1.2*ward;
    }
    static bool SameOrigins(Item item,ApiItem row){
        // A matching equipped alternative need not be a matching crafting base.
        if(row.Fractured!=item.Properties.Fractured)return false;
        bool Same(StatCategory cat,IEnumerable<ApiItemModifier> group){
            var original=item.Stats.Where(x=>x.Category==cat).Select(x=>Line.Parse(x.Text)).ToList();
            var other=group.Select(x=>Line.Parse(x.Description)).ToList();
            return original.Count==other.Count&&original.All(a=>a!=null&&other.Count(b=>b!=null&&a.Near(b,false))==1);
        }
        var mods=row.ExplicitMods??[];
        return Same(StatCategory.Fractured,mods.Where(x=>x.Flags?.Fractured==true))&&
               Same(StatCategory.Desecrated,mods.Where(x=>x.Flags?.Desecrated==true))&&
               Same(StatCategory.Crafted,mods.Where(x=>x.Flags?.Crafted==true))&&
               Same(StatCategory.Rune,row.RuneMods??[]);
    }
    // Core rolls, total performance and the other useful stats carry different
    // weight. Compare ratios in both directions. Currency/price never affects
    // closeness. One seller still has one vote in the resulting price sample.
    static double Similarity(Item item,ApiItem row,Needed[] keys,Comparison[] pseudos,Line[] mods){
        double sum=0,weight=0;
        void Include(double x,double y,double w){
            if(x<=0||!double.IsFinite(x)||!double.IsFinite(y))return;
            sum+=w*Math.Clamp(Math.Min(x,y)/Math.Max(x,y),0,1);weight+=w;
        }
        foreach(var k in keys){
            var match=mods.Single(x=>k.Matches(x,false));
            if(k.Text.Values.Length>0)Include(k.Text.Values.Average(),match.Values.Average(),3);
        }
        var actual=EffectiveStats.Read((row.ExplicitMods??[]).Concat(row.ImplicitMods??[])
            .Select(x=>x.Description?.RemoveSquareBrackets()??""));
        foreach(var cue in pseudos){
            var value=actual.Get(cue.StatId);
            if(value is not >0||cue.Total is not >0||value<cue.Minimum||value<cue.Total*.78||value>cue.Total*1.35)return 0;
            Include(cue.Total.Value,value.Value,3);
        }
        var p=item.Properties;
        void Performance(double? v,double? other){
            if(v>0&&other>0)Include(v.Value,other.Value,3);
        }
        Performance(p.TotalDpsWithQuality,row.Extended?.DamagePerSecondAtMax);
        Performance(p.ArmourWithQuality,row.Extended?.ArmourAtMax);
        Performance(p.EnergyShieldWithQuality,row.Extended?.EnergyShieldAtMax);
        Performance(p.EvasionRatingWithQuality,row.Extended?.EvasionAtMax);

        // A third high-impact affix can define a different market. Keep the
        // initial search broad, but do not suggest an ask based on substitutes
        // without the same skill bonus or substantial reservation capacity.
        var source=item.Stats.Where(s=>s.Category is StatCategory.Explicit or StatCategory.Fractured or StatCategory.Desecrated or StatCategory.Crafted)
            .Select(s=>Line.Parse(s.Text)).OfType<Line>().ToArray();
        static bool Skill(Line line)=>line.Key.Contains("to level of all ");
        if(source.Where(Skill).Any(x=>!mods.Any(y=>x.Near(y,true)))||
           mods.Where(Skill).Any(x=>!source.Any(y=>x.Near(y,true))))return 0;
        static double Spirit(Line[] list)=>list.Where(x=>x.Key=="# to spirit").Sum(x=>x.Values.FirstOrDefault());
        double reserve=Spirit(source),otherReserve=Spirit(mods);
        if(Math.Max(reserve,otherReserve)>=30&&Math.Min(reserve,otherReserve)<.75*Math.Max(reserve,otherReserve))return 0;
        var support=source.Where(x=>x.Values.Length==1&&x.Values[0]>0&&keys.All(k=>k.Text.Key!=x.Key)&&
            x.Key is "#% increased spell damage" or "#% increased cast speed" or "#% increased mana regeneration rate"
                or "#% increased attack speed" or "# to maximum life" or "#% to chaos resistance" or "#% increased movement speed");
        foreach(var extra in support){
            var alt=mods.FirstOrDefault(x=>x.Key==extra.Key);
            Include(extra.Values[0],alt?.Values.FirstOrDefault()??0,.55);
        }
        return weight==0?1:sum/weight;
    }
}
