using System.Diagnostics;
namespace Facet;
internal sealed record PairPrice(string Currency,int Count,double Native,double Ex);
internal sealed record Observation(string Key,double Ex,int Count,bool? Chanceable=null,string[]? Properties=null,PairPrice[]? Pairs=null,long ObservedAt=0,ForgeRate? Forge=null);
internal sealed record Snapshot(string League,string Source,long At,List<Observation> Rows)
{
    internal bool LiveRow(Observation x,long now)=>!Source.StartsWith("Scout-")||x.ObservedAt>0&&x.ObservedAt<=At&&x.ObservedAt<=now&&now-x.ObservedAt<86400;
    internal bool Fresh(long now)=>League==Settings.League&&At>0&&At<=now&&now-At<(Source=="Exchange"?10800:Source==Market.ForgeSource?Market.ForgeLifetime:Source.StartsWith("Ninja-")?18000:32400);
}
internal sealed partial class Market
{
    internal const string Scout="https://api.poe2scout.com/poe2/Leagues/conquerors/";
    internal const string Ninja="https://poe.ninja/poe2/api/economy/stash/current/item/overview?league=Conquerors%20of%20Wraeclast&type=Unique";
    static readonly string[] Categories=["Accessories","Weapons","Armours","Jewels","Flasks","Charms"];
    static readonly string[] ScoutCategories=["accessory","weapon","armour","jewel","flask"];
    internal static readonly string[] Names=["Exchange",ForgeSource,..Categories.Select(k=>"Ninja-"+k),..ScoutCategories.Select(k=>"Scout-"+k)];
    internal static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private readonly Dictionary<string,Snapshot> snapshots=new();
    private readonly object gate=new();
    private readonly string dir;
    internal Action<string>? Message;
    private readonly SemaphoreSlim busy=new(1,1);
    public Market(string dir,bool load=true){
        this.dir=dir;
        if(!load)return;
        LoadVersion();
        leagueRetired=File.Exists(Path.Combine(dir,"league.inactive"));
        foreach(var name in Names){
            try{
                string file=Path.Combine(dir,name+".json");
                if(!File.Exists(file)||new FileInfo(file).Length>6000000)continue;
                var s=JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(file));
                if(s!=null&&s.League==Settings.League&&s.Source==name&&s.Rows!=null&&s.Rows.All(Ok))Put(s,false);
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){}
        }
    }
    static bool Ok(Observation r)=>r!=null&&!string.IsNullOrWhiteSpace(r.Key)&&r.Key.Length<230&&(r.Forge!=null?ValidForge(r):r.Count>0)&&double.IsFinite(r.Ex)&&r.Ex>0&&r.Ex<1e10&&(r.Pairs==null||r.Pairs is {Length:>0 and <=3}&&r.Pairs.All(p=>p!=null&&p.Currency is "Ex" or "Chaos" or "Div"&&p.Count>0&&p.Native>0&&p.Native<1e10&&p.Ex>0&&p.Ex<1e10));
    internal void Put(Snapshot s,bool save=true){
        if(!Names.Contains(s.Source)||!s.Fresh(Now)||s.Rows.Count==0||!s.Rows.All(Ok)||
           s.Rows.Any(x=>(x.Forge!=null)!=(s.Source==ForgeSource)))return;
        if(save)Settings.AtomicWrite(Path.Combine(dir,s.Source+".json"),JsonSerializer.Serialize(s));
        lock(gate)snapshots[s.Source]=s;
    }
    private volatile bool leagueRetired;
    internal bool Inactive=>leagueRetired;
    internal void UpdateLeague(bool active){
        leagueRetired=!active;
        if(string.IsNullOrEmpty(dir))return;
        string path=Path.Combine(dir,"league.inactive");
        if(leagueRetired)Settings.AtomicWrite(path,Settings.League);
        else if(File.Exists(path))File.Delete(path);
    }
    public Snapshot[] Current(long now){lock(gate)return leagueRetired?[]:snapshots.Values.Where(s=>s.Fresh(now)).ToArray();}
    internal int LiveCount(long at)=>Current(at).Sum(s=>s.Rows.Count(x=>s.LiveRow(x,at)));
    public string Summary(){
        if(leagueRetired)return "League inactive · prices paused";
        long now=Now;
        var snaps=Current(now);var runes=snaps.FirstOrDefault(x=>x.Source=="Exchange");
        int uniques=snaps.Where(x=>x.Source!="Exchange"&&x.Source!=ForgeSource).SelectMany(x=>x.Rows.Where(r=>x.LiveRow(r,now))).Select(x=>x.Key).Distinct().Count();
        var forge=snaps.FirstOrDefault(x=>x.Source==ForgeSource);
        return Join(runes!=null?"Exchange "+Age(runes.At,now):"Exchange offline",
            forge!=null?"Forgemarks "+Age(forge.At,now):null,uniques>0?uniques+" unique entries":"Unique prices offline");
    }
    public static string Age(long at,long now){
        long age=Max(0,now-at);
        return age<60?"just now":age<3600?age/60+"m ago":$"{age/3600}h {age%3600/60}m ago";
    }
    public IEnumerable<(Observation row,Snapshot s)> Look(string key,long now){
        foreach(var s in Current(now)){
            var match=s.Rows.Where(r=>r.Key==key&&s.LiveRow(r,now)).Take(2).ToArray();
            if(match.Length==1)yield return(match[0],s);
        }
    }
    public IEnumerable<string> ChanceTargets(string baseName,long now)=>Current(now).Where(x=>x.Source.StartsWith("Scout-")).SelectMany(x=>x.Rows.Where(r=>x.LiveRow(r,now))).Where(x=>x.Chanceable==true&&x.Key.EndsWith("|"+baseName,StringComparison.Ordinal)).OrderByDescending(x=>x.Ex).Select(x=>x.Key.Split('|')[0]);

    static string Str(JsonElement x,string k)=>x.TryGetProperty(k,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()!:"";
    static double NumProp(JsonElement x,string k)=>x.TryGetProperty(k,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetDouble(out var n)&&double.IsFinite(n)?n:0;
    internal static List<Observation> ReadNinja(JsonElement d)
    {
        var core=d.GetProperty("core");
        double ex=Str(core,"primary")=="exalted"?1:NumProp(core.GetProperty("rates"),"exalted");
        if(ex<=0||ex>=100000)throw new InvalidDataException("Invalid reference rate");
        var rows=new List<Observation>();
        foreach(var x in d.GetProperty("lines").EnumerateArray()){
            string name=Str(x,"name"),b=Str(x,"baseType");
            if(name==""||b==""||!x.TryGetProperty("corrupted",out var bad)||bad.ValueKind!=JsonValueKind.False||Str(x,"variant")!="")continue;
            string[]? props=null;
            if(x.TryGetProperty("explicitModifiers",out var mods)&&mods.ValueKind==JsonValueKind.Array)
                props=mods.EnumerateArray().Select(m=>Regex.Replace(Str(m,"text"),@"\[(?:[^\[\]|]+\|)?([^\[\]]+)\]","$1")).ToArray();
            var row=new Observation(name+"|"+b,NumProp(x,"primaryValue")*ex,(int)NumProp(x,"listingCount"),null,props);
            if(Ok(row))rows.Add(row);
        }
        return rows;
    }
    static async Task<Snapshot> NinjaBatch(string cat,CancellationToken cancel){
        using var doc=await Get(Ninja+cat,cancel);
        var rows=ReadNinja(doc.RootElement);
        if(rows.Count==0)throw new InvalidDataException("Empty category");
        return new(Settings.League,"Ninja-"+cat,Now,rows);
    }
    // The undated CurrentPrice can survive after the last actual observation.
    // Accept only an exact dated price and count match in the public price log.
    internal static long LastObservation(JsonElement x){
        if(!x.TryGetProperty("PriceLogs",out var logs)||logs.ValueKind!=JsonValueKind.Array)return 0;
        double current=NumProp(x,"CurrentPrice"),count=NumProp(x,"CurrentQuantity");
        if(current<=0||count<=0)return 0;
        long newest=0;
        foreach(var log in logs.EnumerateArray()){
            if(log.ValueKind!=JsonValueKind.Object||NumProp(log,"Quantity")!=count||
                Abs(NumProp(log,"Price")-current)>1e-8*current)continue;
            if(!DateTimeOffset.TryParse(Str(log,"Time"),Inv,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out var stamp))continue;
            long time=stamp.ToUnixTimeSeconds();
            if(time%21600==0)newest=Max(newest,time);
        }
        return newest;
    }
    static async Task<Snapshot> ScoutBatch(string cat,CancellationToken cancel){
        var rows=new List<Observation>();int pages=1;
        for(int p=1;p<=pages;p++){
            if(p>1)await Task.Delay(900,cancel);
            string url=Scout+"Uniques/ByCategory?category="+cat+"&perPage=100&dataPoints=8&frequencyHours=6"+(p>1?"&page="+p:"");
            using var doc=await Get(url,cancel);var d=doc.RootElement;
            int last=(int)NumProp(d,"Pages");if(last is <1 or >6||p>1&&last!=pages||NumProp(d,"CurrentPage")!=p)throw new InvalidDataException("Category paging changed");
            pages=last;
            foreach(var x in d.GetProperty("Items").EnumerateArray()){
                string key=Str(x,"Name")+"|"+Str(x,"Type");
                if(Str(x,"CategoryApiId")!=cat||Str(x,"Name")==""||Str(x,"Type")=="")continue;
                var row=new Observation(key,NumProp(x,"CurrentPrice"),(int)NumProp(x,"CurrentQuantity"),x.TryGetProperty("IsChanceable",out var ok)&&ok.ValueKind==JsonValueKind.True,ObservedAt:LastObservation(x));
                if(Ok(row))rows.Add(row);
            }
        }
        if(rows.Count==0)throw new InvalidDataException("No valid listings");
        return new(Settings.League,"Scout-"+cat,Now,rows);
    }
}
