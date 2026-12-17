using Facet;
using System.IO;
internal static partial class QA{
    // Test against current local pools, not a list of jewels curated for the scorer.
    // These are synthetic inputs. They test wiring and policy, never desirability or probability of a sale.
    static void PairSweep(){
        var e=new Analyst(C,new Market("",false));
        var report=new List<string>{"Synthetic endpoints · no price or sales data. One high pair per legal two-group combination, plus minimum rolls for named interactions."};
        var fails=new List<string>();
        var actual=new HashSet<string>();
        bool Allowed(ModDef x,ModDef y)=>!x.Exclusions.Intersect(y.Exclusions).Any()&&!x.Blocked.Intersect(y.Tags).Any()&&!y.Blocked.Intersect(x.Tags).Any();
        int n=0,recognised=0,high=0,low=0,extras=0;
        var accepted=new List<string>();
        foreach(string name in new[]{"Emerald","Sapphire","Ruby","Diamond"}){
            var b=C.Bases[name];var pool=C.Pool(b).All.Where(x=>x.Kind=="Jewel").OrderBy(d=>d.Group).ToArray();
            int count=0,rules=0,alerts=0,verified=0;
            for(int j=0;j<pool.Length;j++)for(int k=j+1;k<pool.Length;k++){
                var x=pool[j];var y=pool[k];if(!Allowed(x,y))continue;
                var key=x.Group+" + "+y.Group;
                var a=e.Read(ItemText(name,[x,y]));
                count++;
                if(a.Item.Partial||!a.Item.Explicits.Select(m=>m.Def!).ToHashSet().SetEquals([x,y])){fails.Add(name+" unresolved "+key);continue;}
                bool have=Combinations.Recognised(true,x.Group,y.Group);
                bool highlight=a.HighlightPair;
                if((a.Pair!=null)!=have||highlight&&a.Verdict!=Verdict.Investigate||a.Price.Ex!=null||a.Item.Open("Prefix")+a.Item.Open("Suffix")!=2)fails.Add(name+" verdict "+key);
                var t=Trade.Make(a)!;
                if(t.Filters.Count>2||t.Filters.DistinctBy(s=>s.Id).Count()!=t.Filters.Count||!t.Filters.All(s=>C.TradeIds.Contains(s.Id)&&a.Item.Mods.Contains(s.From!)))fails.Add(name+" ids "+key);
                if(!have)continue;
                actual.Add(key);rules++;
                alerts+=highlight?1:0;
                if(t.Filters.Count==2)verified++;
                accepted.Add(name+" | "+key+" | "+a.Pair?.Use+" | "+a.Title+" | "+t.Filters.Count+" / 2 filters");
                if(t.Filters.Count!=Trade.Choices(a).Count)fails.Add(name+" verified stat dropped "+key);
                var minimum=e.Read(ItemText(name,[x,y],1));low++;
                if(minimum.HighlightPair||minimum.Price.Ex!=null)fails.Add(name+" false low flag "+key);
            }
            report.Add($"{name} · {count} legal combinations tested · {rules} named pairs · {alerts} strong-pair alerts at the high end · {verified} pairs with two verified filters.");
            n+=count;recognised+=rules;high+=alerts;
            var attack=pool.FirstOrDefault(x=>x.Group=="AttackDamage");var speed=pool.FirstOrDefault(x=>x.Group=="IncreasedAttackSpeed");
            if(attack==null||speed==null)continue;
            foreach(var filler in pool.Where(m=>Allowed(m,attack)&&Allowed(m,speed))){
                var a=e.Read(ItemText(name,[attack,speed,filler]));
                if(a.Item.Partial){fails.Add(name+" unresolved third "+filler.Group);continue;}
                var core=Trade.Make(a)!.Filters.Select(f=>f.From!.Id).ToHashSet();
                extras++;
                if(a.Verdict!=Verdict.Investigate||!core.Contains(attack.Group)||!core.Contains(speed.Group))fails.Add(name+" lost attack core with "+filler.Group+" "+string.Join(",",core));
                if(filler.Group is "ShadeLife" or "ShadeDuration" or "CompanionDamage" or "MinionDamage" or "MinionLife" or "MinionAttackSpeedAndCastSpeed" or "PoisonDuration" or "MarkDuration" or "OfferingLife" or "TrapCooldownRecovery" or "FlaskManaRecovery"&&core.Contains(filler.Group))fails.Add(name+" unrelated condition retained "+filler.Group);
            }
        }
        // Count only group pairs which can occur together in at least one ordinary equipment pool.
        var seen=new HashSet<string>();var samples=new List<string>();
        foreach(var (name,b) in C.Bases.Where(x=>x.Value.Type!="Jewel").OrderBy(k=>k.Value.Level)){
            if(!seen.Add(b.Pool.ToString()))continue;
            var pool=C.Pool(b).All.Where(m=>m.Kind=="Item"&&m.Level<=85&&m.Side is "Prefix" or "Suffix")
                .GroupBy(m=>m.Group).Select(g=>g.MaxBy(x=>x.Level)!).OrderBy(m=>m.Group).ToList();
            for(int j=0;j<pool.Count;j++)for(int k=j+1;k<pool.Count;k++){
                var x=pool[j];var y=pool[k];
                if(!Combinations.Recognised(false,x.Group,y.Group)||!Allowed(x,y))continue;
                string key=x.Group+" + "+y.Group;if(samples.Contains(key))continue;
                var a=e.Read(ItemText(name,[x,y]));if(a.Item.Partial||a.Item.SpecialBase||a.Pair==null)continue;
                samples.Add(key);
                var t=Trade.Make(a)!;
                if(t.Filters.Any(f=>!C.TradeIds.Contains(f.Id))||a.Price.Ex!=null||a.Pair.Members.Any(m=>!m.Clear))fails.Add(name+" gear pair "+key);
                accepted.Add(name+" | "+key+" | "+a.Pair.Use+" | "+a.Title+" | "+t.Filters.Count+" / 2 filters");
            }
        }
        string msg=$"Combinations · {n} high jewel pairs, {low} low controls, {extras} third-affix cases, {actual.Count} distinct named jewel pairs, {samples.Count} gear pairs, {fails.Count} failed.";
        Console.WriteLine(msg);
        report.Add(msg);report.AddRange(fails);report.AddRange(accepted);
        File.WriteAllLines("Verification/Pair checks.txt",report);
        Check(n==18379&&recognised>=274&&high>200&&extras==230&&actual.Count>=145&&samples.Count>=171,"Pair coverage across four jewel types and equipment");
        Check(fails.Count==0,"Pair invariants "+string.Join(" | ",fails.Take(6)));
    }
}
