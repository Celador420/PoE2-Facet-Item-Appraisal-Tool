using Facet;
using System.IO;
internal static partial class QA{
    private static partial bool DoAction(string[] args){
        if(args[0]=="--catalogues"){Integrated();Console.WriteLine($"{passes} passed, {failures} failed.");return true;}
        if(args[0]=="--catalogue-ui"){ReferenceUI();Console.WriteLine($"{passes} passed, {failures} failed.");return true;}
        if(args[0]=="--linked"){Linked();return true;}
        if(args[0]=="--pair-sweep"){PairSweep();return true;}
        if(args[0]=="--pairs"){Pairs();ShortcutChecks();Console.WriteLine($"{passes} passed, {failures} failed.");return true;}
        if(args[0]=="--visual"){Visual();return true;}
        if(args[0]=="--icon"){UI.WriteIcon("Data/Facet.ico");return true;}
        if(args[0]=="--market"){
            Market m=new("Local/Market");
            m.Message=Console.WriteLine;
            m.CheckVersion(default).GetAwaiter().GetResult();
            Console.WriteLine(m.VersionStatus(C.Build));
            var errors=m.Refresh(default).GetAwaiter().GetResult();
            Console.WriteLine(m.Summary());
            foreach(var e in errors)Console.WriteLine(e);
            foreach(string k in new[]{"Greater Storm Rune","Goldrim|Felt Cap","Headhunter|Heavy Belt","Divine Orb"}){
                foreach(var (r,s) in m.Look(k,Market.Now))Console.WriteLine($"{r.Key} {s.Source} {r.Count} obs {r.Ex:0.###} Ex");
            }
            return true;
        }
        return false;
    }
    static partial void RunMore(){ Sweep(); Appraisal(); Prices(); Workflow(); ExportReplays(); PriceEvidence(); UniqueCheck(); CheckObserved(); LevelSweep(); ShortcutChecks(); Pairs(); PairSweep(); }
}
