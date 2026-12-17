using Facet;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Facet.TextUtil;
internal static partial class QA{
    static void Integrated(){
        var a=new Analyst(C,new Market("",false));var b=C.Reference;
        var samples=b.Examples.ToDictionary(x=>x.Label,x=>x.Text);
        var results=new Dictionary<string,Result>();
        foreach(var sample in b.Examples){
            var r=a.Read(sample.Text);var i=r.Item;var t=Trade.Make(r);var quick=Cards.Summarize(r);
            results[sample.Label]=r;
            string diag=Join(i.Flags,i.Partial?"PARTIAL":"",i.Uncertain?string.Join(" ",i.Warnings):"",string.Join(" | ",i.Mods.Where(a=>!a.Clear).Select(x=>x.Label+" "+x.Issue)));
            Console.WriteLine($"{sample.Label} | {r.Title} | {r.Reason} | {r.Quality} | {r.Indexed.Length} pairs, {r.Levels.Length} families | {string.Join(" ",t?.Filters.Select(f=>f.Id+" "+f.Threshold)??[])} | {diag}");
            Check((!i.Partial||i.Variant?.Kind=="affinity")&&t!=null&&quick.Title==r.Title&&quick.Reason==r.Reason&&r.Price.Ex==null,"Appraisal "+sample.Label+" "+diag);
        }
        IntegratedSweep(a,b);
        IntegratedJewels(a,b);
        IntegrationLimits(a,b,samples,results);
    }
}
