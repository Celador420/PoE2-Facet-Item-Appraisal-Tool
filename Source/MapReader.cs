namespace Facet;

// The tier printed on a map affix is not a measure of its value. Match a
// complete line (including fixed numbers) in the exact base's pool. A hybrid
// is one modifier and pays its reward once, even when it takes two lines.
internal sealed record MapRoll(ReferenceMod Mod,string Text,int Value,int Low,int High)
{
    internal bool Variable=>High>Low;
    internal double Fraction=>Variable?(double)(Value-Low)/(High-Low):0;
    internal string Position=>!Variable?"Fixed":Value==High?"Max":Value==Low?"Min":Pct(Fraction);
}

internal sealed class MapCopy
{
    internal readonly List<MapRoll> Rolls=[];
    internal readonly Dictionary<string,int> Header=new(StringComparer.OrdinalIgnoreCase);
    internal int? Uses;
    internal string Issue="";
    internal void Caution(string why){if(Issue=="")Issue=why;}
}

internal sealed partial class ReferenceBook
{
    readonly System.Collections.Concurrent.ConcurrentDictionary<int,MapPool> mapPools=new();
    internal MapCopy? ReadMap(Item item,BaseReference basis,string[][] parts){
        if(item.Rarity is not ("Rare" or "Magic")||item.Unidentified||item.Partial||item.Russian||
           !item.MapBase||item.Kind=="Waystone"&&item.Base is not ("Waystone (Tier 15)" or "Waystone (Tier 16)"))return null;
        var pool=mapPools.GetOrAdd(basis.Pool,id=>new MapPool(Ids[id].Select(k=>Mods[k])));
        // A T15 can be corrupted up to T16 while retaining the original rolls.
        var lower=item.Base=="Waystone (Tier 16)"&&item.Corrupted
            ?mapPools.GetOrAdd(Bases["Waystone (Tier 15)"].Pool,id=>new MapPool(Ids[id].Select(k=>Mods[k]))):null;
        return pool.Read(item,parts,lower);
    }
}

internal sealed class MapPool
{
    static readonly Regex Header=Rx(@"^\{ (Prefix|Suffix) Modifier(?: ""([^""]*)"")?(?: \(Tier: \d+\))?(?: [—-] [^{}]+)? \}$");
    static readonly Regex Property=Rx(@"^(Monster Level|Revives Available|Item Rarity|Pack Size|Monster Rarity|Monster Effectiveness|Waystone Drop Chance): \+?(\d{1,3})(%?)(?: \(augmented\))?$",RegexOptions.IgnoreCase);
    static readonly Regex Uses=Rx(@"^(\d{1,2}) uses? remaining$",RegexOptions.IgnoreCase);
    static readonly Regex NumberOrRange=Rx(@"(?<sign>[-+]?)(?<value>\d{1,4})?\((?<first>-?\d{1,4})-(?<last>-?\d{1,4})\)|(?<sign>[-+]?)(?<value>\d{1,4})");
    static readonly Regex One=Rx(@"\b1(?:\(1-[23]\))? (?:(?:additional (?:Azmeri Spirit|Rogue Exile|Strongbox|Shrine|Essence|Summoning Circle|random Modifier|Rare Modifier|Verisium Sentry|Rare Monster|second|time))|(?:buried Strongbox|Vaal Relic|Additional Boss))\b",RegexOptions.IgnoreCase);
    static readonly Regex Singular=Rx(@"\b(?:a|an) (additional|buried) ",RegexOptions.IgnoreCase);
    static readonly Regex FirstRunic=Rx(@"^The first (?:1(?:\(1-2\))? )?unearthed Runic Monster will be (?:a )?Rare Monster in Map$",RegexOptions.IgnoreCase);
    static string Canonical(string text){
        var s=Clean(text.Replace(" — Unscalable Value","").Replace(" - Unscalable Value","")
            .Replace(" (implicit)","").Replace('—','-')).Replace("Monster have ","Monsters have ");
        // Singular copy text and the plural catalogue use the same definition.
        s=Singular.Replace(s,"1 $1 ");
        if(FirstRunic.IsMatch(s))return "The first 1 unearthed Runic Monsters will be Rare Monsters in Map";
        s=One.Replace(s,m=>m.Value.EndsWith("Sentry",StringComparison.OrdinalIgnoreCase)?m.Value[..^1]+"ies":
            m.Value.EndsWith("box",StringComparison.OrdinalIgnoreCase)||m.Value.EndsWith("Boss",StringComparison.OrdinalIgnoreCase)?m.Value+"es":m.Value+"s");
        return s.Replace("1 additional random Map Modifiers","1 additional random Modifiers",StringComparison.OrdinalIgnoreCase)
            .Replace("1 additional random Map Modifier","1 additional random Modifiers",StringComparison.OrdinalIgnoreCase);
    }

    sealed record Line(ReferenceMod Mod,int Index,int Count,Match[] Parts);
    readonly Dictionary<string,List<Line>> forms=new(StringComparer.OrdinalIgnoreCase);
    internal MapPool(IEnumerable<ReferenceMod> mods){
        foreach(var m in mods){
            var lines=m.Text.Split('\n').TakeWhile(l=>!l.EndsWith("% more Waystones found in Area",StringComparison.Ordinal)).ToArray();
            for(int n=0;n<lines.Length;n++){
                var template=Canonical(lines[n]);
                var shape=NumberOrRange.Replace(template,"#");
                if(!forms.TryGetValue(shape,out var list))forms[shape]=list=[];
                list.Add(new(m,n,lines.Length,NumberOrRange.Matches(template).Cast<Match>().ToArray()));
            }
        }
    }
    static (int min,int max) Range(Match token){
        int a=Abs(Int(token.Groups["first"].Value)),b=Abs(Int(token.Groups["last"].Value));
        return (Min(a,b),Max(a,b));
    }
    static bool Fits(Line line,Match[] numbers,out (int value,int low,int high) roll){
        roll=default;
        if(numbers.Length!=line.Parts.Length)return false;
        for(int n=0;n<numbers.Length;n++){
            var expected=line.Parts[n];var seen=numbers[n];
            if(!seen.Groups["value"].Success||(seen.Groups["sign"].Value=="-")!=(expected.Groups["sign"].Value=="-"))return false;
            var value=Int(seen.Groups["value"].Value);
            if(expected.Groups["value"].Success){
                if(value!=Int(expected.Groups["value"].Value)||seen.Groups["first"].Success)return false;
                if(roll==default)roll=(value,value,value);
            }else{
                var (min,max)=Range(expected);
                if(value<min||value>max||seen.Groups["first"].Success&&Range(seen)!=(min,max))return false;
                roll=(value,min,max);
            }
        }
        return true;
    }

    sealed record Found(Line Rule,int Value,int Low,int High);
    Found? MatchLine(string s,Match? head){
        if(!forms.TryGetValue(NumberOrRange.Replace(s,"#"),out var candidates))return null;
        var numbers=NumberOrRange.Matches(s).Cast<Match>().ToArray();
        Found? result=null;
        foreach(var rule in candidates){
            // A plain Overseer "+1" can be fixed or the low end of a
            // different affix. Resolve it only with an unambiguous header.
            if(head!=null&&(head.Groups[1].Value!=rule.Mod.SideName||
                head.Groups[2].Success&&!head.Groups[2].Value.Is(Clean(rule.Mod.Name))))continue;
            if(!Fits(rule,numbers,out var pos))continue;
            if(result!=null)return null;
            result=new(rule,pos.value,pos.low,pos.high);
        }
        return result;
    }

    static readonly HashSet<string> Flags=["Corrupted","Twice Corrupted","Double Corrupted","Doubly Corrupted","Mirrored","Unmodifiable","Sanctified","Split"];
    static bool Metadata(string s)=>s.StartsWith("Item Level: ")||s.StartsWith("Note:")||s.StartsWith("Quality: ")||
        s.StartsWith("Can be used in a Map Device")||s.StartsWith("Can be used in a personal Map Device")||Flags.Contains(s);
    static bool IsImplicit(Item item,string line){
        string s=line.Replace(" (implicit)","");
        return item.Base switch{
            "Expedition Tablet"=>s=="Adds a Kalguuran Expedition to a Map",
            "Overseer Tablet"=>s=="Empowers the Map Boss of a Map",
            "Abyss Tablet"=>s=="Adds Abysses to a Map",
            "Breach Tablet"=>s is "Adds an Otherworldy Breach to a Map" or "Adds an Otherworldly Breach to a Map",
            "Ritual Tablet"=>s=="Adds Ritual Altars to a Map",
            "Irradiated Tablet"=>s=="Adds Irradiated to a Map",
            "Temple Tablet"=>s=="Adds Vaal Beacons to a Map",
            "Delirium Tablet"=>s=="Adds a Mirror of Delirium to a Map",
            _=>false
        };
    }
    internal MapCopy Read(Item item,string[][] blocks,MapPool? lower){
        var copy=new MapCopy();
        bool tablet=item.Kind=="Tablet";
        var taken=new HashSet<string>();
        var headers=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool advanced=blocks.SelectMany(x=>x).Any(s=>Header.IsMatch(s));
        item.Advanced=advanced;
        foreach(var block in blocks){
            Match? head=null;
            Found? pending=null;
            string start="";
            foreach(var raw in block){
                if(Metadata(raw))continue;
                if(raw=="{ Implicit Modifier }"&&tablet)continue;
                if(Header.Match(raw) is {Success:true} h){
                    if(head!=null||pending!=null)copy.Caution("Incomplete modifier");
                    head=h;
                    continue;
                }
                if(!tablet&&Property.Match(raw) is {Success:true} p){
                    var name=p.Groups[1].Value;
                    bool percent=!name.Is("Monster Level")&&!name.Is("Revives Available");
                    if(percent!=(p.Groups[3].Value=="%")||!headers.Add(name))copy.Caution("Check reward lines");
                    copy.Header[name]=Int(p.Groups[2].Value);
                    continue;
                }
                if(tablet&&Uses.Match(raw.Replace(" (implicit)","")) is {Success:true} u){
                    if(copy.Uses!=null)copy.Caution("Conflicting uses");
                    copy.Uses=Int(u.Groups[1].Value);
                    continue;
                }
                if(tablet&&IsImplicit(item,raw))continue;
                string canonical=Canonical(raw);
                var found=MatchLine(canonical,head)??lower?.MatchLine(canonical,head);
                if(found==null){
                    copy.Caution("Unmatched effect");head=null;continue;
                }
                var rule=found.Rule;
                var mod=rule.Mod;
                string text=Bounds.Replace(raw,"").Replace(" — Unscalable Value","");
                if(pending!=null){
                    // The client can reverse the order of stun and ailment
                    // thresholds. Require both different lines of one hybrid.
                    if(pending.Rule.Mod.Family!=mod.Family||rule.Count!=2||rule.Index==pending.Rule.Index){
                        copy.Caution("Partial hybrid");continue;
                    }
                    text=start+" / "+text;
                    pending=null;
                }else{
                    if(advanced&&head==null)copy.Caution("Modifier mismatch");
                    head=null;
                    if(!mod.Excludes.All(taken.Add))copy.Caution("Conflicting modifiers");
                    if(rule.Count>1){pending=found;start=text;continue;}
                }
                copy.Rolls.Add(new(mod,text,found.Value,found.Low,found.High));
            }
            if(head!=null||pending!=null)copy.Caution("Incomplete modifier");
        }
        int limit=item.Rarity=="Magic"?1:tablet?2:item.Corrupted?4:3;
        if(copy.Rolls.GroupBy(r=>r.Mod.Side).Any(g=>g.Count()>limit))copy.Caution("Unexpected modifier count");
        if(copy.Rolls.Count==0)copy.Caution("No recognised rolls");
        return copy;
    }
}
