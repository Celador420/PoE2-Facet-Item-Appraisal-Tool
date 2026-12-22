using FacetLink;
using Sidekick.Game;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Stats;

namespace Sidekick.Modules.Items.FacetLink;

// A low duration is not a low market price. A name match alone can span
// unrelated effects, even when the seller's item has exactly the same roll.
internal static class Spirit
{
    internal static bool Applies(Item item) =>
        item.Game == GameType.Poe2 && item.Name == "Rite of Passage" && item.Type == "Golden Charm";

    internal static readonly Dictionary<string,string> Ids = new()
    {
        ["Bear"] = "explicit.stat_3403424702",
        ["Boar"] = "explicit.stat_1685559578",
        ["Cat"] = "explicit.stat_2839557359",
        ["Owl"] = "explicit.stat_300107724",
        ["Ox"] = "explicit.stat_3463873033",
        ["Primate"] = "explicit.stat_3763491818",
        ["Serpent"] = "explicit.stat_3181677174",
        ["Stag"] = "explicit.stat_3685424517",
        ["Wolf"] = "explicit.stat_3504441212"
    };

    internal static Brief Identify(Item item, Brief brief)
    {
        // Sidekick may represent the Golden Charm's built-in rarity bonus
        // as a separate explicit line. It is not the Spirit.
        var lines = item.Stats.Where(s => s.Category == StatCategory.Explicit &&
            s.Text.StartsWith("Possessed by ", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (brief.Name == item.Name && brief.Basis is { Rarity:"Unique", Base:"Golden Charm", Limit:null }
            && !item.Properties.Unidentified && brief.Caution == null && brief.CatalogueNotice == null &&
            lines is [{ HasTradeSupport:true, Definitions:[{ MatchedFuzzily:false, TradeIds:[var id] }],
                        Values:[var seconds] }] && seconds is >=10 and <=20 && seconds == Math.Floor(seconds))
        {
            foreach (var (animal, key) in Ids)
            {
                string label = $"Spirit Of The {animal}";
                if (id != key || !string.Equals(lines[0].Text, $"Possessed by {label} for {seconds} seconds on use",
                    StringComparison.OrdinalIgnoreCase)) continue;
                return brief with {
                    Title = $"Compare {animal} only",
                    Reason = $"{label} · {seconds}s of 10–20s. General prices can mix Spirits.",
                    Focus = [new(label,"Same Spirit",key,null,null)]
                };
            }
        }
        return brief with { Focus=[], Caution=brief.Caution??"Verify the Spirit manually. General prices can mix variants." };
    }
}
