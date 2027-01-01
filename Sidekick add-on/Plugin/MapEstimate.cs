using FacetLink;

namespace Sidekick.Modules.Items.FacetLink;

internal sealed partial class MapBook
{
    private sealed record Candidate(Observation Ask,MapComparison.Match Match,int Distance,int Age);
    private static MapQuote Summarize(List<Candidate> rows,bool current,DateTimeOffset now){
        // A broad search can return many near duplicates. Count the nearest
        // item per seller once across pages and searches, never the API total.
        bool close=rows.Any(x=>x.Match==MapComparison.Match.Close);
        var buckets=rows.Where(x=>!close||x.Match==MapComparison.Match.Close)
            .GroupBy(x=>x.Ask.Seller)
            .Select(g=>g.OrderBy(x=>x.Distance).ThenByDescending(x=>x.Ask.Tick).ThenByDescending(x=>x.Ask.Indexed).First())
            .GroupBy(x=>x.Ask.Currency)
            .Select(g=>g.OrderBy(x=>x.Ask.Amount).ToArray())
            .OrderByDescending(g=>g.Length).ThenBy(g=>g[0].Ask.Currency,StringComparer.Ordinal).ToArray();
        static AskBand Band(Candidate[] group)=>new(group[0].Ask.Currency,group[0].Ask.Amount,group[^1].Ask.Amount,group.Length);
        var primary=buckets[0];
        var main=Band(primary);
        var other=buckets.Length>1?Band(buckets[1]):null;
        int age=buckets.Take(2).SelectMany(g=>g).Max(x=>x.Age);
        int extra=Math.Max(0,buckets.Length-2);
        // Keep a single anomalous ask from determining the estimate. The
        // middle cluster must cover at least 80% of independent quotes and
        // at least five sellers. Never interpolate an unlisted price.
        if(close&&main.Sellers>=5&&main.Sellers>buckets.Skip(1).Sum(g=>g.Length)){
            decimal median=primary[(primary.Length-1)/2].Ask.Amount;
            var cluster=primary.Where(x=>x.Ask.Amount>=median*.8m&&x.Ask.Amount<=median*1.2m&&
                now-x.Ask.Indexed<=TimeSpan.FromHours(12)).ToArray();
            if(cluster.Length>=5&&cluster.Length*5>=primary.Length*4&&cluster.Length>buckets.Skip(1).Sum(g=>g.Length)){
                var estimate=cluster[(cluster.Length-1)/2].Ask.Amount;
                return new(MapRead.Estimate,Band(cluster),other,estimate,age,current,extra);
            }
        }
        var state=!close?MapRead.Wider:main.High>main.Low*1.5m?MapRead.Spread:MapRead.Similar;
        return new(state,main,other,null,age,current,extra);
    }
}
