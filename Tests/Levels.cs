using Facet;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
internal static partial class QA{
    static void LevelSweep(){
        var cases=JsonSerializer.Deserialize<string[][]>(File.ReadAllText("Tests/level-sweep.json"))!;
        var mismatches=new List<string>();
        var report=new List<string>();
        int exact=0,errors=0,wrong=0,normal=0,extra=0;
        var engine=new Analyst(C,new Market("",false));
        var trials=new List<(int Level,string Category,Result Result)>();
        foreach(var c in cases){
            int level=int.Parse(c[0]);
            string[] ids=c[3].Split(' ');
            Result r;
            try{r=engine.Read(c[4]);}catch(FormatException e){errors++;mismatches.Add(e.Message+" "+c[2]);continue;}
            var i=r.Item;
            var aff=i.Explicits.ToArray();
            if(i.Base!=c[2]||i.Level!=level||aff.Length!=ids.Length){errors++;mismatches.Add(c[2]+" missed item, count or level");continue;}
            if(r.Price.Ex!=null||r.Craft.Count>0&&i.Partial||aff.Any(a=>a.Lines.Any(t=>t.OutOfRange)))extra++;
            for(int j=0;j<ids.Length;j++){
                if(aff[j].Def?.Id==ids[j]&&aff[j].Clear)exact++;
                else{
                    if(aff[j].Clear)wrong++;
                    mismatches.Add(c[2]+" i"+c[0]+": "+ids[j]+" / "+aff[j].Def?.Id+" "+aff[j].Issue+" / "+string.Join(" + ",aff[j].Lines.Select(l=>l.Text)));
                }
                normal++;
            }
            trials.Add((level,c[1],r));
        }
        var totals=$"Level replay · {trials.Count}/{cases.Length} items · {exact}/{normal} affixes confirmed · {wrong} confident disagreements · {extra} invariant failures.";
        Console.WriteLine(totals);
        report.Add(totals);
        report.Add("Seeded multi-affix practice copies. Uniform choices among eligible exported modifiers, no drop weighting, observed demand, or sale labels.");
        report.Add("Partial copies: "+trials.Count(x=>x.Result.Item.Partial)+". Unique base names: "+trials.Select(t=>t.Result.Item.Base).Distinct().Count()+". Distinct item levels: "+trials.Select(t=>t.Level).Distinct().Count()+".");
        foreach(var group in trials.GroupBy(x=>x.Level<=20?"01-20":x.Level<=40?"21-40":x.Level<=60?"41-60":x.Level<=75?"61-75":"76-85")){
            report.Add(group.Key+" · "+string.Join(" · ",group.GroupBy(x=>x.Result.Verdict).OrderBy(g=>g.Key).Select(g=>g.Key+" "+g.Count())));
        }
        report.Add($"Review list total {trials.Count(t=>t.Result.Noteworthy)} · Highlights {trials.Count(t=>t.Result.Verdict is Verdict.Investigate or Verdict.Base)}");
        report.Add("");report.AddRange(mismatches);
        File.WriteAllLines("Verification/Level sweep.txt",report);
        File.WriteAllLines("Verification/Level decisions.txt",trials.Where(s=>s.Result.Noteworthy).Select(x=>x.Level+"  "+x.Result.Item.Base+"  "+x.Result.Title+"  "+x.Result.Quality+"  "+x.Result.Fit.Detail+"  "+x.Result.Reason));
        Check(cases.Length>2000&&trials.Select(x=>x.Level).Distinct().Count()==85,"All campaign and map level intervals tested");
        Check(trials.All(t=>!t.Result.Item.Partial)&&errors==0&&wrong==0&&extra==0&&exact>.99*normal,"Affix integrity in multi-modifier copies");
    }
}
