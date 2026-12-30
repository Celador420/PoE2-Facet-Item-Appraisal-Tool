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
        var analyst=new Analyst(C,new Market("",false));
        Brief Card(string text)=>Cards.Paired(analyst.Read(text),"Game data changed · verify tiers and ranges");
        var output=samples.ToDictionary(p=>p.Key,p=>new {Text=p.Value,Summary=Card(p.Value)});
        bool Has(Brief b,string id)=>b.Resolved?.Any(r=>r.StatId=="explicit.stat_"+id)==true;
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
