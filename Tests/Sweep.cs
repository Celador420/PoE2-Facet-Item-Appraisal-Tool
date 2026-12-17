using Facet;
using System.IO;
using System.Text.RegularExpressions;
using static Facet.TextUtil;
internal static partial class QA{
    static void Sweep()
    {
        var unique=new HashSet<string>();
        var report=new List<string>();
        var direction=new SortedSet<string>();
        int cases=0,passed=0,incorrect=0;var start=System.Diagnostics.Stopwatch.StartNew();
        var realBases=C.Bases.OrderBy(x=>x.Key.StartsWith("Runeforged")||x.Key.StartsWith("Runemastered")).ThenBy(x=>x.Value.Level);
        foreach(var (name,b) in realBases){
            var pool=C.Pool(b);
            foreach(var m in pool.All){
                if(!unique.Add(m.Kind+"."+m.Id))continue;
                int count=pool.ByGroup[m.Group].Where(x=>x.Side==m.Side&&x.Kind==m.Kind&&x.Genesis(b)==m.Genesis(b)).Select(x=>x.Level).Distinct().Count();
                int tier=pool.ByGroup[m.Group].Where(x=>x.Side==m.Side&&x.Kind==m.Kind&&x.Genesis(b)==m.Genesis(b)&&x.Level>m.Level).Select(x=>x.Level).Distinct().Count()+1;
                string tierText=m.Kind=="Veiled"||count==1?"":" (Tier: "+tier+")";
                string header="{ "+(m.Kind=="Veiled"?"Desecrated ":"")+m.Side+" Modifier \""+m.Name+"\""+tierText+" }";
                foreach(int endpoint in Enumerable.Range(1,2)){
                    cases++;
                    string lines=string.Join("\n",m.Lines.Select(x=>Regex.Replace(x,@"\(("+Num+@")-("+Num+@")\)",v=>v.Groups[endpoint].Value+v.Value)));
                    string raw="Item Class: "+b.Type+"\nRarity: Rare\nTest\n"+name+"\n--------\nItem Level: 85\n--------\n"+header+"\n"+lines;
                    var item=Parse(raw);
                    var a=item.Explicits.FirstOrDefault();
                    bool ok=a?.Def==m&&a.Clear&&(!a.Inferred||tier==a.Tier);
                    if(ok&&endpoint==2)foreach(var l in a!.Lines.Where(l=>l.Values.Any(v=>v.Range?.Variable==true))){
                        direction.Add(l.Direction+" | "+m.Kind+" | "+l.Shape);
                    }
                    if(ok)passed++;
                    else {
                        if(a!=null&&a.Clear&&a.Def!=m)incorrect++;
                        report.Add($"{m.Id} | {name} | {header} | {lines.Replace('\n','/')} => {a?.Issue??"no mod"} {a?.Def?.Id}");
                    }
                }
            }
        }
        var result=$"Catalogue round trips (synthetic): {passed}/{cases} matched, {incorrect} wrong confident, {unique.Count} distinct reachable records, {start.ElapsedMilliseconds} ms.";
        Console.WriteLine(result);
        File.WriteAllLines("Verification/Catalogue sweep.txt",new[]{result}.Concat(report));
        File.WriteAllLines("Verification/Roll directions.txt",direction);
        Check(incorrect==0,"No wrong confident match");Check(passed>=.98*cases,"Catalogue round trips");
    }
}
