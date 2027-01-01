using System.Security.Cryptography;
using System.Text;
using FacetLink;
using Sidekick.Apis.Poe.Trade.Results;
using Sidekick.Game;
using Sidekick.Game.Parser.Items;
using TradeService=Sidekick.Modules.Items.Trade.TradeService;

namespace Sidekick.Modules.Items.FacetLink;

// Only a completed player-initiated page can write to the book. A render,
// quick lookup, or stale completion cannot extend the lifetime of an ask.
internal sealed record MapBatch(string League,Guid Id)
{
    internal static MapBatch? Start(Item item,IServiceProvider? services){
        static bool Map(string? type)=>type is "Waystone" or "Waystone (Tier 15)" or "Waystone (Tier 16)"||
            type?.EndsWith(" Tablet",StringComparison.Ordinal)==true;
        if(services==null||!Map(item.Type)&&!Map(item.TradeItem?.Type))return null;
        string league=PriceReads.League(services);
        return string.IsNullOrWhiteSpace(league)?null:new(league,Guid.NewGuid());
    }
}

internal sealed partial class MapBook : IDisposable
{
    internal static readonly MapBook Session=new(TimeProvider.System);
    internal const int Limit=1600;
    private readonly Dictionary<Guid,Observation> history=new();
    private readonly Lock gate=new();
    private readonly TimeProvider time;
    private readonly byte[] salt=RandomNumberGenerator.GetBytes(32);
    private ITimer? sweep;
    private bool closed;
    private string league="";
    private sealed record Observation(Guid Seller,string Currency,decimal Amount,MapTarget Target,
        Guid Batch,DateTimeOffset Indexed,DateTimeOffset Seen,long Tick);

    internal MapBook(TimeProvider clock)=>time=clock;
    private Guid Token(string text)=>new(HMACSHA256.HashData(salt,Encoding.UTF8.GetBytes(text)).AsSpan(0,16));
    private double Age(Observation x,DateTimeOffset now,long tick)=>
        Math.Max((now-x.Seen).TotalSeconds,time.GetElapsedTime(x.Tick,tick).TotalSeconds);
    private void Prune(DateTimeOffset now,long tick){
        double remaining=MapQuote.Lifetime;
        foreach(var pair in history){
            double age=Age(pair.Value,now,tick);
            if(age<0||age>=MapQuote.Lifetime||now<pair.Value.Seen||now-pair.Value.Indexed>TimeSpan.FromHours(24))
                history.Remove(pair.Key);
            else remaining=Math.Min(remaining,MapQuote.Lifetime-age);
        }
        if(history.Count==0){
            sweep?.Change(Timeout.InfiniteTimeSpan,Timeout.InfiniteTimeSpan);
            return;
        }
        // One in-process expiry alarm. No network, clipboard, screen or file access.
        sweep??=time.CreateTimer(_=>Expire(),null,Timeout.InfiniteTimeSpan,Timeout.InfiniteTimeSpan);
        sweep.Change(TimeSpan.FromSeconds(Math.Max(.01,remaining)),Timeout.InfiniteTimeSpan);
    }
    private void Expire(){
        lock(gate){if(!closed)Prune(time.GetUtcNow(),time.GetTimestamp());}
    }
    public void Dispose(){
        lock(gate){
            closed=true;
            history.Clear();
            sweep?.Dispose();
            CryptographicOperations.ZeroMemory(salt);
        }
    }
    internal int Count { get {lock(gate)return history.Count;} }
    private void Switch(string active){
        if(active!=league){
            history.Clear();
            league=active;
        }
    }

    internal static void RecordPage(IServiceProvider? services,AskSearch? search,TradeSearchResult? response,
        IReadOnlyCollection<string> requested,IEnumerable<TradeResult> rows){
        try{
            if(services==null||search?.Batch is not {} batch||response==null||
                !ReferenceEquals(search.Response,response)||batch.League!=PriceReads.League(services))return;
            Session.Observe(batch,requested,rows);
        }catch(Exception){ /* A comparison failure must never interrupt the player's search. */ }
    }
    internal void Observe(MapBatch batch,IReadOnlyCollection<string> requested,IEnumerable<TradeResult> rows){
        if(string.IsNullOrWhiteSpace(batch.League)||batch.Id==Guid.Empty||requested.Count is 0 or >10)return;
        var ids=requested.ToHashSet(StringComparer.Ordinal);
        lock(gate){
            if(closed)return;
            var now=time.GetUtcNow();var tick=time.GetTimestamp();
            Switch(batch.League);
            foreach(var result in rows){
                if(result==null||string.IsNullOrWhiteSpace(result.Id)||!ids.Remove(result.Id))continue;
                var id=Token(result.Id);
                // Replace a stale price, even when the new row is unpriced.
                if(history.TryGetValue(id,out var prior)&&prior.Batch==batch.Id)continue;
                history.Remove(id);
                try{
                    var listing=result.Listing;
                    if(result.Item is not {} item||listing?.Price is not {Amount:>=.0001m and <=1000000000m} p||
                       decimal.Round(p.Amount,4)!=p.Amount||AskEvidence.Denomination(p.Currency) is not {} currency||
                       string.IsNullOrWhiteSpace(listing.Account?.Name)||listing.Indexed==default||
                       listing.Indexed>now.AddMinutes(5)||listing.Indexed<now.AddHours(-24)||
                       MapListings.Target(item) is not {} target)continue;
                    var seller=Token(listing.Account.Name.Trim().ToUpperInvariant());
                    history[id]=new(seller,currency,p.Amount,target,batch.Id,listing.Indexed,now,tick);
                }catch(Exception){ /* Skip a malformed row without dropping the rest of the page. */ }
            }
            Prune(now,tick);
            if(history.Count>Limit){
                foreach(var key in history.OrderBy(p=>p.Value.Tick).Take(history.Count-Limit).Select(p=>p.Key).ToArray())
                    history.Remove(key);
            }
        }
    }

    internal MapQuote Editor(Item item,MapTarget target,TradeService service,string? active){
        if(item.Game!=GameType.Poe2||string.IsNullOrWhiteSpace(active))return new(MapRead.Unavailable);
        if(service.IsLoading)return new(MapRead.Loading);
        if(service.ResultError!=null||service.Rejected!=null)return new(MapRead.Failed);
        if(service.ItemTradeResult==null)return Lookup(target,active);
        if(service.FacetSearch is not {Batch:{} batch} search||search.Subject!=item.Id||
           !ReferenceEquals(search.Response,service.ItemTradeResult)||batch.League!=active)return new(MapRead.Unavailable);
        if(service.ItemTradeResult.Result is not {Count:>0}||service.TradeItems.Count==0)return new(MapRead.NoMatch);
        return Lookup(target,active,batch.Id);
    }

    internal MapQuote Lookup(MapTarget target,string? active,Guid? batch=null){
        if(string.IsNullOrWhiteSpace(active))return new(MapRead.Unavailable);
        lock(gate){
            if(closed)return new(MapRead.Unavailable);
            Switch(active);
            var now=time.GetUtcNow();var tick=time.GetTimestamp();
            Prune(now,tick);
            var matches=new List<Candidate>();
            foreach(var x in history.Values){
                if(batch.HasValue&&batch!=x.Batch)continue;
                var match=MapComparison.Compare(target,x.Target,out int distance);
                if(match!=MapComparison.Match.None)
                    matches.Add(new(x,match,distance,(int)Age(x,now,tick)));
            }
            if(matches.Count==0)return new(batch.HasValue?MapRead.NoMatch:MapRead.Search);
            return Summarize(matches,batch.HasValue,now);
        }
    }
}
