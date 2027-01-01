using FacetLink;
using Sidekick.Common.Settings;
using Sidekick.Game;
using Sidekick.Game.ItemClasses;
using Sidekick.Game.Parser.Filters.AutoSelect;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Stats;
using TradeFilter=Sidekick.Game.Parser.Filters.Types.TradeFilter;

namespace Sidekick.Modules.Items.FacetLink;

internal static partial class TradeRows
{
    // Called after native initialization and on an explicit Reset, never on a
    // render, a late reply, a click on Search, or a programmatic comparison.
    internal static async Task InitializeReductions(Item item,List<TradeFilter> fields,ISettingsService preferences){
        if(!FacetSession.Connected||item.Game!=GameType.Poe2||item.Properties.Unidentified)return;
        if(!StatPlan.Flatten(fields).OfType<StatFilter>().Any(r=>r.Stat.Definitions.Any(d=>Reduction.Is(d.Text))))return;
        double tolerance=await preferences.GetDoubleAsync(AutoSelectPreferences.DefaultNormalizeBySettingKey);
        if(!double.IsFinite(tolerance)||tolerance is <0 or >1)return;
        Visit(fields);
        void Visit(List<TradeFilter> list){
            for(int i=0;i<list.Count;i++){
                if(list[i] is ExpandableFilter g)Visit(g.Filters);
                if(list[i] is StatFilter row)list[i]=ReductionDefault(row,item,tolerance);
            }
        }
    }

    internal static StatFilter ReductionDefault(StatFilter row,Item item,double tolerance){
        var s=row.Stat;
        if(item.Game!=GameType.Poe2||item.Properties.Unidentified||!s.HasTradeSupport||!s.HasValues||
           s.Values is not [var value]||!double.IsFinite(value)||value==0||
           !double.IsFinite(tolerance)||tolerance is <0 or >1||
           row.CustomAutoSelect is {Mode:not AutoSelectMode.Default}||
           s.Definitions.Count==0||s.Definitions.Any(d=>d.Value.HasValue||d.TradeIds is not {Count:>0}||
               !Reduction.Is(d.Text)||d.Pattern?.IsMatch(s.Text)!=true||
               d.MatchedFuzzily&&d.TradeIds.Any(id=>!Reduction.MatchesTradeWording(d.Text,id))))return row;
        var def=s.Definitions[0];
        if(s.Definitions.Any(d=>d.Text!=def.Text||d.Negate!=def.Negate))return row;
        bool relic=item.ItemClass?.Type==ItemClass.SanctumRelic;
        var signs=s.Definitions.SelectMany(d=>d.TradeIds!).Where(id=>!relic||id.StartsWith("sanctum.",StringComparison.Ordinal))
            .Select(id=>Reduction.Sign(def.Text,id,def.Negate?-1:1)).Distinct().ToArray();
        if(signs is not [var sign]||sign==0){
            // Mixed and unsupported aliases cannot share a numeric range.
            // Keep the manual control, never choose an arbitrary polarity.
            if(row.Min!=null&&row.Max==null)row.Min=null;
            return row;
        }
        // Correct a metadata inversion on an isolated copy. The native range
        // controls (equals, both ends and reset) must use the wire value too.
        if(sign!=Math.Sign(value)){
            if(Math.Sign(value)!=(def.Negate?-1:1))return row;
            var exact=new ResolvedStat(Original(s),s.Category){
                LineIndex=s.LineIndex,BlockIndex=s.BlockIndex,Values=[-value],Definitions=[..s.Definitions]
            };
            row=new StatFilter(exact,item.Game){
                Checked=row.Checked,UsePrimaryCategory=row.UsePrimaryCategory,
                Text=row.Text,Hint=row.Hint,Augmented=row.Augmented,AutoSelectSettingKey=row.AutoSelectSettingKey,
                CustomAutoSelect=row.CustomAutoSelect,DefaultAutoSelect=row.DefaultAutoSelect
            }.WithDefaultRanges(row,tolerance);
        }
        // Keep custom range modes (blank, max-only or two-sided). The native
        // one-sided default is Min for every row, even a negative benefit.
        if(row.Min==null||row.Max!=null)return row;
        var direction=sign*Reduction.Preference(def.Text,relic);
        var numeric=(INormalizableFilter)row;
        if(direction<0){
            row.Min=null;
            row.Max=relic?numeric.NormalizeValue:numeric.NormalizeMaxValue(tolerance);
        }else if(direction==0){
            // A build-dependent effect is a comparison around the copied
            // roll. Don't guess that more reduction is always an upgrade.
            row.Max=numeric.NormalizeMaxValue(tolerance);
        }else if(relic)row.Min=numeric.NormalizeValue;
        return row;
    }

    internal static string? RangeHint(StatFilter row){
        if(!FacetSession.Connected||!row.Checked||row.Stat.Definitions.Count==0||
           row.Stat.Definitions.Any(d=>!Reduction.Is(d.Text)))return null;
        if(row.Max is <0&&row.Min==null)
            return $"Trade uses a negative number. Max {row.Max:0.##} finds reductions of {Math.Abs(row.Max.Value):0.##} or more.";
        if(row.Min is <0&&row.Max==null)
            return $"Trade uses a negative number. Min {row.Min:0.##} allows reductions up to {Math.Abs(row.Min.Value):0.##}.";
        return null;
    }

    private static StatFilter WithDefaultRanges(this StatFilter target,StatFilter source,double tolerance){
        var numeric=(INormalizableFilter)target;
        if(source.Min!=null)target.Min=numeric.NormalizeMinValue(tolerance);
        if(source.Max!=null)target.Max=numeric.NormalizeMaxValue(tolerance);
        return target;
    }
}
