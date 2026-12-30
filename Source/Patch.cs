namespace Facet;
internal sealed partial class Market
{
    internal const string VersionUrl="https://data.exiledata.dev/current.json";
    // A public build number only. Never fetch replacement data or executable code here.
    internal sealed record BuildStamp(string Version,long Time);
    private volatile BuildStamp? version;
    internal static BuildStamp? ReadStamp(JsonElement d,long now){
        if(d.ValueKind!=JsonValueKind.Object||!d.TryGetProperty("games",out var games)||games.ValueKind!=JsonValueKind.Object)return null;
        string v=Str(games,"poe2");
        if(v.Length>30||!Regex.IsMatch(v,@"\A[0-9]{1,4}(?:\.[0-9]{1,5}){2,5}\z",RegexOptions.CultureInvariant))return null;
        if(!DateTimeOffset.TryParse(Str(d,"checkedAt"),Inv,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out var stamp))return null;
        long checkedAt=stamp.ToUnixTimeSeconds();
        return now-checkedAt is >=0 and <86400?new BuildStamp(v,checkedAt):null;
    }
    void LoadVersion(){
        string file=Path.Combine(dir,"version.json");
        try{
            if(!File.Exists(file)||new FileInfo(file).Length>2000)return;
            using var state=JsonDocument.Parse(File.ReadAllText(file));
            version=ReadStamp(state.RootElement,Now);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException){}
    }
    internal BuildStamp? FreshStamp=>version is {} v&&Now-v.Time is >=0 and <86400?v:null;
    internal string? PublicBuild=>FreshStamp?.Version;
    // See docs/Catalogue.md. Only whitelist checked pairs, never a version prefix.
    internal static bool Compatible(string local,string active)=>local==active||
        local=="1.0.0.5.2"&&active=="1.0.0.5.3"||
        local=="1.0.1.2.2"&&active=="1.0.1.2.3";
    internal bool VersionChanged(string local)=>PublicBuild is string active&&!Compatible(local,active);
    internal string VersionStatus(string local){
        if(FreshStamp is not {} stamp)return "Local game data "+local+" · latest build unconfirmed";
        string text=VersionChanged(local)?"Game build "+stamp.Version+" differs from local "+local+". Check the original rolls.":
            local==stamp.Version?"Game data match "+local:"Game build "+stamp.Version+" verified against catalogue "+local;
        return text+" · checked "+Age(stamp.Time,Now);
    }
    internal async Task CheckVersion(CancellationToken cancel){
        if(string.IsNullOrWhiteSpace(dir))return;
        try{
            if(version is {} s&&Now-s.Time is >=0 and <21600)return;
            string attempt=Path.Combine(dir,"version.attempt");
            if(File.Exists(attempt)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(attempt)<TimeSpan.FromHours(1))return;
            Settings.AtomicWrite(attempt,Now.ToString());
            using var response=await Get(VersionUrl,cancel);
            var stamp=ReadStamp(response.RootElement,Now);
            if(stamp==null)return;
            version=stamp;
            var state=new{checkedAt=DateTimeOffset.FromUnixTimeSeconds(stamp.Time).ToString("O",Inv),games=new{poe2=stamp.Version}};
            Settings.AtomicWrite(Path.Combine(dir,"version.json"),JsonSerializer.Serialize(state));
        }catch(Exception e)when(e is not OperationCanceledException){
            // Price refresh is independent. Ignore a missing or invalid version response.
        }
    }
}
