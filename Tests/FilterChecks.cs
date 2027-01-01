using Facet;
using FacetLink;
using System.IO;
using System.Text.Json;

internal static partial class QA
{
    // Synthetic advanced copies for both applications. No captured identifiers,
    // current listings, network calls or local user settings.
    static int FilterChecks(string path)
    {
        var samples=Read("comparison-cases");
        var ambiguous=C.Stats.Where(x=>x.Value.Trade.TryGetValue("explicit",out var ids)&&ids.Distinct().Count()>1).ToList();
        Check(ambiguous.Count==27&&TradeFamily.All.Length==ambiguous.Count&&
            ambiguous.All(x=>TradeFamily.Match(x.Key,x.Value.Trade["explicit"].ToHashSet())?.Label==x.Key),
            "Review new or changed ambiguous labels and candidates before the next pairing");
        Check(ambiguous.Select(x=>string.Join(',',x.Value.Trade["explicit"].Order())).Distinct().Count()==26,
            "Two rarity labels share one set of IDs");
        Check(new StatLine("20(15-25)% reduced Movement Speed Penalty while Readied",C,false).Direction==1,
            "Reducing a movement penalty by more is beneficial");
        var analyst=new Analyst(C,new Market("",false));
        CheckMaps(analyst);
        Brief Card(string text)=>Cards.Paired(analyst.Read(text),"Game data changed · verify tiers and ranges");
        var output=samples.ToDictionary(p=>p.Key,p=>new {Text=p.Value,Summary=p.Key is "gloves" or "shield"?
            Card(p.Value):Cards.Paired(analyst.Read(p.Value),null)});
        foreach(var (name,effect,id,magnitude) in new[]{
            ("Chronomancy Coffer Relic of Prestige","Monsters have 5% reduced Attack, Cast and Movement Speed\n9% chance to Avoid gaining an Affliction","3909654181",5),
            ("Temporal Incense Relic of Prestige","Monsters have 7% reduced Attack, Cast and Movement Speed\n9% chance to Avoid gaining an Affliction","3909654181",7),
            ("Urn Relic of the Pathfinder","18% reduced Slowing Potency of Debuffs on You","978111083",18),
            ("Seal Relic of the Pathfinder","18% reduced Slowing Potency of Debuffs on You","978111083",18)}){
            var brief=Card($"Item Class: Relics\nRarity: Magic\n{name}\n--------\nItem Level: 80\n--------\n{effect}");
            Check(brief.Focus.Any(x=>x.StatId=="sanctum.stat_"+id&&x.Minimum==null&&x.Maximum==-magnitude),
                "Relic reduction maximum matches copied roll on "+name);
        }
        bool Has(Brief b,string id)=>b.Resolved?.Any(r=>r.StatId=="explicit.stat_"+id)==true;
        Check(Has(output["ruby"].Summary,"4147897060")&&Has(output["charm"].Summary,"2541588185"),
            "Block belongs to the jewel, Duration belongs to the charm");
        var magic=output["charm"].Summary;
        Brief Full(string text)=>Cards.Paired(analyst.Read(text),null);
        var runic=output["runic"].Summary;
        var coat=samples["runic"];
        Check(runic.Identity is {Ward:84,Runes:true}&&Has(runic,"53045048")&&Has(runic,"124859000")&&
            Full(coat.Replace("Runic Ward: 84","Runic Ward: 0")).Resolved==null&&
            !Has(Full(coat.Replace("165(147-176)","165(146-176)")),"53045048"),
            "A matching Runeforged base, Ward and printed range are required");
        var quality=samples["lifeQuality"];
        var beads=output["lifeQuality"].Summary;
        Check(beads.Basis is {Catalyst:true}&&beads.Identity?.CatalystLine=="Quality (Life Modifiers): +2% (augmented)"&&
            Has(beads,"2866361420")&&Has(beads,"3981240776")&&
            !Has(Full(quality.Replace("— Armour }","— Armour — 2% Increased }")),"2866361420")&&
            !Has(Full(quality.Replace("32(30-33)","32")),"3981240776")&&
            Full(quality.Replace("— 2% Increased","— 3% Increased")).Resolved==null&&
            Full(quality.Replace("Life Modifiers","Life?")).Resolved==null,
            "Only unchanged, ranged affixes on a matching catalyst item qualify");
        Check(output["combined"].Summary.Resolved is [{StatId:"explicit.stat_691932474",Value:145,Label:"+145 to Accuracy Rating"}]&&
            Card(samples["combined"].Replace("79(73-97)","128(73-97)")).Resolved==null,
            "Two independently named local rolls may add up to a single verified editor row");
        Check(!magic.CanCompare&&magic.Focus.Length==2&&magic.Focus.Any(x=>x.StatId=="explicit.stat_2541588185"&&x.Minimum==30)
            &&magic.Focus.Any(x=>x.StatId=="explicit.stat_1873752457"&&x.Minimum==.18),
            "Optional two-roll charm comparison with no extra automatic lookup");
        Check(Has(output["wand"].Summary,"586295982")&&Has(output["focus"].Summary,"3217704906")&&
            Has(output["staff"].Summary,"2886964002")&&Has(output["vigil"].Summary,"586295982"),
            "Three spell damage identities and unique variant");
        Check(Card(samples["vigil"]).Caution!=null,"Version mismatch suppresses automatic resolution on a unique");
        Check(!Has(Card(samples["charm"].Replace("Clinician's\" (Tier: 2)","Clinician's\" (Tier: 1)")),"2541588185")&&
            !Has(Card(samples["charm"].Replace("33(31-35)","53(31-35)")),"2541588185"),
            "Wrong charm tier or value never supplies a duration match");
        var gloves=output["gloves"].Summary;
        var shield=output["shield"].Summary;
        foreach(var b in new[]{gloves,shield}){
            Check(Has(b,"3484657501")&&Has(b,"4052037485")&&b.Caution==null&&b.CatalogueNotice!=null,
                "Matched local defences with an advisory patch notice");
        }
        Check(Has(output["belt"].Summary,"809229260")&&Has(output["amulet"].Summary,"3489782002"),
            "Global belt and amulet rolls");
        Check(!Has(output["belt"].Summary,"3489782002"),"Conditional belt ES stays native");
        Check(gloves.Focus is [{Minimum:20.25},{Minimum:32}]&&gloves.Reason.Contains("Leech needs physical")&&
            gloves.Metrics[0].Value=="3 T1 + 1 T2"&&gloves.Metrics[1].Value!="Strong","Conditional leech, unchanged tiers, damage average and Dexterity");
        Check(gloves.Totals is [{Property:"ar",Minimum:160}],"59 ES stays below threshold");
        Check(Card(samples["gloves"].Replace("Shield: 59","Shield: 60")).Totals?.Any(x=>x is {Property:"es",Minimum:48})==true,
            "60 ES reaches comparison threshold");
        Check(shield.Focus is [{Minimum:54}]&&shield.Totals is [{Property:"ar",Minimum:392},{Property:"es",Minimum:131}],
            "Current shield defences, combined resistances");
        Check(output["bow"].Summary.Totals is [{Property:"pdps"},{Property:"edps"}],"Dual weapon DPS");
        string full=samples["gloves"];
        Check(GearComparison.GloveSummary(Parse(full.Replace("+36(34-36) to Dexterity","+31(30-33) to Dexterity").Replace(
            "\"of the Wind\" (Tier: 1)","\"of the Wind\" (Tier: 4)")),"+28 Life")==null,"Conflicting roll keeps its warning");
        var noDex=Parse(full[..full.IndexOf("{ Suffix Modifier \"of the Wind",StringComparison.Ordinal)]);
        Check(GearComparison.GloveSummary(noDex,"+28 Life")?.Contains("200 Armour")==true&&
            GearComparison.GloveSummary(noDex,"Check crafting before listing")==null,"Life alone cannot conceal the finished defence");
        int life=full.IndexOf("{ Suffix Modifier \"of the Lamprey",StringComparison.Ordinal);
        int mana=full.IndexOf("{ Suffix Modifier \"of the Desperate",StringComparison.Ordinal);
        foreach(string copy in new[]{full,full[..mana],full[..life]+full[mana..]}){
            var item=Parse(copy);
            var members=Synergy.Candidates(item).SelectMany(f=>f.Members.Keys).Distinct().ToArray();
            Check(item.Explicits.Count()==(copy==full?6:5)&&item.Explicits.Count(a=>a.Lines.Count==2)==2,
                "Two hybrid prefixes stay grouped");
            Check(!members.Any(m=>m.Lines.Any(l=>l.Shape.Contains("leech")))&&
                members.Any(m=>m.Lines.Any(l=>l.Shape.Contains("lightning damage to attacks"))),"Leech has no offensive vote");
        }
        Check(Synergy.Candidates(Parse(samples["bracers"])).Any(f=>f.Members.Keys.Any(m=>m.Lines.Any(l=>l.Shape.Contains("attack speed")))),
            "Attack speed retains its weight");
        Check(Synergy.Candidates(Case("fulgent")).Any(f=>f.Members.Keys.Any(m=>m.Lines.Any(l=>l.Shape=="#% increased attack damage"))),
            "Attack damage retains its weight");
        var merged=Card(full.Replace("{ Prefix Modifier \"Hallowed\" (Tier: 1) — Armour, Energy Shield }\n",""));
        Check(!Has(merged,"3484657501"),"Missing affix header cannot resolve a local ID");
        Check(!Has(Card(full.Replace("\"Hallowed\" ","")),"3484657501"),"Unprinted affix name stays native");
        Check(!Has(Card(full.Replace("Prefix Modifier \"Hallowed\"","Fractured Prefix Modifier \"Hallowed\"")+"\n--------\nFractured Item"),
            "3484657501"),"Special prefix stays native");
        Check(!Has(Card(full.Replace("\"Hallowed\" (Tier: 1)","\"Hallowed\" (Tier: 4)")),"3484657501"),
            "Conflicting tier stays native");
        if(failures!=0)return 1;
        File.WriteAllText(path,JsonSerializer.Serialize(output));
        Console.WriteLine($"Facet comparison checks passed: {passes}.");
        return 0;
    }
}
