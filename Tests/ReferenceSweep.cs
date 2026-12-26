using Facet;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Facet.TextUtil;
internal static partial class QA{
    static string PrintThreshold(string s,bool hi,bool adv=false)=>
        Regex.Replace(s,@"\(([\d.]+)–([\d.]+)\)",z=>z.Groups[hi?2:1].Value+(adv?"("+z.Groups[1].Value+"-"+z.Groups[2].Value+")":""));
    static string MagicCopy(string name,int level,string text,string rarity="Magic")=>"Rarity: "+rarity+"\n"+(rarity=="Rare"?"QA Copy\n":"")+name+"\n--------\nItem Level: "+level+"\n--------\n"+text;
    static string Marked(ReferenceBook b,int pool,ReferenceMod row,bool hi=true){
        var family=b.Ids[pool].Select(id=>b.Mods[id]).Where(x=>x.Family==row.Family&&x.Side==row.Side);
        int tier=family.Count(x=>x.Level>row.Level)+1;
        return "{ "+row.SideName+" Modifier \""+row.Name+"\" (Tier: "+tier+") }\n"+PrintThreshold(row.Text,hi,true);
    }
    static void IntegratedSweep(Analyst a,ReferenceBook b){
        var first=b.Bases.GroupBy(kv=>kv.Value.Pool).ToDictionary(g=>g.Key,g=>g.First().Key);
        int levels=0,endpoints=0,under=0,plain=0,pairs=0,resolved=0,partial=0,alerts=0,raw=0;
        var discrepancies=new List<string>();
        var report=new List<string>();
        var missing=new SortedSet<string>();
        void Verify(bool ok,string context){
            if(!ok)discrepancies.Add(context);
        }
        foreach(var (name,def) in b.Bases){
            var core=C.GetBase(name);
            Check(core?.Type==def.Slot&&C.BaseOf(name,false)==name,"native base · "+name);
            var expected=b.Ids[def.Pool].Select(key=>b.Mods[key]).GroupBy(m=>(m.Family,m.Side)).ToDictionary(g=>g.Key,g=>g.ToArray());
            foreach(int lv in new[]{1,22,44,74,75,78,79,80,81,82,83,100}){
                levels++;
                var lines=b.Thresholds(def,lv);
                bool ok=lines.Length==expected.Count&&lines.All(line=>{
                    var group=expected[(line.Group,line.Top.Side)];
                    return group.Length==line.Count&&group.MaxBy(m=>m.Level)==line.Top&&
                        group.Where(m=>m.Level<=lv).MaxBy(m=>m.Level)==line.Here&&group.Where(m=>m.Level>lv).MinBy(m=>m.Level)==line.Next;
                });
                Verify(ok,$"Base levels {name} {lv}");
            }
            var normal=a.Read(MagicCopy(name,82,"","Normal"));
            Verify(normal.Levels.Length==expected.Count&&normal.Item.Reference==def,$"Normal appraisal · {name} · {normal.Levels.Length}/{expected.Count} "+string.Join(" ",normal.Item.Warnings));
            if(def.Slot is "Waystone" or "Tablet")Check(normal.Quality=="Base only"&&Trade.Make(normal)==null&&normal.Item.Open("Prefix")==null,"No gear advice on "+name);
            if(def.Slot!="Relic")continue;
            foreach(string id in b.Ids[def.Pool]){
                var m=b.Mods[id];
                foreach(bool high in new[]{true,false}){
                    var n=m.Side=="prefix"?m.Name+" "+name:name+" "+m.Name;
                    var text="Item Class: Relics\n"+MagicCopy(n,m.Level,PrintThreshold(m.Text,high));
                    var r=a.Read(text);
                    var t=Trade.Make(r);
                    var found=r.Item.Explicits.SingleOrDefault();
                    bool ok=!r.Item.Partial&&found?.Def?.Id==id&&found.Clear&&r.Item.Open(m.SideName)==0&&r.Item.Open(m.Side=="prefix"?"Suffix":"Prefix")==1;
                    Verify(ok,$"Plain relic {name} {id} {high} {found?.Issue} · "+string.Join(" ",r.Item.Warnings));
                    if(t?.Filters.Count==0)missing.Add(m.Family);
                    Verify(t!=null&&t.Filters.All(f=>C.TradeIds.Contains(f.Id)&&f.Id.StartsWith("sanctum.stat_")),"Relic filters "+id);
                    plain++;
                }
            }
        }
        foreach(var (pool,name) in first){
            var def=b.Bases[name];
            bool grade=def.Slot is not ("Waystone" or "Tablet")&&!name.StartsWith("Time-Lost ");
            foreach(var key in b.Ids[pool]){
                var row=b.Mods[key];
                foreach(bool hi in new[]{true,false}){
                    raw++;
                    var fx=Clean(PrintThreshold(row.Text,hi));
                    var fixture=new Pattern(row.Text);
                    var single=new StatLine(fx,C,false);
                    if(single.RadiusGroup=="")Verify(fixture.Fits(single),"Raw family "+name+" "+key+" "+fx);
                    else Verify(fixture.Raw.Has(single.RadiusGroup+" Passive"),"Passive group "+name+" "+key);
                    if(!grade)continue;
                    var item=Parse(MagicCopy(name,row.Level,Marked(b,pool,row,hi)));
                    var m=item.Explicits.SingleOrDefault();
                    bool ok=m!=null&&m.Def?.Id==key&&m.Clear&&m.Def.Group==row.Family&&m.Side==row.SideName;
                    if(ok)resolved++;
                    else partial++;
                    Verify(ok,$"Endpoint {name} {key} {hi} {m?.Issue} · "+string.Join(" ",item.Warnings));
                    endpoints++;
                }
                if(grade&&row.Level>1){
                    var item=Parse(MagicCopy(name,row.Level-1,Marked(b,pool,row)));
                    Verify(item.Partial&&item.Open("Prefix")==null&&b.FindPairs(item).Length==0,$"Below level {name} {key}");
                    under++;
                }
            }
        }
        foreach(var rule in b.Rules){
            var seen=new HashSet<string>();
            foreach(int pool in rule.Pools){
                string name=first[pool];var def=b.Bases[name];
                ReferenceMod? Pick(string group)=>b.Ids[pool].Select(k=>b.Mods[k]).Where(m=>m.Family==group).MaxBy(m=>m.Level);
                foreach(var left in rule.Need[0])foreach(var right in rule.Need[1]){
                    var x=Pick(left);var y=Pick(right);
                    if(x==null||y==null||x.Excludes.Intersect(y.Excludes).Any())continue;
                    pairs++;seen.Add(left);seen.Add(right);
                    var text=MagicCopy(name,85,Marked(b,pool,x)+"\n"+Marked(b,pool,y),def.Slot=="Relic"?"Magic":"Rare");
                    var r=a.Read(text);
                    var pair=r.Indexed.FirstOrDefault(q=>q.Rule==rule);
                    var trade=Trade.Make(r);
                    if(r.Noteworthy)alerts++;
                    Verify(pair!=null&&pair.First.Id==left&&pair.Second.Id==right&&r.Price.Ex==null&&trade!=null&&trade.Filters.All(x=>C.TradeIds.Contains(x.Id)),
                        $"Pair {name} · {rule.Title} {left} {right} {r.Title} {string.Join(" ",r.Item.Warnings)}");
                    if(pair?.Strong==true)Verify(r.Noteworthy,"Strong pair was missed · "+name+" "+rule.Title);
                    report.Add(Join(name,rule.Title,pair?.Grade,r.Title,string.Join(" + ",trade?.Filters.Select(s=>s.Id)??[])));
                }
            }
            Verify(seen.SetEquals(rule.Need.SelectMany(x=>x)),"Coverage · "+rule.Title);
        }
        Directory.CreateDirectory("Verification");
        File.WriteAllLines("Verification/Catalogue cases.txt",report);
        File.WriteAllLines("Verification/Catalogue failures.txt",discrepancies);
        foreach(var error in discrepancies.Take(12))Console.WriteLine("DIFF "+error);
        Console.WriteLine($"Reference sweep · {levels} levels, {raw} raw endpoints, {resolved}/{endpoints} advanced, {partial} unresolved, {under} blocked at lower levels, {plain} plain relics, {pairs} legal pairs ({alerts} review flags).");
        Console.WriteLine("Relic families with no unambiguous trade stat · "+string.Join(" / ",missing));
        Check(missing.Count==0,"Every legal relic family has a specific signed trade stat");
        Check(levels==13284&&raw==23270&&under==9697&&endpoints==21800&&plain==618&&pairs==237,"Full crossover with the reference set");
        Check(discrepancies.Count==0,$"Integrated reference mismatches · {discrepancies.Count}");
    }
    static void IntegratedJewels(Analyst a,ReferenceBook b){
        int n=0,edges=0;
        Result Gem(string name,string line)=>a.Read("Item Class: Jewels\nRarity: Unique\n"+name+"\n"+b.Jewels[name].Base+"\n--------\nItem Level: 82\n--------\n"+line);
        foreach(var (name,def) in b.Jewels){
            foreach(var row in def.Rows)foreach(bool hi in new[]{false,true}){
                var r=Gem(name,PrintThreshold(row.Text,hi));
                Check(r.Item.Variant?.Keys.Any(h=>h.Identity==row.Id)==true&&r.Price.Ex==null,"Variant endpoint "+name+" "+row.Text);edges++;
            }
            if(def.Kind!="timeless")continue;
            foreach(string who in def.Names)foreach(int seed in new[]{def.Seed[0]-1,def.Seed[0],def.Seed[1],def.Seed[1]+1}){
                var line=def.Source.EndsWith("Abyssal")?$"Glorifying the defilement of {seed} souls in tribute to {who}":$"Remembrancing {seed} songworthy deeds by the line of {who}";
                var r=Gem(name,line);
                var pass=seed>=def.Seed[0]&&seed<=def.Seed[1];
                Check(r.Item.Variant!.Keys.Count==(pass?1:0)&&r.Item.Mods.All(m=>m.Quality.Length==0)&&r.Price.Ex==null,"Seed range "+name+" "+seed+" "+who);
                edges++;
            }
        }
        void Index(ReferenceIndex index,string unique,Func<string,string> raw){
            foreach(var (name,values) in index.Entries){
                var r=Gem(unique,raw(name));var q=r.Item.Variant!;var key=q.Keys.FirstOrDefault();
                bool yes=values.Length==1;
                Check(q.Keys.Count==1&&key!=null&&(yes?key.OptionId==index.Stat+"|"+values[0].Option:key.OptionId==""&&q.Review)&&r.Price.Ex==null&&(!q.Review||Trade.Make(r)!.Filters.Count==0),"Trade option "+unique+" "+name);
                n++;
            }
        }
        Index(b.Options.Skills,"Prism of Belief",s=>"+1 to Level of all "+s+" Skills");
        Index(b.Options.Radius,"From Nothing",s=>"Passives in Radius of "+s+" can be Allocated\nwithout being connected to your tree");
        Index(b.Options.Notables,"Megalomaniac",s=>"Allocates "+s);
        foreach(var key in b.Options.Keystones){
            var r=Gem("Flesh Crucible",key+"\n12% less maximum Mana");
            Check(r.Item.Variant is {Review:false,Keys.Count:2}&&r.Item.Mods.Last().Within==.8,"Keystone "+key);
            n++;
        }
        Console.WriteLine($"Jewels · {edges} boundaries and {n} option and keystone cases.");
        // The passive moved from 27417 to 9609. Do not submit the former
        // allocation option until the trade definitions agree with the tree.
        Check(!b.Options.Notables.Entries.ContainsKey("Prospero's Pact"),"Retired passive option excluded");
        Check(n==1272&&edges==234,"Variant coverage complete");
    }
}
