using Facet;
using System.IO;
using System.Diagnostics;
using static Facet.TextUtil;
internal static partial class QA{
    static void Appraisal(){
        var offline=new Market("",false);
        var analyst=new Analyst(C,offline);
        var market=new Market("Local/Market");
        var live=new Analyst(C,market);
        var checks=Cases.ToDictionary(p=>p.Key,p=>analyst.Read(p.Value));
        List<string> summary=new();
        foreach(var (key,raw) in Cases.Concat(Refs)){
            var r=live.Read(raw);
            summary.Add($"{key,-31} {r.Verdict,-12} {r.Quality,-14} {r.Synergy,-11} {r.SynergyHint,-28} {r.Price.Value,-15} {r.Price.Confidence} · {r.Reason}");
        }
        File.WriteAllLines("Verification/Appraisal report.txt",summary);
        Result G(string key)=>checks[key];
        Check(G("bow-jewel").Verdict==Verdict.Investigate&&G("bow-jewel").Fit.Count==4,"Coherent bow jewel");
        Check(G("split-jewel").Fit.Count<3&&G("split-jewel").Verdict!=Verdict.Investigate,"Perfect but conflicting");
        Check(G("caster-jewel").Fit.Name=="Cold spells"&&G("caster-jewel").Fit.Count==4&&G("caster-jewel").Verdict==Verdict.Investigate,"Coherent caster jewel");
        Check(G("minions").Fit.Count==3&&G("minions").Fit.Name=="Minion builds"&&G("minions").Verdict==Verdict.Investigate,"Coherent minion jewel");
        foreach(var (j,label) in new[]{("bleed","Bleed attacks"),("poison","Poison attacks"),("shock","Shock"),("curse","Curse support"),("trigger","Triggered spells"),("impale","Impale attacks")})
            Check(G(j).Fit.Name==label&&G(j).Verdict==Verdict.Investigate&&G(j).Fit.Count==G(j).Item.Explicits.Count(),j+" alignment");
        Check(G("low-jewel").Verdict==Verdict.Review&&G("low-jewel").Quality=="Low rolls","Coherent but low jewel");
        Check(G("armour").Notes.Any(n=>n.Contains("2,725 Armour")&&n.Contains("about 2,725")),"Armour reference");
        Check(G("high-bow").Notes.Any(n=>n.Contains("about 636")),"Physical DPS reference");
        Check(G("chance").Item.CharmSlots==2,"Use copied belt slot count");
        Check(G("armour").Verdict==Verdict.Investigate&&G("armour").Fit.Count==5,"Defensive chest");
        Check(G("high-bow").Fit.Count==5&&G("high-bow").Top==5&&G("high-bow").Verdict==Verdict.Investigate,"High physical bow");
        Check(G("boots").Verdict==Verdict.Investigate&&G("boots").Top==4,"Movement boots");
        Check(G("low-roll").Verdict!=Verdict.Investigate&&G("high-roll-low-tier").Quality=="Lower tiers","Weak tiers protected from grade inflation");
        Check(G("unique").Quality=="Max rolls"&&G("unique-low").Quality=="Low rolls","Unique comparison");
        Check(G("unid").Verdict==Verdict.Identify,"Unidentified");
        Check(G("corrupt").Price.Ex==null&&G("corrupt").Verdict==Verdict.Review,"Corrupt");
        Check(G("chance").Verdict==Verdict.Base&&G("bad-base").Verdict==Verdict.Review&&G("bad-base").Craft.Count==0,"Chance restriction");
        Check(G("base81").Craft.First().Contains("Next at iLvl 82")&&G("base82").Craft.First().Contains("35%"),"Base breakpoint 81/82");
        Check(G("exceptional").Verdict==Verdict.Base,"Oversockets");
        Check(G("plain-armour").Verdict==Verdict.Investigate&&G("plain-armour").Item.Partial&&G("plain-armour").Synergy=="Provisional","Unresolved hybrid keeps its 2 verified top stats");
        Check(checks.Values.All(r=>r.Price.Ex==null),"No prices offline");
        Check(analyst.Read(Refs["EE.HighDamageRareItem"]).Noteworthy,"Retired fractured crossbow");
        Check(analyst.Read(Refs["Sidekick.ArmourParsing.0"]).Item.Explicits.Count(m=>m.Clear)==6,"Crafted essence");
        var sw=Stopwatch.StartNew();
        var times=new List<double>();
        for(int i=0;i<30;i++)foreach(var raw in Cases.Values){
            sw.Restart();live.Read(raw);times.Add(sw.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        Console.WriteLine($"Local analysis · {times.Count} calls · p50 {times[times.Count/2]:0.00} ms p95 {times[(int)(.95*times.Count)]:0.00} ms");
    }
    static void Prices(){
        long now=Market.Now;
        Snapshot Snap(string source,params Observation[] data)=>new(Settings.League,source,now-3700,data.ToList());
        Quote Q(string item,params Snapshot[] snapshots){
            Market market=new("",false);foreach(var s in snapshots)market.Put(s,false);
            return Pricing.Price(Case(item),market,now);
        }
        string name="Goldrim|Felt Cap";
        var n=Snap("Ninja-Armours",new Observation(name,15,50));
        var s=Snap("Scout-armour",new Observation(name,13,70,true,ObservedAt:now-7200));
        var e=Snap("Exchange",new Observation("Greater Storm Rune",4,250));
        Check(Q("unique",n,s).Reference&&Q("unique",n,s).Ex==14&&Q("unique",n,s).Confidence=="Low","Unique group reference");
        Check(Q("corrupt",n,s).Ex==null,"Corrupt no floor");
        Check(Q("unique",Snap("Scout-armour",new Observation(name,44,100))).Ex==null,"An undated Scout price is withheld");
        Check(Q("unique",Snap("Scout-armour",new Observation(name,44,100,ObservedAt:now-90000))).Ex==null,"Old bucket withheld despite fresh fetch");
        Check(Q("unique",Snap("Scout-armour",new Observation(name,44,100,ObservedAt:now-10))).Ex==null,"Observation newer than fetch");
        Check(Q("unique",n with{League="Standard"}).Ex==null,"Wrong league");
        Check(Q("unique",n with{At=now-30000}).Ex==null,"Stale ask");
        Check(Q("unique",n with{At=now+7200}).Ex==null,"Future price");
        Check(Q("unique",Snap("Ninja-Armours",new Observation(name,3,7))).Ex==null,"Sparse");
        Check(Q("unique",Snap("Ninja-Armours",new Observation("Goldrim|Runemastered Felt Cap",80,700))).Ex==null,"Variant");
        Check(Q("unique",n,Snap("Scout-armour",new Observation(name,280,18,ObservedAt:now-7200))).Ex==null,"Divergent");
        Check(Q("unique",Snap("Ninja-Armours",new Observation(name,2,43),new Observation(name,24,7))).Ex==null,"Ambiguous quotes");
        Check(Q("rune",e).Ex==16&&Q("rune",e).Confidence=="Medium","Stacked item");
        Check(Q("rune",e with{At=now-10801}).Ex==null,"Stale exchange");
        Check(Q("rune",Snap("Exchange",new Observation("Greater Storm Rune",2,4))).Ex==null,"Tiny exchange");
        Check(Q("rune",Snap("Exchange",new Observation("Storm Rune",2,40))).Ex==null,"Wrong rune");
        Check(Q("bow-jewel",n,s,e).Ex==null,"Rare cannot borrow unique or rune quote");
        Check(Manual.Compatible(Case("bow-jewel"),Case("bow-jewel"),out _),"Matching item");
        Check(!Manual.Compatible(Case("bow-jewel"),Case("split-jewel"),out _),"Different affixes");
        Check(!Manual.Compatible(Case("unique"),Case("unique-low"),out _),"Mismatched rolls");
        Check(!Manual.Compatible(Case("unique"),Case("corrupt"),out _),"Mismatched state");
        Check(!Manual.Compatible(Case("base81"),Case("base82"),out _),"Mismatched ilvl");
        Quote ManualPrices(params double[] values)=>Manual.Evaluate(values.Select((v,i)=>new Manual.Entry("seller"+i,v)));
        Check(ManualPrices(1,21,22,22,23,24,25).Ex is >21 and <24,"Cheap outlier");
        Check(ManualPrices(1,2,5,11,45,57).Ex==null,"Incoherent asks");
        Check(ManualPrices(10,11,12,13).Ex==null,"Fewer than five");
        Check(Manual.Evaluate(Enumerable.Range(1,10).Select(k=>new Manual.Entry("duplicate",k))).Ex==null,"Duplicate seller");
    }
}
