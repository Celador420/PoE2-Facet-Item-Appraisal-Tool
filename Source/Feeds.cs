using System.Diagnostics;
namespace Facet;
internal sealed partial class Market
{
    // Fixed public aggregates only. There are no free-form URLs and no item or account data.
    static HashSet<string> Allowed=>[
      VersionUrl,ForgeUrl,
      "https://api.poe2scout.com/poe2/Leagues", Scout+"ExchangeSnapshot",Scout+"SnapshotPairs",
      ..Categories.Select(c=>Ninja+c),
      ..ScoutCategories.SelectMany(c=>Enumerable.Range(1,6).Select(p=>Scout+"Uniques/ByCategory?category="+c+"&perPage=100&dataPoints=8&frequencyHours=6"+(p>1?"&page="+p:"")))];
    static async Task<JsonDocument> Get(string url,CancellationToken cancel)
    {
        if(!Allowed.Contains(url))throw new InvalidOperationException("Not a configured feed");
        var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"curl.exe")){RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true,UseShellExecute=false};
        foreach(string arg in new[]{"-q","-fsS","--compressed","--max-time","40","--connect-timeout","10","--max-filesize","14000000","--proto","=https","--user-agent","Facet-PoE2/0.4 (personal item companion)",url})psi.ArgumentList.Add(arg);
        cancel.ThrowIfCancellationRequested();
        using var proc=Process.Start(psi)??throw new IOException();
        var error=proc.StandardError.ReadToEndAsync(cancel);
        using var data=new MemoryStream();
        await proc.StandardOutput.BaseStream.CopyToAsync(data,cancel);
        await proc.WaitForExitAsync(cancel);cancel.ThrowIfCancellationRequested();
        var err=(await error).Trim();
        if(proc.ExitCode!=0)throw new IOException("Download failed "+proc.ExitCode+" · "+err[..Min(err.Length,90)]);
        if(data.Length>14000000)throw new IOException("Oversized feed");
        return JsonDocument.Parse(data.ToArray(),new JsonDocumentOptions{MaxDepth=48});
    }
    static async Task<long> Epoch(CancellationToken cancel){
        using var d=await Get(Scout+"ExchangeSnapshot",cancel);
        if(Str(d.RootElement,"BaseCurrencyApiId")!="exalted")throw new InvalidDataException("Reference currency changed");
        long epoch=(long)NumProp(d.RootElement,"Epoch");
        if(epoch%3600!=0||Now-epoch is <3600 or >=10800)throw new InvalidDataException("No recent completed hour");
        return epoch;
    }
    internal static List<Observation> ReadPairs(JsonElement root)
    {
        long id=0;var rows=new List<Observation>();
        var trades=new Dictionary<string,List<(string currency,int count,double price)>>(StringComparer.Ordinal);
        void Keep(JsonElement item,JsonElement money,double units,double paid){
            var key=Str(item,"Text");
            string denom=Str(money,"ApiId") switch{"exalted"=>"Ex","divine"=>"Div","chaos"=>"Chaos",_=>""};
            if(denom==""||key==""||Str(item,"ApiId")=="exalted"||units<=0||units>int.MaxValue||units!=Floor(units)||paid<=0)return;
            if(!trades.TryGetValue(key,out var list))trades[key]=list=[];
            list.Add((denom,(int)units,paid/units));
        }
        foreach(var x in root.EnumerateArray()){
            long sid=(long)NumProp(x,"CurrencyExchangeSnapshotId");
            if(sid<=0||id!=0&&id!=sid)throw new InvalidDataException("Mixed hours");
            id=sid;
            var a=x.GetProperty("CurrencyOne");var b=x.GetProperty("CurrencyTwo");
            double av=NumProp(x.GetProperty("CurrencyOneData"),"VolumeTraded"),bv=NumProp(x.GetProperty("CurrencyTwoData"),"VolumeTraded");
            if(x.TryGetProperty("BaseCurrencyApiId",out _)&&Str(x,"BaseCurrencyApiId")!="exalted")
                throw new InvalidDataException("Unexpected currency reference");
            Keep(a,b,av,bv);Keep(b,a,bv,av);
        }
        var exRates=new Dictionary<string,double>{{"Ex",1}};
        foreach(var (label,name) in new[]{("Chaos","Chaos Orb"),("Div","Divine Orb")}){
            if(!trades.TryGetValue(name,out var values))continue;
            var vs=values.Where(k=>k.currency=="Ex").ToArray();
            if(vs.Length==1&&vs[0].count>=1000)exRates[label]=vs[0].price;
        }
        foreach(var (name,values) in trades){
            if(values.GroupBy(k=>k.currency).Any(g=>g.Count()!=1))continue;
            var ps=values.Where(k=>exRates.ContainsKey(k.currency)&&(k.currency=="Ex"||name is not ("Chaos Orb" or "Divine Orb")))
                .Select(k=>new PairPrice(k.currency,k.count,k.price,k.price*exRates[k.currency]))
                .OrderByDescending(p=>p.Count).ToArray();
            if(ps.Length==0)continue;
            var main=ps.FirstOrDefault(p=>p.Currency=="Ex")??ps[0];
            var row=new Observation(name,main.Ex,main.Count,Pairs:ps);
            if(Ok(row))rows.Add(row);
        }
        return rows;
    }
    async Task<Snapshot> Exchange(CancellationToken cancel)
    {
        long t=await Epoch(cancel);
        var cached=Current(Now).FirstOrDefault(s=>s.Source=="Exchange");
        if(cached!=null&&cached.At>=t&&cached.Rows.All(x=>x.Pairs!=null))return cached;
        using var doc=await Get(Scout+"SnapshotPairs",cancel);
        var rows=ReadPairs(doc.RootElement);
        if(rows.Count<40||await Epoch(cancel)!=t)throw new InvalidDataException("Incomplete hourly data");
        return new(Settings.League,"Exchange",t,rows);
    }
    public async Task<List<string>> Refresh(CancellationToken cancel)
    {
        var issues=new List<string>();
        if(!await busy.WaitAsync(0,cancel))return issues;
        try{
            var todo=Names.Where(n=>{
                var s=Current(Now).FirstOrDefault(x=>x.Source==n);
                if(s!=null&&(!n.StartsWith("Scout-")||s.Rows.Any(x=>x.ObservedAt>0))&&(n!="Exchange"||s.Rows.All(x=>x.Pairs!=null))&&Now-s.At<(n==ForgeSource?3600:n=="Exchange"?7350:n.StartsWith("Scout-")?21600:7200))return false;
                string file=Path.Combine(dir,n+".attempt");
                return !File.Exists(file)||DateTime.UtcNow-File.GetLastWriteTimeUtc(file)>TimeSpan.FromMinutes(15);
            }).ToArray();
            if(todo.Length==0)return issues;
            try{
                string path=Path.Combine(dir,"league.attempt");
                if(File.Exists(path)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(path)<TimeSpan.FromMinutes(10))return ["Waiting before retrying league check"];
                Settings.AtomicWrite(path,Now.ToString());
                using var d=await Get("https://api.poe2scout.com/poe2/Leagues",cancel);
                UpdateLeague(d.RootElement.EnumerateArray().Any(l=>Str(l,"Value")==Settings.League&&Str(l,"ShortName")=="conquerors"&&Str(l,"BaseCurrencyApiId")=="exalted"&&l.GetProperty("IsCurrent").GetBoolean()));
                if(Inactive)return ["League has changed. Check the league before using prices."];
                File.Delete(path);
            }catch(Exception e) when(e is not OperationCanceledException){return ["League check failed · "+e.Message];}
            var tasks=todo.GroupBy(n=>n.StartsWith("Ninja-")).Select(async group=>{
                foreach(string n in group){
                    cancel.ThrowIfCancellationRequested();
                    try{
                        Settings.AtomicWrite(Path.Combine(dir,n+".attempt"),Now.ToString());
                        var s=n=="Exchange"?await Exchange(cancel):n==ForgeSource?await Forgemarks(cancel):n.StartsWith("Ninja-")?await NinjaBatch(n[6..],cancel):await ScoutBatch(n[6..],cancel);
                        Put(s);
                        Message?.Invoke($"{n} · {s.Rows.Count} rows · {Age(s.At,Now)}");
                    }catch(Exception e) when(e is not OperationCanceledException){
                        lock(issues)issues.Add(n+" · "+e.Message);
                        Message?.Invoke(n+" · failed");
                        if(e.Message.Contains("429")||e.Message.Contains("403"))break;
                    }
                    await Task.Delay(1000,cancel);
                }
            });
            await Task.WhenAll(tasks);return issues;
        }finally{busy.Release();}
    }
}
