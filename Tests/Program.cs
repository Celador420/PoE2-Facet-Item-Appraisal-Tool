using Facet;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Globalization;
using System.Diagnostics;
using static Facet.TextUtil;
internal static partial class QA{
    static int passes=0,failures=0;
    internal static Catalogue C=null!;
    internal static Dictionary<string,string> Cases=Read("cases"),Refs=Read("references");
    internal static Dictionary<string,string> Read(string name)=>JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText("Tests/"+name+".json"))!;
    static Item Parse(string s){var i=new Parser(C).Parse(s);new Resolver(C).Resolve(i);return i;}
    static Item Case(string key)=>Parse(Cases[key]);
    static void Check(bool ok,string what){
        if(!ok){Console.WriteLine("FAIL "+what);failures++;}else passes++;
    }
    [STAThread] public static int Main(string[] args){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;Console.OutputEncoding=Encoding.UTF8;
        var sw=Stopwatch.StartNew();
        if(args.Length==2&&args[0]=="--check-pair")return AuditRelease(args[1]);
        C=Catalogue.Load();
        if(args is ["--filter-checks",var path])return FilterChecks(path);
        if(args is ["--forge-replay",var file]){ForgeChecks();ForgeReplay(file);return 0;}
        if(args.SequenceEqual(new[]{"--replay"})||args.SequenceEqual(new[]{"--probe"})){
            var market=new Market("",false);
            const string stamp="Verification/ReplayBuild.txt";
            if(File.Exists(stamp)){
                var testVersion=File.ReadAllText(stamp).Trim();
                typeof(Market).GetField("version",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!
                    .SetValue(market,new Market.BuildStamp(testVersion,DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
            }
            var engine=new Analyst(C,market);
            string? notice=market.VersionChanged(C.Build)?"Game data changed · verify tiers and ranges":null;
            var copies=args[0]=="--probe"?JsonSerializer.Deserialize<string[][]>(File.ReadAllText("Tests/level-sweep.json"))!.Select(x=>x[4]).ToArray():
                System.Text.RegularExpressions.Regex.Split(File.ReadAllText("Verification/ReplayItems.txt").ReplaceLineEndings("\n").Trim(),@"\n{2,}(?=Item Class:)");
            var cases=copies.Select((text,n)=>{
                var result=engine.Read(text);
                return (Id:(n+1).ToString(),Data:new {Text=text,Summary=Cards.Paired(result,notice)});
            }).ToDictionary(x=>x.Id,x=>x.Data);
            File.WriteAllText("Sidekick add-on/Verification/Replay.json",JsonSerializer.Serialize(cases));
            Console.WriteLine($"Read {cases.Count} offline copies.");
            return 0;
        }
        Console.WriteLine($"Loaded {C.Bases.Count} bases and {C.Mods.Length} modifiers in {sw.ElapsedMilliseconds} ms");
        if(args.Length>0&&DoAction(args))return failures>0?1:0;
        var reports=new List<string>();
        foreach(var (key,raw) in Cases.Concat(Refs)){
            try{
                var i=Parse(raw);
                string x=$"{key,-36} {i.Family,-9} {i.Base,-22} L{i.Level,-4} {i.Explicits.Count(m=>m.Clear)}/{i.Explicits.Count()}  "+string.Join(" | ",i.Mods.Where(a=>a.Unknown||a.Conflict).Select(m=>m.Label+"="+string.Join(" + ",m.Lines.Select(l=>l.Text))+" ("+m.Issue+")"));
                reports.Add(x.TrimEnd());
                if(Cases.ContainsKey(key)&&!key.StartsWith("plain")&&key!="unid")Check(!i.Partial,x);
            }catch(FormatException e){reports.Add(key+" ERROR "+e.Message);if(Cases.ContainsKey(key))Check(false,key);}
        }
        File.WriteAllLines("Verification/Parser report.txt",reports);
        Console.WriteLine($"Read {reports.Count} cases, rejected {reports.Count(x=>x.Contains(" ERROR "))}.");
        ParserChecks();
        RunMore();
        EquipmentChecks();
        PatchAndScarcity();
        TestUpdatePolicy();
        Console.WriteLine($"{passes} passed, {failures} failed.");
        return failures>0?1:0;
    }
    private static partial bool DoAction(string[] args);
    static partial void RunMore();
    static void ParserChecks(){
        Check(Case("caster-jewel").Explicits.Count()==4,"Of Enchanting is a suffix");
        Check(Parse(Refs["Sidekick.OffhandParsing.1"]).Base=="Fire Quiver","Cannot-use header");
        var j=Case("bow-jewel");
        Check(j.Explicits.Count()==4&&j.Explicits.All(m=>m.Within==1&&m.Tier==null&&m.TierCount==1),"Four max jewels with no imaginary tiers");
        Check(j.Explicits.SelectMany(m=>m.Lines).All(l=>l.TradeId.StartsWith("explicit.stat_")),"Jewel filters");
        Check(j.Open("Prefix")==0&&j.Open("Suffix")==0,"Jewel 2+2 cap");
        Check(Case("ru").Base=="Emerald"&&Case("ru").Explicits.All(m=>m.Within==1&&m.Clear),"Russian advanced item");
        Check(Case("plain-bow-jewel").Explicits.All(m=>m.Within==1&&m.Clear),"Plain jewel roll inferred");
        var a=Case("armour");
        Check(a.Explicits.Count()==5&&a.Explicits.Count(m=>m.Lines.Count==2)==1&&a.Open("Suffix")==1,"Two-line hybrid occupies one prefix");
        Check(a.Requires==65&&a.Level==82&&a.Sockets==2&&a.Armour==2725&&a.Quality==20,"Equipment properties");
        Check(Case("plain-armour").Open("Prefix")==null,"Do not guess slots on hybrid");
        var b=Case("high-bow");
        Check(b.Pdps>487&&b.Pdps<488&&b.Open("Prefix")==1,"Read DPS and open prefix");
        Check(b.Explicits.All(m=>m.Tier==1),"Tier 1 bow");
        Check(b.Explicits.Single(x=>x.Name=="Merciless").Within is >.55 and <.56,"Within-tier roll");
        Check(Case("low-roll").Explicits.All(x=>x.EffectiveTier>4&&x.Within==1&&x.Strength<.3),"Low tier perfect rolls");
        Check(Case("unid").UnidTier==4&&Case("unid").Open("Prefix")==null,"Unidentified tier");
        Check(Case("rune").Stack==4&&Case("rune").Effects.Count>=3,"Rune stack");
        Check(Case("corrupt").Locked&&Case("unique").Mods[0].Within==1&&Case("unique-low").Mods[0].Within==0,"Unique rolls");
        Check(Case("chance").EligibleBase&&!Case("bad-base").EligibleBase,"Base states");
        Check(Case("exceptional").Sockets==3&&Case("exceptional").Quality==25,"Exceptional base properties");
        Check(Parse(Cases["unique"]+"\n--------\nTwice Corrupted").Corrupted,"Double corrupted state");
        Check(new Resolver(C).Target(Case("base81"),"MovementVelocity").now?.Lines[0].StartsWith("30%")==true&&new Resolver(C).Target(Case("base82"),"MovementVelocity").now?.Lines[0].StartsWith("35%")==true,"35 speed starts at 82");
        Check(Parse(Cases["high-bow"].Replace("Level: 82","Level: 80")).Partial,"Item level conflict");
        Check(Parse(Cases["high-bow"].Replace("175(","181(")).Partial,"Impossible roll");
        Check(Parse(Cases["bow-jewel"].Replace("Emerald","Sapphire")).Partial,"Wrong jewel subtype");
        Check(Parse(Cases["bow-jewel"].Replace("Potency","Blades")).Partial,"Changed affix name");
        Check(Parse(Cases["armour"]+"\n--------\nMirrored").Open("Suffix")==null,"Mirrored restriction");
        Check(Parse(Cases["unique"].Replace("Felt Cap","Iron Ring")).Partial,"Unique base mismatch");
        Check(new StatLine("48(50-46)% reduced Duration of Bleeding on You",C,false).Values.Single().Range?.Lo==46,"Reversed bounds");
        Check(!Parser.LooksLike("personal data")&&!Parser.LooksLike("Item Class: "+new string('x',24001)),"Clipboard privacy bounds");
        Check(Parse(Refs["EE.HighDamageRareItem"]).Pdps>1500,"Thousands in DPS and decimals");
        Check(Parse(Refs["EE.HighDamageRareItem"]).Partial,"Old reference must not look current");
    }
}
