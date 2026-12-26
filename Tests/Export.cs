using Facet;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Facet.TextUtil;
internal static partial class QA{
    static void ExportReplays(){
        var x=JsonSerializer.Deserialize<string[][]>(File.ReadAllText("Tests/export-lines.json"))!;
        var report=new List<string>();
        int exact=0,ambiguous=0,wrong=0;
        foreach(string[] r in x){
            var header="Item Class: "+r[0]+"\nRarity: Rare\nReplay\n"+r[1]+"\n--------\nItem Level: 85\n--------\n";
            var i=Parse(header+r[4]);
            var a=i.Explicits.FirstOrDefault();
            if(a!=null&&a.Clear&&a.Def?.Id==r[2]&&(r[3]=="0"?a.Tier==null:a.Tier==Int(r[3])))exact++;
            else {
                if(a?.Clear==true)wrong++;else ambiguous++;
                report.Add(r[1]+" / "+r[2]+" / "+r[4].Replace("\n"," · ")+" / "+a?.Def?.Id+" / "+a?.Issue+" / "+string.Join(" ",i.Warnings));
            }
        }
        var totals=$"Export v{C.Build} · {exact}/{x.Length} matched, {ambiguous} unresolved, {wrong} confident disagreements.";
        File.WriteAllLines("Verification/Export replay.txt",new[]{totals}.Concat(report));Console.WriteLine(totals);
        Check(wrong==0&&exact>.98*x.Length,"Current export replays");
        var samples=JsonSerializer.Deserialize<Dictionary<string,string[]>>(File.ReadAllText("Tests/acceptance.json"))!;
        List<string> eval=new();var engine=new Analyst(C,new Market("",false));
        int positives=0,controls=0,detected=0,alarm=0,reviews=0,reviewed=0;
        foreach(var (name,pair) in samples){
            var r=engine.Read(pair[1]);string label=pair[0];
            bool high=r.Verdict is Verdict.Investigate or Verdict.Base;
            if(label=="strong"){positives++;if(high)detected++;}
            if(label=="ordinary"){controls++;if(r.Noteworthy)alarm++;}
            if(label=="review"){reviews++;if(r.Verdict==Verdict.Review)reviewed++;}
            string line=$"{name,-26} {label,-12} {r.Verdict,-14} {r.Quality,-12} {r.SynergyHint,-28} {r.Reason}";
            eval.Add(line);if(r.Item.Partial)eval.Add("    "+string.Join(" ",r.Item.Warnings.Concat(r.Item.Mods.Select(m=>m.Issue))));
            Check(r.Price.Ex==null,"No invented valuation for "+name);
        }
        string stats=$"Hand-labelled examples · highlighted {detected}/{positives}, ordinary examples flagged {alarm}/{controls}, review {reviewed}/{reviews}.";
        Console.WriteLine(stats);
        File.WriteAllLines("Verification/Acceptance.txt",new[]{stats,"Local checks on generated examples. Labels express intended triage, not market outcomes."}.Concat(eval));
        Check(positives==detected&&controls>0&&alarm==0&&reviews==reviewed,"Labelled decisions");
        string clash=Cases["split-jewel"].Replace("Kinship","Monk's").Replace("Companions deal 18(12-18)% increased Damage","12(9-12)% increased Damage with Quarterstaves");
        var conflict=engine.Read(clash);
        Check(conflict.Item.Partial&&conflict.Item.Explicits.Count(m=>m.Conflict)==2&&conflict.Item.Open("Prefix")==null,"Weapon jewel modifier exclusion");
        string amulet=Cases["chance"].Replace("Belts","Amulets").Replace("Heavy Belt","Solar Amulet").Split("{ Implicit")[0]+"+15 to Spirit (implicit)";
        var implicitRoll=engine.Read(amulet);
        Check(implicitRoll.Item.Mods[0].Within==1&&implicitRoll.Verdict==Verdict.Base,"Implicit roll on normal amulet");
        var special=engine.Read("Item Class: Amulets\nRarity: Rare\nStorm Eye\nSolar Amulet\n--------\nItem Level: 82\n--------\n{ Suffix Modifier }\n+3 to Level of all Projectile Skills");
        Check(!special.Craft.Any(s=>s.Has("spell skills")||s.Has("minion skills")),"Skill level families cannot coexist");
        Check(C.AugmentDetails.Count==319&&C.Runes.Values.All(x=>x.Length>0),"All slot effects present");
        Check(C.AugmentDetails["Greater Storm Rune"].Bonded.Length==4&&C.Runes["Greater Storm Rune"].Length==3,"Bonded bonuses separate");
        var rare=engine.Read(Cases["armour"]);
        var similar=Trade.Make(rare,similar:true)!;
        Check(Trade.Make(rare)!.Properties.Any(s=>s.Contains("2452"))&&similar.Filters.Count<=2&&Uri.UnescapeDataString(similar.Url).Contains("armour.chest")&&!Uri.UnescapeDataString(similar.Url).Contains("Soldier Cuirass"),"Exact armour and alternative gear");
        Check(Trade.Make(engine.Read(Cases["high-bow"]))!.Properties.Any(s=>s.Contains("438")),"Physical DPS search");
        Check(Trade.Make(engine.Read(Cases["bow-jewel"]),similar:true)==null,"Keep jewel subtype");
    }
    static void PriceEvidence(){
        using var sample=JsonDocument.Parse(File.ReadAllBytes("Research/scout-pairs.json"));
        var rows=Market.ReadPairs(sample.RootElement);
        long now=Market.Now;
        var m=new Market("",false);m.Put(new Snapshot(Settings.League,"Exchange",now-3600,rows),false);
        var engine=new Analyst(C,m);
        int adequate=0,thin=0,conflict=0,noPair=0,high=0;
        List<string> result=new();
        foreach(var rune in C.Runes.Keys.Order()){
            var r=engine.Read("Item Class: Augment\nRarity: Currency\n"+rune+"\n--------\nStack Size: 1/10");
            var q=r.Price;
            if(q.Ex.HasValue)adequate++;
            else if(q.Thin)thin++;else if(q.Disputed)conflict++;else noPair++;
            if(r.Noteworthy&&q.Alert)high++;
            var detail=q.Disputed?string.Join(" | ",q.Rates.Select(p=>$"{p.Currency} {p.Count} traded ≈{Quote.Full(p.Ex)} Ex")):q.Evidence;
            result.Add($"{rune,-42} {q.Value,-15} {q.Confidence,-9} {r.Title,-21} {detail}");
            Check(q.Ex.HasValue?q.Ex>0&&q.Confidence!="None"&&!q.Disputed:
                q.Confidence=="None"&&Cards.Summarize(r).ExchangeEx==null,"Eligible quote or no automatic estimate "+rune);
            if(rune=="Aldur's Legacy")Check(q.Unit?.EndsWith(" Div")==true&&q.Confidence=="Low"&&q.Ex>3000&&r.Title.Contains("Destructive"),"No direct pair, liquid Div observation, destructive effect");
            if(rune=="Greater Storm Rune")Check(q.Disputed&&q.Rates[0].Ex is >2.10 and <2.12&&q.Rates.Length>=2&&q.Ex==null&&Cards.Summarize(r).ExchangeEx==null,"Larger Ex market visible with dissent and no stack amount");
            if(rune=="Perfect Glacial Rune")Check(q.Ex==null&&q.Thin&&q.Alert,"Thin high-value markets");
        }
        string stamp=DateTimeOffset.FromUnixTimeSeconds(long.Parse(File.ReadAllText("Research/scout-pairs-epoch.txt").Trim())).ToString("u");
        string total=$"Fixed completed hour starting {stamp}. {rows.Count} traded instruments, {C.Runes.Count} socketables · {adequate} unit quotes, {thin} thin, {conflict} conflicts suppressed, {noPair} no pairing. {high} high-value flags.";
        File.WriteAllLines("Verification/Exchange replay.txt",new[]{total,"Historical fixture for tests only. Freshness set to one hour to replay that hour."}.Concat(result));
        Console.WriteLine(total);
        Check(adequate+thin+conflict+noPair==319,"All exchange results classified");
        var test=new Market("",false);
        var item=Case("rune");
        Quote Value(PairPrice[] ps){
            test.Put(new Snapshot(Settings.League,"Exchange",now-5600,[new Observation(item.Base,ps[0].Ex,ps[0].Count,Pairs:ps)]),false);
            return Pricing.Price(item,test,now);
        }
        Check(Value([new("Ex",300,2,2),new("Chaos",260,1,6)]).Ex==null,"Disputed liquid rates");
        Check(Value([new("Ex",300,2,2),new("Chaos",260,.35,2.1)]).Ex==8,"Concordant prices retain main pair");
        // The item price and settlement rate must be for the same hour.
        Quote Converted(int age=5600,int volume=9000,int backup=7000,double ex=5.24,int rateVolume=1500,double rate=11.65){
            PairPrice[] prices=[new("Chaos",volume,.42,4.893),new("Ex",backup,ex,ex)];
            test.Put(new Snapshot(Settings.League,"Exchange",now-age,[
                new Observation(item.Base,ex,backup,Pairs:prices),
                new Observation("Chaos Orb",rate,rateVolume,Pairs:[new("Ex",rateVolume,rate,rate)])
            ]),false);
            return Pricing.Price(item,test,now);
        }
        Check(Converted() is {Confidence:"Medium",Ex:>19.57 and <19.58},"Corroborated Chaos price for four units");
        Check(Converted(age:9001).Confidence=="Low"&&Converted(backup:95).Confidence=="Low","Old and thin comparisons");
        Check(Converted(rateVolume:999).Confidence=="Low"&&Converted(rate:12).Confidence=="Low","Settlement rate checked");
        Check(Converted(ex:6.25).Confidence=="Low"&&Converted(ex:8).Ex==null,"Differentiate uncertainty and major conflict");
        Check(Value([new("Chaos",8900,.42,4.89)]).Confidence=="Low","Conversion without corroboration");
        Check(Value([new("Ex",3900,2,2),new("Chaos",3500,.42,2.52)]).Confidence=="Low","Material gap even on direct rate");
        using var wrong=JsonDocument.Parse("""[{"CurrencyExchangeSnapshotId":1,"CurrencyOne":{},"CurrencyTwo":{},"CurrencyOneData":{},"CurrencyTwoData":{}},{"CurrencyExchangeSnapshotId":2}]""");
        try{Market.ReadPairs(wrong.RootElement);Check(false,"Mixed snapshot accepted");}catch(InvalidDataException){Check(true,"Mixed snapshots refused");}
        var market=new Market("",false);
        market.Put(new Snapshot(Settings.League,"Ninja-Armours",now-100,[new Observation("Goldrim|Felt Cap",25,100,Properties:["+ (8-11) to maximum Life"])]),false);
        Check(Pricing.Price(Case("unique"),market,now).Ex==null,"Conflicting unique listing properties");
    }
}
