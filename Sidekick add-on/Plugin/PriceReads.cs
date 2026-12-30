using System.Runtime.CompilerServices;
using Sidekick.Apis.Poe2Scout.History.Models;
using Sidekick.Apis.PoeNinja.Exchange;
using Sidekick.Apis.PoeNinja.Stash;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Providers;

namespace Sidekick.Modules.Items.FacetLink;

// The Razor components can be recreated or receive the same parameters more
// than once during a single check. Share the provider task for the exact item
// object only. A new copy of the same item is a new deliberate check.
internal sealed class PriceReads
{
    private sealed class Owner { internal PriceReads? Active; }
    private static readonly ConditionalWeakTable<Item,Owner> Owners = new();
    private readonly Item item;
    private readonly Owner owner;
    private readonly string league;
    private readonly ExchangeFeed feed;
    private readonly Once<NinjaCurrency> currencies = new();
    private readonly Once<NinjaStash> stashes = new();
    private readonly Once<ScoutHistory> histories = new();
    private PriceReads(Item item,Owner owner,string league)
    {
        this.item=item;this.owner=owner;this.league=league;
        feed=ExchangeFeed.For(item);
    }
    internal static string League(IServiceProvider services)
    {
        try { return (services.GetService(typeof(LeagueProvider)) as LeagueProvider)?.Current?.Id ?? ""; }
        catch (InvalidOperationException) { return ""; }
    }
    internal static PriceReads For(Item item,string league)
    {
        var owner=Owners.GetValue(item,static _=>new());
        lock(owner)
        {
            if(owner.Active?.league==league)return owner.Active;
            bool changed=owner.Active!=null;
            var fresh=owner.Active=new(item,owner,league);
            if(changed)fresh.feed.ResetSources(item);
            return fresh;
        }
    }
    internal bool Current { get { lock(owner)return owner.Active==this; } }
    internal Task<List<NinjaCurrency>?> Exchange(Func<Task<List<NinjaCurrency>>> read) =>
        currencies.Get(()=>Guard(league,"exchange",item.InvariantDefinition?.NinjaExchangeItems?.Select(x=>x.Type)??[],
            read,rows=>{if(Current)feed.AcceptNinja(item,rows);}));
    internal Task<List<NinjaStash>?> Stash(Func<Task<List<NinjaStash>>> read) =>
        stashes.Get(()=>Guard(league,"stash",item.InvariantDefinition?.NinjaStashItems?.Select(x=>x.Type)??[],
            read,_=>{}));
    internal Task<List<ScoutHistory>?> Scout(Func<Task<List<ScoutHistory>>> read) =>
        histories.Get(()=>{
            int generation=feed.BeginScout();
            return Guard(league,"scout",[],read,rows=>{if(Current)feed.AcceptScout(generation,item,rows);});
        });

    // Bounded lock stripes cover simultaneous checks of different items using
    // the same cache file. A fixed order avoids deadlocks for multi-type items.
    // Another process can still have the file open. Null signals an unavailable
    // source, whereas an empty list means a successful read with no matches.
    private static readonly SemaphoreSlim[] Gates=Enumerable.Range(0,127).Select(_=>new SemaphoreSlim(1,1)).ToArray();
    internal static async Task<List<T>?> Guard<T>(string league,string source,IEnumerable<string?> types,
        Func<Task<List<T>>> read,Action<List<T>?> finish)
    {
        int[] keys=[];
        int held=0;
        List<T>? result=null;
        try
        {
            keys=types.Select(t=>(StringComparer.OrdinalIgnoreCase.GetHashCode($"{source}/{league}/{t}")&int.MaxValue)%Gates.Length)
                .Distinct().Order().ToArray();
            foreach(int index in keys){await Gates[index].WaitAsync();held++;}
            result=await read();
        }
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.WriteLine($"Facet {source} unavailable ({ex.GetType().Name})");
        }
        finally
        {
            while(held>0)Gates[keys[--held]].Release();
        }
        try { finish(result); }
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.WriteLine($"Facet {source} invalid response ({ex.GetType().Name})");
            if(result!=null)finish(null);
            return null;
        }
        return result;
    }
    private sealed class Once<T>
    {
        private TaskCompletionSource<List<T>?>? completion;
        internal Task<List<T>?> Get(Func<Task<List<T>?>> start)
        {
            lock(this)
            {
                if(completion!=null)return completion.Task;
                completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            _=Start(start);
            return completion.Task;
        }
        private async Task Start(Func<Task<List<T>?>> start)
        {
            try { completion!.SetResult(await start()); }
            catch(Exception ex) when(ex is not OutOfMemoryException)
            {
                System.Diagnostics.Trace.WriteLine($"Facet price view unavailable ({ex.GetType().Name})");
                completion!.SetResult(null);
            }
        }
    }
}
