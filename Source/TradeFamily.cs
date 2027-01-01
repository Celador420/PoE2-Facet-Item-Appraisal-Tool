namespace FacetLink;

// These are ambiguity boundaries, not a priority order. Every ID must still
// be present on the native row. A pool, variant or other independent witness
// must identify the one relevant member. Reviewed against PoE 2 1.0.1.2.3.
internal sealed record TradeFamily(string Label, string First, string Second, string? Third=null)
{
    internal const string Prefix="explicit.stat_";
    internal readonly string[] Ids=Third==null?[Prefix+First,Prefix+Second]:[Prefix+First,Prefix+Second,Prefix+Third];
    internal bool Accepts(string text){
        var t=text.Trim().TrimStart('+').ReplaceLineEndings("\n");
        if(t==Label)return true;
        if(Reduction.Is(t)&&t.Replace(" reduced "," increased ",StringComparison.Ordinal)==Label)return true;
        return Label switch{
            "Has # Charm Slot"=>t=="Has # Charm Slots",
            "Dazes on Hit"=>t=="#% chance to Daze on Hit",
            "Map contains an additional Essence"=>t is "Map contains # additional Essences" or
                "Area contains an additional Essence" or "Area contains # additional Essences" or
                "Areas with Powerful Map Bosses contain an additional Essence" or
                "Areas with Powerful Map Bosses contain # additional Essences" or
                "Your Maps contain an additional Essence" or "Your Maps contain # additional Essences",
            "Map contains an additional Shrine"=>t is "Map contains # additional Shrines" or
                "Area contains an additional Shrine" or "Area contains # additional Shrines" or
                "Areas with Powerful Map Bosses contain an additional Shrine" or
                "Areas with Powerful Map Bosses contain # additional Shrines" or
                "Areas with Map Powerful Map Bosses contain an additional Shrine" or
                "Areas with Map Powerful Map Bosses contain # additional Shrines" or
                "Your Maps contain an additional Shrine" or "Your Maps contain # additional Shrines",
            "Delirium Fog in Map lasts # additional seconds before dissipating"=>
                t is "Delirium Fog in Area lasts # additional seconds before dissipating" or
                "Delirium Fog in your Maps lasts # additional seconds before dissipating",
            _=>false
        };
    }
    internal static TradeFamily? Match(string text,HashSet<string> ids)=>
        ids.Count is 2 or 3?All.SingleOrDefault(r=>ids.SetEquals(r.Ids)&&r.Accepts(text)):null;

    internal static readonly TradeFamily[] All=[
        new("# to Spirit","2704225257","3981240776"),
        new("#% increased Evasion Rating","124859000","2106365538"),
        new("#% increased Armour","1062208444","2866361420"),
        new("# to Armour","3484657501","809229260"),
        new("# to Evasion Rating","53045048","2144192055"),
        new("# to maximum Energy Shield","4052037485","3489782002"),
        new("#% increased Block chance","2481353198","4147897060"),
        new("Has # Charm Slot","2582079000","1416292992"),
        new("#% increased Rarity of Items found\nYour other Modifiers to Rarity of Items found do not apply","2261942307","1602191394"),
        new("#% increased Duration","1256719186","2541588185"),
        new("Map contains an additional Essence","2162684861","395808938"),
        new("Map contains an additional Shrine","3042527515","1468737867"),
        new("#% increased Spirit","3984865854","1416406066"),
        new("Recover #% of maximum Mana on Kill","1030153674","1604736568"),
        new("#% increased Rarity of Items found in Map","2306002879","3917489142"),
        new("#% increased Rarity of Items found","3917489142","2306002879"),
        new("Every 10 seconds, gain a random non-damaging Shrine buff for 20 seconds","2879778895","2625554454"),
        new("# to Accuracy Rating","691932474","803737631"),
        new("# to all Attributes","2897413282","1379411836"),
        new("#% increased Attack Speed","210067635","681332047"),
        new("Dazes on Hit","2933846633","3146310524"),
        new("# to maximum Runic Ward","3336230913","774059442"),
        new("#% increased Critical Hit Chance","587431675","2375316951"),
        new("#% more Spell Damage","3217704906","2886964002","586295982"),
        new("#% more Spell Fire Damage","2819922232","1727490735"),
        new("Delirium Fog in Map lasts # additional seconds before dissipating","1174954559","3226351972"),
        new("Enemies in your Presence are Blinded","1464727508","2080373320")
    ];
}
