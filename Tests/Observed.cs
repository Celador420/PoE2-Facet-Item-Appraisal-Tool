using Facet;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
// Check public aggregate ranges against the local catalogue in the direction they can support.
// An observed range can be narrower. It is never a way to infer an unobserved roll cap.
internal static partial class QA{
    static void CheckObserved(){
        var data=File.ReadAllBytes("Research/observed-ranges.json");
        Check(Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()=="107d1d5990d3c86b5a39cadfa449f14a3505632db76a0e362b32f9be83cd74e0","Pinned public range snapshot");
        using var rows=JsonDocument.Parse(data);
        int known=0,variable=0,missing=0,lines=0,ok=0,unexpected=0,missingShape=0,complete=0,empty=0;
        var report=new List<string>();
        foreach(var pair in rows.RootElement.EnumerateObject()){
            // The pre-1.0.1 snapshot still tests the four original Mammoth rolls.
            // In production its new variants must never get a name-only price.
            bool oldMitts=pair.Name=="Caged Mammoth|Titan Mitts";
            if(C.Uniques.TryGetValue(pair.Name,out var info)&&info.Variable&&!oldMitts){variable++;continue;}
            if(oldMitts)Check(info?.Variable==true,"Current Mammoth variants need a manual check");
            if(info==null||info.Lines.Length==0){missing++;report.Add("Name/base absent   "+pair.Name);continue;}
            var game=info.Lines.Select(x=>new Pattern(x)).ToArray();
            int here=0,matched=0;known++;
            foreach(string text in pair.Value[2].EnumerateArray().SelectMany(m=>m.GetString()!.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))){
                var observed=new Pattern(text);
                if(!observed.Limits.Any(e=>e.Variable))continue;
                lines++;here++;
                var candidates=game.Where(x=>x.Shape==observed.Shape&&x.Limits.Length==observed.Limits.Length).ToArray();
                if(!candidates.Any()){missingShape++;report.Add("Text   "+pair.Name+"   "+text);continue;}
                if(!candidates.Any(x=>x.Limits.Zip(observed.Limits).All(y=>y.First.Fits(y.Second.Lo)&&y.First.Fits(y.Second.Hi)))){
                    unexpected++;report.Add("Check   "+pair.Name+"   "+text+"   catalogue   "+string.Join(" or ",candidates.Select(z=>z.Raw)));
                    continue;
                }
                matched++;ok++;
            }
            if(here==0)empty++;
            if(here>0&&here==matched)complete++;
        }
        var totals=$"Public unique summary · {ok}/{lines} observed variable lines inside matching game ranges · {unexpected} differing bounds · {missingShape} differing text.";
        Console.WriteLine(totals);
        string[] notes=[totals,$"{complete}/{known-empty} names with all observed ranges covered. {variable} variable items, {missing} unmatched identities, {empty} without ranges omitted.",
            "poe.ninja unique estimates, Conquerors of Wraeclast. 15 Dec 2026. Non-corrupted rows with properties and at least eight listings. Transformed bases excluded.",
            "This compares aggregate property text and bounds, not item copies, sale prices, or the possibility of rolling all properties at once. The result is a regression check after review."];
        File.WriteAllLines("Verification/Public unique replay.txt",notes.Concat(report));
        Check(known>350&&lines==1350&&ok>=1346&&unexpected<=2&&missingShape<=2,"Coverage of publicly observed ranges");
        foreach(var key in new[]{"The Taming|Prismatic Ring","The Watcher in the Dark|Rotwood Oar"}){
            Check(report.Any(x=>x.Contains(key)),"Observed variant isolated "+key);
            var cells=key.Split('|');
            var header="Rarity: Unique\n"+cells[0]+"\n"+cells[1]+"\n--------\nItem Level: 80\n--------\n{ Unique Modifier }\n";
            var body=string.Join("\n",C.Uniques[key].Lines.Select(l=>TextUtil.Bounds.Replace(l,m=>m.Groups[2].Value)));
            var market=new Market("",false);
            market.Put(new Snapshot(Settings.League,"Ninja-Accessories",Market.Now-200,[new Observation(key,19,84)]),false);
            var result=new Analyst(C,market).Read(header+body);
            Check(!result.Item.IncompleteUnique&&result.Price.Ex==null&&result.Price.Evidence.Contains("extra or modified"),"No automatic quote for unclear market variants "+key);
        }
    }
}
