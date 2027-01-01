namespace FacetLink;

// The game prints a magnitude. Trade can publish either the reduction
// directly or its opposite (a negative increase). Desirability is a separate
// property: losing less attack speed is good, using fewer charges is good.
internal static partial class Reduction
{
    internal static bool Is(string text)=>text.Contains(" reduced ",StringComparison.OrdinalIgnoreCase)
        &&text.Count(c=>c=='#')==1;

    // Widen the numeric range check only for full text matches. This never
    // promotes an approximate match to an automatic appraisal or search.
    internal static bool MatchesTradeWording(string label,string id)=>
        ExactWording.Contains(id+"|"+label.ToLowerInvariant());

    // The verified PoE 2 trade catalogue, not the item's rarity or the
    // display value alone, determines the wire sign. Some positive trade
    // reductions have a negative parser value and vice versa.
    internal static int Sign(string label,string id,int parsed){
        if(!Is(label))return parsed;
        if(Direct.Contains(id))return 1;
        if(Inverse.Contains(id))return -1;
        // E.g. a legacy percentage may point at a flat or boolean attribute
        // requirement. There is no trustworthy numeric reduction to send.
        return 0;
    }

    // +1 prefers a larger reduction. -1 prefers a smaller penalty.
    // 0 means the use is unclear, so keep a two-sided range for a manual comparison.
    internal static int Preference(string label,bool relic=false){
        if(!Is(label))return 0;
        var key=label.Trim().ToLowerInvariant();
        if(relic&&key is "monsters have #% reduced attack, cast and movement speed" or
            "monsters deal #% reduced damage" or "rare monsters deal #% reduced damage" or
            "bosses deal #% reduced damage" or "traps deal #% reduced damage" or
            "#% reduced merchant prices")return 1;
        return key switch{
            "#% reduced attribute requirements" or "equipment and skill gems have #% reduced attribute requirements" or
            "#% reduced strength requirement" or "#% reduced dexterity requirement" or "#% reduced intelligence requirement" or
            "#% reduced charges per use" or "#% reduced charges per use. -1% to this value when used" or
            "#% reduced charm charges used" or "#% reduced flask charges used" or
            "#% reduced armour break taken" or "#% reduced additional life loss from corrupted blood" or
            "#% reduced effect of curses on you" or "#% reduced duration of curses on you" or
            "#% reduced duration of bleeding on you" or "#% reduced duration of ailments on you" or
            "#% reduced poison duration on you" or "#% reduced ignite duration on you" or
            "#% reduced shock duration on you" or "#% reduced chill duration on you" or
            "#% reduced freeze duration on you" or "#% reduced elemental ailment duration on you" or
            "#% reduced effect of chill on you" or "#% reduced effect of shock on you" or
            "#% reduced magnitude of ignite on you" or "#% reduced slowing potency of debuffs on you" or
            "#% reduced slowing potency of debuffs on you if you've used a charm recently" or
            "#% reduced movement speed penalty from using skills while moving" or
            "#% reduced movement speed penalty while readied" or "#% reduced enemy stun threshold" or
            "#% reduced mana cost of attacks" or "#% reduced mana cost of skills" or "#% reduced cost of skills" or
            "hits against you have #% reduced critical damage bonus" or
            "hits against you have #% reduced critical damage bonus per socket filled" or
            "hits have #% reduced critical hit chance against you" or
            "hits against you have #% reduced critical hit chance while you are chilled" or
            "melee skills have #% reduced detonation time" or "undead minions have #% reduced reservation" or
            "you and your minions take #% reduced reflected damage" or
            "#% reduced elemental damage taken while stationary" or "#% reduced chaos damage taken over time" or
            "#% reduced damage taken" or "#% reduced damage taken from projectile hits"=>1,
            "#% reduced attack speed" or "#% reduced attack and cast speed" or "#% reduced block chance" or
            "#% reduced cast speed" or "#% reduced damage" or "#% reduced physical damage" or
            "#% reduced cold damage" or "#% reduced critical hit chance" or "#% reduced spirit" or
            "#% reduced maximum life" or "#% reduced maximum mana" or "#% reduced maximum energy shield" or
            "#% reduced armour" or "#% reduced evasion rating" or "#% reduced global armour, evasion and energy shield" or
            "#% reduced amount recovered" or "#% reduced duration" or "#% reduced flask effect duration" or
            "#% reduced charm effect duration" or "#% reduced maximum charges" or "#% reduced charm charges gained" or
            "#% reduced mana regeneration rate" or "#% reduced life regeneration rate" or
            "#% reduced life recovery rate" or "#% reduced recovery rate" or "#% reduced flask mana recovery rate" or
            "#% reduced flask life recovery rate" or "#% reduced energy shield recharge rate" or
            "#% reduced movement speed" or "#% reduced light radius" or "#% reduced skill speed" or
            "#% reduced reload speed" or "#% reduced crossbow reload speed" or
            "#% reduced cooldown recovery rate" or "#% reduced stun threshold" or
            "#% reduced dexterity" or "#% reduced intelligence" or "#% reduced rarity of items found" or
            "#% reduced pack size in map" or "players gain #% reduced flask charges" or
            "minions have #% reduced maximum life" or "#% reduced presence area of effect" or
            "#% reduced effect of small passive skills in radius" or "#% reduced endurance charge duration"=>-1,
            _ when key.StartsWith("bonded: ",StringComparison.Ordinal)=>Preference(key[8..]),
            _ when key.StartsWith("small passive skills in radius also grant ",StringComparison.Ordinal)=>
                Preference(key["small passive skills in radius also grant ".Length..]),
            _ when key.EndsWith(" costs #% reduced tribute",StringComparison.Ordinal)=>1,
            _=>0
        };
    }
}
