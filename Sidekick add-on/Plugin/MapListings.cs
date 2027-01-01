using System.Text.Json;
using FacetLink;
using Sidekick.Apis.Poe.Trade.Models;
using Sidekick.Game.Providers.Extensions;

namespace Sidekick.Modules.Items.FacetLink;

internal static class MapListings
{
    const string T15="Waystone (Tier 15)",T16="Waystone (Tier 16)";
    private static readonly Lazy<Dictionary<string,MapPool>> Pools=new(()=>{
        using var stream=typeof(MapListings).Assembly.GetManifestResourceStream("Facet.MapPools.json")
            ??throw new InvalidDataException("Map pools missing");
        var rules=JsonSerializer.Deserialize<Dictionary<string,MapRule[]>>(stream,
            new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
        return rules.ToDictionary(p=>p.Key,p=>new MapPool(p.Value),StringComparer.Ordinal);
    });
    private static string Plain(string? text)=>(text??"").RemoveSquareBrackets().Trim().Replace('’','\'');
    private static string Property(ApiItemLineContent line){
        string name=Plain(line.Name);
        if(line.Values is not {Count:>0})return name;
        if(line.Values.Count!=1||line.Values[0] is not [var value,_])return "";
        string v=value.ValueKind==JsonValueKind.String?Plain(value.GetString()):value.ToString();
        return line.DisplayMode switch{
            0=>name.Length>0?name.TrimEnd(':')+": "+v:v,
            1=>v+" "+name,
            2=>v,
            3=>name.Replace("%0",v).Replace("{0}",v),
            _=>""
        };
    }
    private static IEnumerable<string> Lines(IEnumerable<ApiItemModifier>? modifiers){
        foreach(var mod in modifiers??[]){
            if(mod.Flags?.Mutated==true||string.IsNullOrWhiteSpace(mod.Description)||mod.Description.Length>1024)
                throw new InvalidDataException("Unexpected map modifier");
            foreach(string part in mod.Description.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
                yield return Plain(part);
        }
    }
    internal static MapTarget? Target(ApiItem row){
        if(!row.Identified||row.TwiceCorrupted||row.Split||row.Mirrored||row.Mutated||row.Fractured||
           row.Sanctified||row.IsRelic||row.VeiledMods?.Count>0||row.RuneMods?.Count>0||
           row.EnchantMods?.Count>0||row.StackSize>1||row.ExplicitMods is not {Count:>0 and <=16})return null;
        string type=Plain(string.IsNullOrWhiteSpace(row.BaseType)?row.Type:row.BaseType);
        if(type=="Waystone")type=row.MapTier switch{15=>T15,16=>T16,_=>""};
        bool tablet=type.EndsWith(" Tablet",StringComparison.Ordinal);
        if(!tablet&&type is not (T15 or T16))return null;
        if(!Pools.Value.TryGetValue(type,out var pool))return null;
        if(!tablet&&(row.MapTier is >0&&row.MapTier!=(type==T15?15:16)||
            Plain(row.TypeLine) is T15 or T16&&Plain(row.TypeLine)!=type))return null;
        var input=new MapInput(type,row.Rarity.ToString(),row.Corrupted);
        if(input.Rarity is not ("Rare" or "Magic"))return null;
        var lines=new List<string>();
        foreach(var p in (row.Properties??[]).Concat(row.AdditionalProperties??[])){
            string line=Property(p);
            if(tablet){
                const string uses="Uses Remaining: ";
                if(line.StartsWith(uses,StringComparison.OrdinalIgnoreCase))line=line[uses.Length..]+" uses remaining";
                if(line.EndsWith(" remaining",StringComparison.OrdinalIgnoreCase))lines.Add(line);
            }else if(line.StartsWith("Revives Available:",StringComparison.OrdinalIgnoreCase)||
                     line.StartsWith("Item Rarity:",StringComparison.OrdinalIgnoreCase)||
                     line.StartsWith("Pack Size:",StringComparison.OrdinalIgnoreCase)||
                     line.StartsWith("Monster Rarity:",StringComparison.OrdinalIgnoreCase)||
                     line.StartsWith("Monster Effectiveness:",StringComparison.OrdinalIgnoreCase)||
                     line.StartsWith("Waystone Drop Chance:",StringComparison.OrdinalIgnoreCase))
                lines.Add(line);
        }
        lines.AddRange(Lines(row.ImplicitMods));
        var lower=type==T16&&row.Corrupted?Pools.Value[T15]:null;
        var copy=pool.Read(input,[lines.ToArray(),Lines(row.ExplicitMods).ToArray()],lower);
        return MapTarget.Create(input,copy);
    }
}
