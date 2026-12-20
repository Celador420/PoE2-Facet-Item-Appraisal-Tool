using System.Globalization;
using System.Text.RegularExpressions;
namespace FacetLink;

// Reconstruct only unconditional player stats. "All elemental" contributes
// three times. No companions, maximum resistances, Bonded effects or conversions.
internal sealed class EffectiveStats
{
    internal const string Prefix="pseudo.pseudo_total_";
    internal const string ElementalId=Prefix+"elemental_resistance";
    internal int Fire,Cold,Lightning,Chaos,Strength,Dexterity,Intelligence,All,Life,Mana,Sources;
    internal int Elemental=>Fire+Cold+Lightning;
    internal (string Id,string Name,int Value)[] Attributes=>[
        (Prefix+"strength","Strength",Strength),(Prefix+"dexterity","Dexterity",Dexterity),(Prefix+"intelligence","Intelligence",Intelligence)];
    internal int? Get(string id)=>id switch{
        ElementalId=>Elemental,Prefix+"strength"=>Strength,Prefix+"dexterity"=>Dexterity,
        Prefix+"intelligence"=>Intelligence,Prefix+"chaos_resistance"=>Chaos,
        Prefix+"life"=>Life+2*Strength,Prefix+"mana"=>Mana+2*Intelligence,_=>null
    };
    static readonly Regex MatchLine=new(@"^\+?(-?\d{1,5})(%?) to (.+)$",RegexOptions.CultureInvariant);
    internal static EffectiveStats Read(IEnumerable<string> lines){
        var s=new EffectiveStats();
        foreach(var raw in lines){
            var m=MatchLine.Match(raw.Trim());
            if(!m.Success)continue;
            int v=int.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture);
            string label=m.Groups[3].Value.ToLowerInvariant();
            if(m.Groups[2].Value=="%"){
                if(label=="all elemental resistances"){s.Fire+=v;s.Cold+=v;s.Lightning+=v;s.Sources++;continue;}
                var types=label.EndsWith(" resistances",StringComparison.Ordinal)?label[..^12].Split(" and "):
                    label.EndsWith(" resistance",StringComparison.Ordinal)?[label[..^11]]:Array.Empty<string>();
                if(types.Length is 0 or >2||types.Any(t=>t is not ("fire" or "cold" or "lightning" or "chaos")))continue;
                if(types.Contains("fire"))s.Fire+=v;
                if(types.Contains("cold"))s.Cold+=v;
                if(types.Contains("lightning"))s.Lightning+=v;
                if(types.Contains("chaos"))s.Chaos+=v;
                if(types.Any(t=>t!="chaos"))s.Sources++;
            }else switch(label){
                case "all attributes": s.All+=v;s.Strength+=v;s.Dexterity+=v;s.Intelligence+=v;break;
                case "strength": s.Strength+=v;break;
                case "dexterity": s.Dexterity+=v;break;
                case "intelligence": s.Intelligence+=v;break;
                case "strength and intelligence":s.Strength+=v;s.Intelligence+=v;break;
                case "strength and dexterity":s.Strength+=v;s.Dexterity+=v;break;
                case "dexterity and intelligence":s.Dexterity+=v;s.Intelligence+=v;break;
                case "maximum life":s.Life+=v;break;
                case "maximum mana":s.Mana+=v;break;
            }
        }
        return s;
    }
}
