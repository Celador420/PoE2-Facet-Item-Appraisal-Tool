using Facet;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Facet.TextUtil;
internal static partial class QA{
    static void IntegrationLimits(Analyst a,ReferenceBook b,Dictionary<string,string> samples,Dictionary<string,Result> results){
        var pair=results["Fulgent Vessel"];var text=samples["Fulgent Vessel"];
        string full=samples["Prism of Belief"].Replace("\nCorrupted","\nEntropy can be reversed.\n--------\nPlace into an allocated Jewel Socket on the Passive Skill Tree. Right click to remove from the Socket.\n--------\nCorrupted");
        var rich=a.Read(full);
        Check(rich.Item.Variant?.CanFilter==true&&Trade.Make(rich)!.Filters.Single().Id.EndsWith("|61"),"Prism with known lore and placement text");
        Check(a.Read(full.Replace("Entropy can be reversed.","Entropy can be reversed.\n+2 to Level of all Ice Shot Skills")).Item.Variant?.Review==true,"Keep unexpected modifiers after flavour");
        Check(a.Read(full.Replace("Entropy can be reversed.","Only a madman would ignore a god's instructions.")).Item.Variant?.Review==true,"A different jewel's lore does not belong to a Prism");
        string relic=samples["Speed + relics"];
        Check(pair.Indexed.Single().Strong&&Trade.Make(pair)!.Filters.Count==2&&!Trade.Make(pair)!.Filters.Any(f=>f.Label.Contains("Shades")),"Original attack / speed example");
        var fractional=a.Read("Item Class: Rings\nRarity: Magic\nIron Ring of the Newt\n--------\nItem Level: 14\n--------\n1.5(1-2) Life Regeneration per second");
        Check(fractional.Item.Mods.FirstOrDefault()?.Def?.Id=="LifeRegeneration1"&&!fractional.Item.Partial,"Scaled life regeneration inside an integer-bounded range");
        foreach(string broken in new[]{"5% increased Attack Speed","4.5% increased Attack Speed","3.5% increased Attack Speed","4(1-10)% increased Attack Speed","4% increased Cast Speed"}){
            var r=a.Read(text.Replace("4% increased Attack Speed",broken));
            Check(r.Indexed.Length==0&&!r.HighlightPair,"Invalid or different roll · "+broken);
        }
        foreach(string bad in new[]{text.Replace("Jewels","Boots"),text.Replace("Emerald","Time-Lost Emerald"),text.Replace("Item Level: 22","Item Level: 0"),text.Replace("Rare","Magic"),text+"\n--------\nCorrupted"}){
            var r=a.Read(bad);Check(r.Indexed.Length==0&&!r.HighlightPair,"Wrong class, pool, rarity, level or lock · "+bad.Split('\n')[0]);
        }
        var hidden=a.Read("Item Class: Bows\nRarity: Rare\nGemini Bow\n--------\nItem Level: 82\n--------\nUnidentified (Tier 4)");
        Check(hidden.Item.Unidentified&&hidden.Price.Ex==null&&hidden.Levels.Length==0&&hidden.Craft.Count==0&&hidden.Indexed.Length==0&&hidden.Verdict==Verdict.Identify,"Do not infer hidden rolls");
        var gemini=results["Gemini Bow at 81"];
        Check(gemini.Levels[0].Group=="LocalPhysicalDamagePercent"&&gemini.Reason.Has("170–179")&&gemini.Reason.Has("82")&&gemini.Levels[0].Next?.Level==82,"Physical bow breakpoint");
        Check(results["Boots at 81"].Levels[0].Next?.Level==82&&results["Boots at 81"].Reason.Has("35%"),"Movement breakpoint");
        foreach(var broken in new[]{relic.Replace("Tier: 1","Tier: 2"),relic.Replace("Urn Relic","Coffer Relic"),relic.Replace("80","77"),relic.Replace("10(7-10)","11(7-10)"),relic.Replace("Relics\n","Boots\n")}){
            var r=a.Read(broken);Check(!r.HighlightPair&&r.Indexed.Length==0&&r.Item.Partial&&r.Levels.Length==0&&Cards.Summarize(r).Focus.Length==0,"Bad relic copy blocked · "+broken.Split('\n')[2]);
        }
        var shrine="Restore 30 Honour on venerating a Maraketh Shrine";
        Item Copy(string n)=>a.Read(MagicCopy(n,80,shrine)).Item;
        Check(Copy("Amphora Relic").Partial&&Copy("Amphora Relic of Refreshment").Mods[0].Tier==5&&Copy("Amphora Relic of Convalescence").Mods[0].Tier==4&&Copy("Amphora Relic of Diplomacy").Partial,"Overlapping shrine rolls require exact affix");
        var choice="The Merchant has an additional Choice";
        Check(a.Read(MagicCopy("Amphora Relic",59,choice)).Item.Partial&&!a.Read(MagicCopy("Amphora Relic",60,choice)).Item.Partial&&a.Read(MagicCopy("Amphora Relic",82,"The Merchant has 2 additional Choices")).Item.Partial,"Merchant minimum level and disabled choice");
        var speed=Trade.Make(results["Speed + relics"])!;
        Check(speed.Filters.Count==2&&speed.Filters.Any(s=>s.Id=="sanctum.stat_1416455556"&&s.Min==9)&&speed.Filters.Any(s=>s.Id=="sanctum.stat_1680962389"&&s.Min==19),"Relic-specific identifiers");
        Check(Trade.Make(results["More choices"])!.Filters.Any(s=>s.Id=="sanctum.stat_3096446459"&&s.Max==-10),"Merchant discount filter sign");
        Check(Trade.Make(results["Survival"])!.Filters.Any(s=>s.Id=="sanctum.stat_1890519597"&&s.Min==null&&s.Max==-12),"12% reduced monster damage is a Sanctum maximum of -12");
        Check(Trade.Make(results["Undying Hate"])!.Filters is [{Id:"explicit.stat_3418580811|26",Min:24860,Max:24860}],"Kurgal with his exact seed");
        Check(Trade.Make(results["Heroic Tragedy"])!.Filters is [{Id:"explicit.stat_3418580811|21",Min:1750,Max:1750}],"Vorana with exact seed");
        Check(Trade.Make(results["Flesh Crucible"])!.Filters.Any(f=>f.Id=="explicit.stat_3045154261"&&f.Min==-12&&f.Max==-12),"Penalty uses exact signed value");
        Check(Trade.Make(results["Controlled Metamorphosis"])!.Filters is [{Id:"explicit.stat_3642528642|4"},{Id:"explicit.stat_2901986750",Min:-12,Max:-12}],"Exact ring and resistance loss");
        Check(Trade.Make(results["Voices"])!.Filters is [{Id:"explicit.stat_3929993388",Min:3,Max:3}],"Exact socket count");
        Check(Trade.Make(results["The Adorned"])!.Filters is [{Id:"explicit.stat_461663422",Min:114,Max:114}],"Exact Jewel Socket effect");
        Check(Trade.Make(results["Heart of the Well"])!.Filters.Any(f=>f.Id=="explicit.stat_2505884597"&&f.Min==14&&f.Max==14),"Use actual cold damage, not internal historical name");
        Check(Trade.Make(results["Pale Sovereign's Demand"])!.Filters.Count==0,"Affinity labels never guessed");
        Check(Trade.Make(a.Read(samples["Flesh Crucible"].Replace("Resolute Technique","Trarthan Ingenuity")))!.Filters.Count==0,"Changed keystone name never guessed");
        var mail=a.Read(MagicCopy("Runefather's Grasping Mail",82,"","Normal"));
        Check(mail.Item.SpecialBase&&mail.Craft.Count==0&&mail.Levels.Length>0&&mail.Verdict==Verdict.Review,"Mixed ring pool is informational only");
        var dark=results["Against the Darkness"];
        Check(Trade.Make(dark)!.Filters is [{Id:"explicit.stat_1316656343",Min:8,Max:8},{Id:"explicit.stat_3991877392",Min:8,Max:8}],"Scope specific small passive life and notable Spirit");
        Check(dark.Item.Mods.Last().Within==1&&dark.Item.Mods.Last().Lines[0].Values[0].Range is {Lo:6,Hi:8},"Current Notable Spirit limits");
        foreach(string broken in new[]{samples["Prism of Belief"].Replace("Ice Shot","Skeletal Sniper"),samples["Prism of Belief"].Replace("Ice Shot","Unknown New"),samples["Prism of Belief"].Replace("+2","+4"),
            samples["Megalomaniac"].Replace("Death from Afar","Strike True"),samples["Megalomaniac"].Replace("Death from Afar","Feathered Fletching"),
            samples["Against the Darkness"].Replace("+8 to Spirit","+12 to Spirit"),samples["Flesh Crucible"].Replace("12%","8%"),samples["Heart of the Well"].Replace("Cold","Chaos"),
            samples["Controlled Metamorphosis"].Replace("-12%","-21%"),samples["Undying Hate"].Replace("Kurgal","Medved"),samples["Voices"].Replace("3 Sinister","6 Sinister")}){
            var r=a.Read(broken);
            Check(r.Item.Variant?.Review==true&&r.Price.Ex==null&&Trade.Make(r)?.Filters.Count is 0 or null,"No unsupported variant filters · "+r.Item.Identity);
        }
        var wrap=a.Read(samples["Against the Darkness"].Replace("also grant ","also grant:\n"));
        Check(!wrap.Item.Partial&&wrap.Item.Variant?.Keys.Count==2&&wrap.Item.Mods.Last().Within==1,"Wrapped Small vs Notable effects");
        var wrong=a.Read(samples["Prism of Belief"].Replace("Diamond","Ruby"));
        Check(wrong.Item.Partial&&Trade.Make(wrong)==null&&wrong.Price.Ex==null,"Wrong jewel base");
        var prism=results["Prism of Belief"];var link=Trade.Make(prism)!;
        Check(link.Filters is [{Id:"explicit.stat_448592698|61",Min:2,Max:2}]&&Trade.Make(prism,true)!.Filters.Count==0,"Exact +2 Ice Shot versus broad search");
        Check(Trade.Make(results["Megalomaniac"])!.Filters.Select(t=>t.Id).ToHashSet().SetEquals(["explicit.stat_2954116742|60764","explicit.stat_2954116742|8904"]),"Megalomaniac uses two exact notables");
        Check(Trade.Make(results["From Nothing"])!.Filters.Single().Id=="explicit.stat_2422708892|45918","From Nothing option");
        foreach(var r in results.Values){
            var t=Trade.Make(r)!;
            var payload=Uri.UnescapeDataString(t.Url[Trade.Prefix.Length..]);
            using var json=JsonDocument.Parse(payload);
            var q=json.RootElement.GetProperty("query");
            Check(q.GetProperty("type").GetString()==r.Item.Base&&t.Filters.All(f=>payload.Contains(f.Id))&&!payload.Contains("Item Level:"),"Query includes correct base and options · "+r.Item.Identity);
            if(r.Item.Variant!=null)Check(!Manual.Compatible(r.Item,r.Item,out _)&&!r.Price.Reference&&r.Price.Confidence=="None","Variant name alone never prices "+r.Item.Name);
        }
    }
}
