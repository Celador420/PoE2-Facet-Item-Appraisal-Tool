namespace Facet;

internal static class TextUtil
{
    public static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    public static Regex Rx(string p,RegexOptions opt=RegexOptions.None)=>new(p,opt|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(90));
    // A range follows the rolled number on advanced copies. The order can be reversed.
    public const string Num=@"[+\-]?\d+(?:\.\d+)?";
    public static readonly Regex Number=Rx(Num);
    public static readonly Regex Bounds=Rx(@"[+−\-]?\(("+Num+@")-("+Num+@")\)");
    public static readonly Regex Rolled=Rx("("+Num+@")(?:\(("+Num+@")-("+Num+@")\))?");
    static readonly Regex Spaces=Rx(@"\s+");
    static readonly Regex Thousands=Rx(@"(?<=\d),(?=\d\d\d(?:\D|$))");
    static readonly Regex DecComma=Rx(@"(?<=\d),(?=\d)");
    public static string Clean(string s)=>Spaces.Replace(s.Replace('−','-').Replace('–','-').Replace('’','\'').Replace('‑','-').Replace('\u00a0',' ').Trim()," ");
    public static string Numeric(string s)=>DecComma.Replace(Thousands.Replace(s,""),".");
    public static string Key(string s)=>Number.Replace(Bounds.Replace(Numeric(Clean(s)),"#"),"#").Replace("##","#").Replace("+#","#").Replace("-#","#").Replace(" # %"," #%").ToLowerInvariant();
    public static double N(string s)=>double.TryParse(s,NumberStyles.Float,Inv,out var v)&&double.IsFinite(v)?v:0;
    public static int Int(string s)=>int.TryParse(s,out var v)?v:0;
    public static int First(string s)=>Int(Regex.Match(Numeric(s),@"\d+").Value);
    public static string F(double v)=>v.ToString("0.##",Inv);
    public static string Pct(double x)=>(100*x).ToString("0",Inv)+"%";
    public static string Join(params string?[] parts)=>string.Join("  ·  ",parts.Where(x=>!string.IsNullOrWhiteSpace(x)));
    public static bool Has(this string s,string part)=>s.Contains(part,StringComparison.OrdinalIgnoreCase);
    public static bool Is(this string s,string b)=>s.Equals(b,StringComparison.OrdinalIgnoreCase);
    public static double Clamp01(double x)=>Clamp(x,0,1);
    public static string Singular(string s)=>s.Replace("Charm Slots","Charm Slot").Replace("Stacks of Critical Weakness","Stack of Critical Weakness").Replace("additional Arrows","additional Arrow").Replace("second later","seconds later").Replace("Spirit Reservation Efficiency of Skills","Spirit Reservation Efficiency");
}

internal sealed class BaseInfo
{
    public string Type{get;set;}="";
    public string Sub{get;set;}="";
    public int Level{get;set;}
    public string[] Tags{get;set;}=[];
    public int Sockets{get;set;}
    public Dictionary<string,double> Stats{get;set;}=[];
    public string Implicit{get;set;}="";
    public int Pool{get;set;}
    public int? OrdinarySockets{get;set;}
    public int DropLevel{get;set;}
    public string[] OrdinaryImplicits{get;set;}=[];
    public int NormalSockets=>OrdinarySockets??(Tags.Contains("two_hand_weapon")||Type=="Body Armour"?2:Sockets>0?1:0);
    public bool ExceptionalOnly{get;set;}
    public bool RingPool{get;set;}
    public bool Weapon=>Tags.Contains("weapon");
}
internal sealed class ModDef
{
    public string Id{get;set;}="";
    public string Kind{get;set;}="";
    public string Side{get;set;}="";
    public string Name{get;set;}="";
    public int Level{get;set;}
    public string Group{get;set;}="";
    public string[] Lines{get;set;}=[];
    public string[] Hashes{get;set;}=[];
    public string[] Tags{get;set;}=[];
    public string[] Essences{get;set;}=[];
    public string[] Conditional{get;set;}=[];
    public string[] Ordinary{get;set;}=[];
    public string[] Blocked{get;set;}=[];
    public string[] Exclusions{get;set;}=[];
    public string[] Legacy{get;set;}=[];
    [JsonIgnore] public Pattern[] LegacyPatterns=[];
    [JsonIgnore] public Pattern[] Patterns=[];
    public bool Genesis(BaseInfo b)=>Conditional.Length>0&&!Ordinary.Intersect(b.Tags).Any();
}
internal sealed record AugmentInfo(int Required,string Type,string Limit,string[] Bonded);
internal sealed record UniqueInfo(string[] Lines,bool Variable,string[]? ImplicitLines=null,string[]? CheckOnly=null);
internal sealed record StatInfo(JsonElement[][] En,JsonElement[][] Ru, int? Better, Dictionary<string,string[]> Trade);
internal sealed record Term(string Ref,string Display,int Better,bool Negate,Dictionary<string,string[]> Trade);
internal readonly record struct SpanValue(double A,double B,bool Variable)
{
    public double Lo=>Min(A,B);
    public double Hi=>Max(A,B);
    public bool Fits(double v)=>v>=Lo-.00001&&v<=Hi+.00001;
}
internal sealed class Pattern
{
    public string Raw;
    public string Shape;
    public SpanValue[] Limits;
    static readonly Regex PatternValue=Rx(@"([+-]?)\(("+Num+@")-("+Num+@")\)|("+Num+")");
    public Pattern(string raw)
    {
        Raw=raw;
        string text=Numeric(Clean(raw));
        Shape=Key(Singular(text));
        Limits=PatternValue.Matches(text).Select(m=>{
            if(m.Groups[4].Success){var v=N(m.Groups[4].Value);return new SpanValue(v,v,false);}
            var sign=m.Groups[1].Value=="-"?-1d:1d;
            double a=sign*N(m.Groups[2].Value),b=sign*N(m.Groups[3].Value);
            return new SpanValue(a,b,a!=b);
        }).ToArray();
    }
    // Listing feeds summarize observed numbers. A narrower observed range cannot revise the game range.
    public bool ObservedFits(StatLine line){
        if(Shape!=line.Shape||Limits.Length!=line.Values.Length)return false;
        for(int i=0;i<Limits.Length;i++){
            var seen=Limits[i];var copy=line.Values[i];
            if(copy.Range is {} possible){
                if(!possible.Fits(seen.Lo)||!possible.Fits(seen.Hi)||!possible.Fits(copy.Value))return false;
            }else if(!seen.Fits(copy.Value))return false;
        }
        return true;
    }
    public bool Fits(StatLine line,bool bounds=true,bool wholeSteps=false)
    {
        if(Shape!=line.Shape||Limits.Length!=line.Values.Length)return false;
        for(int i=0;i<Limits.Length;i++){
            var val=line.Values[i];var r=Limits[i];
            if(!r.Fits(val.Value))return false;
            if(wholeSteps&&val.Value!=Truncate(val.Value))return false;
            if(bounds&&val.Range is {} x && (Abs(x.Lo-r.Lo)>.001||Abs(x.Hi-r.Hi)>.001))return false;
        }
        return true;
    }
}
internal sealed class ModPool
{
    public ModDef[] All;
    public Dictionary<string,ModDef[]> ByShape;
    public Dictionary<string,ModDef[]> ByGroup;
    public ModPool(ModDef[] all)
    {
        All=all;
        ByShape=all.SelectMany(m=>m.Patterns.Select(x=>(x.Shape,m))).GroupBy(x=>x.Shape).ToDictionary(g=>g.Key,g=>g.Select(x=>x.m).Distinct().ToArray());
        ByGroup=all.GroupBy(x=>x.Group).ToDictionary(g=>g.Key,g=>g.OrderByDescending(x=>x.Level).ToArray());
    }
}

internal sealed class Catalogue
{
    public string Patch{get;set;}="";
    public string Build{get;set;}="";
    public string Version{get;set;}="";
    public Dictionary<string,BaseInfo> Bases{get;set;}=[];
    public ModDef[] Mods{get;set;}=[];
    public ModDef[] Special{get;set;}=[];
    [JsonIgnore] public ModPool Extras=null!;
    public int[][] Pools{get;set;}=[];
    public Dictionary<string,UniqueInfo> Uniques{get;set;}=[];
    public Dictionary<string,string[]> Runes{get;set;}=[];
    public Dictionary<string,AugmentInfo> AugmentDetails{get;set;}=[];
    public Dictionary<string,string> Alias{get;set;}=[];
    public Dictionary<string,string> Headers{get;set;}=[];
    public Dictionary<string,StatInfo> Stats{get;set;}=[];
    public HashSet<string> Lineage{get;set;}=[];
    public HashSet<string> OrdinarySupports{get;set;}=[];
    public HashSet<string> Chance{get;set;}=[];
    public HashSet<string> Premium{get;set;}=[];
    [JsonIgnore] public Dictionary<string,List<Term>> Terms=new(StringComparer.OrdinalIgnoreCase);
    [JsonIgnore] public HashSet<string> TradeIds=new();
    [JsonIgnore] public string[] SortedBases=[];
    [JsonIgnore] public string[] SortedRu=[];
    [JsonIgnore] public Dictionary<string,string> ReverseAliases=new();
    [JsonIgnore] public Lazy<ModPool>[] Lookup=[];
    [JsonIgnore] public (string ru,string en)[] Translations=[];
    [JsonIgnore] public ReferenceBook Reference=null!;
    public BaseInfo? GetBase(string name)=>Bases.GetValueOrDefault(name)??Reference.Additions.GetValueOrDefault(name);
    public ModPool Pool(BaseInfo b)=>b.Pool<0?Reference.AddedPools[~b.Pool]:Lookup[b.Pool].Value;
    public static Catalogue Load()
    {
        var original=File.ReadAllBytes(Settings.Data("catalogue.json"));
        var c=JsonSerializer.Deserialize<Catalogue>(original,Settings.Json)!;
        if(c.Patch!="1.0"||c.Build!="1.0.1.2.2"||c.AugmentDetails.Count!=319||c.Lineage.Count!=102||c.Bases.Count<1500||c.Mods.Length<2000)throw new InvalidDataException("Catalogue mismatch.");
        foreach(var m in c.Mods.Concat(c.Special)){
            m.Patterns=m.Lines.Select(x=>new Pattern(x)).ToArray();
            m.LegacyPatterns=m.Legacy.Select(x=>new Pattern(x)).ToArray();
        }
        c.Extras=new ModPool(c.Special);
        c.Lookup=c.Pools.Select(ids=>new Lazy<ModPool>(()=>new ModPool(ids.Select(i=>c.Mods[i]).ToArray()))).ToArray();
        c.Reference=ReferenceBook.Load(c,original);
        c.SortedBases=c.Bases.Keys.Concat(c.Reference.Additions.Keys).OrderByDescending(x=>x.Length).ToArray();
        c.SortedRu=c.Alias.Keys.Where(k=>c.Bases.ContainsKey(c.Alias[k])).OrderByDescending(x=>x.Length).ToArray();
        c.Translations=c.Headers.Where(x=>x.Value.EndsWith(':')||x.Value is "Corrupted" or "Mirrored" or "Fractured Item" or "Sanctified" or "Unmodifiable" or "Double Corrupted").Select(x=>(x.Key,x.Value)).OrderByDescending(x=>x.Key.Length).ToArray();
        foreach(var pair in c.Alias)c.ReverseAliases.TryAdd(pair.Value,pair.Key);
        foreach(var (refName,def) in c.Stats){
            foreach(var id in def.Trade.Values.SelectMany(a=>a))c.TradeIds.Add(id);
            foreach(var pair in def.En.Concat(def.Ru)){
                string phrase=pair[0].GetString()!;
                bool negate=pair[1].GetBoolean();
                string key=Key(Singular(phrase));
                if(!c.Terms.TryGetValue(key,out var l))c.Terms[key]=l=[];
                var display=def.En.FirstOrDefault(e=>e[1].GetBoolean()==negate&&e[0].GetString()!.Count(x=>x=='#')==phrase.Count(x=>x=='#'))?[0].GetString()??refName;
                var term=new Term(refName,display,(def.Better??0)*(negate?-1:1),negate,def.Trade);
                if(!l.Contains(term))l.Add(term);
            }
        }
        return c;
    }
    public string? BaseOf(string name,bool magic)
    {
        string v=name.StartsWith("Superior ",StringComparison.Ordinal) ? name[9..]:name;
        v=Alias.GetValueOrDefault(v,v);
        if(GetBase(v)!=null)return v;
        if(!magic)return null;
        var wrapped=" "+v+" ";
        var en=SortedBases.FirstOrDefault(n=>wrapped.Contains(" "+n+" ",StringComparison.Ordinal));
        if(en!=null)return en;
        var ru=SortedRu.FirstOrDefault(n=>wrapped.Contains(" "+n+" ",StringComparison.OrdinalIgnoreCase));
        return ru==null?null:Alias[ru];
    }
}
