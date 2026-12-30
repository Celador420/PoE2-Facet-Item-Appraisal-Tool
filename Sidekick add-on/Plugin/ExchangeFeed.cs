using System.Globalization;
using System.Runtime.CompilerServices;
using FacetLink;
using Sidekick.Apis.Poe2Scout.History.Models;
using Sidekick.Apis.PoeNinja.Exchange;
using Sidekick.Game.Parser.Items;
namespace Sidekick.Modules.Items.FacetLink;

internal sealed record SourceRate(decimal Ex, int? Count, DateTimeOffset Stamp);
internal sealed record ExchangeView(Brief Card,string? History=null);

// Scope the two existing provider responses to the exact parsed item.
// An old overlay can finish late. It has no access to the next item's feed.
internal sealed class ExchangeFeed
{
    private static readonly ConditionalWeakTable<Item,ExchangeFeed> Feeds=new();
    internal static ExchangeFeed For(Item item)=>Feeds.GetValue(item,static i=>
        new(i.InvariantDefinition?.NinjaExchangeItems is { Count:>0 },i.Definition?.ScoutItems is { Count:>0 }));
    private SourceRate? ninja,scout;
    private bool ninjaPending,scoutPending;
    private int generation;
    internal event Action? Changed;
    internal ExchangeFeed(bool waitNinja=false,bool waitScout=false){
        ninjaPending=waitNinja;scoutPending=waitScout;
    }
    internal void ResetSources(Item item){
        ++generation;
        ninja=scout=null;
        ninjaPending=item.InvariantDefinition?.NinjaExchangeItems is {Count:>0};
        scoutPending=item.Definition?.ScoutItems is {Count:>0};
        Changed?.Invoke();
    }
    internal int BeginScout(){
        scoutPending=true;scout=null;
        var next=++generation;Changed?.Invoke();return next;
    }
    internal static ScoutHistoryLog? Latest(List<ScoutHistoryLog>? logs)=>logs?.MaxBy(x=>x.Time);
    internal void AcceptScout(int reading,Item subject,List<ScoutHistory>? results){
        if(reading!=generation)return;
        var records=subject.Definition?.ScoutItems;
        var log=results is [{Item.IsCurrency:true} row]&&records is { Count:1 }&&
            records.First().ItemId==row.Item.ItemId?Latest(row.Exalted):null;
        Scout(log is {Price:>0 and <=1_000_000_000m}?new(log.Price,log.Quantity,log.Time):null);
    }
    internal void AcceptNinja(Item subject,List<NinjaCurrency>? rows){
        var candidates=subject.InvariantDefinition?.NinjaExchangeItems;
        if(rows is not [var row]||candidates is not {Count:1}||string.IsNullOrWhiteSpace(row.Id)||
           candidates.First().TradeId!=row.Id){Ninja(null);return;}
        var ex=row.Trades.Where(t=>t.ExchangeId is "exalted" or "exalted-orb").ToArray();
        // The volume belongs to the provider's primary currency, not to
        // the converted Ex row. It is never added to the exchange trade count.
        var volume=row.Trades.Where(t=>t.Volume!=null).ToArray();
        Ninja(ex is [{Value:>0 and <=1_000_000_000m} rate]?
            new(rate.Value,volume.Length==1?volume[0].Volume:null,row.LastUpdated):null);
    }
    internal void Ninja(SourceRate? rate){ninja=rate;ninjaPending=false;Changed?.Invoke();}
    internal void Scout(SourceRate? rate){scout=rate;scoutPending=false;Changed?.Invoke();}
    internal static string Price(decimal value)=>value is >0 and <.005m?"<0.01":
        decimal.Round(value,2,MidpointRounding.AwayFromZero).ToString("0.##",CultureInfo.InvariantCulture);
    private static bool Fresh(SourceRate? v,DateTimeOffset now)=>v is {Ex:>=.000000000001m and <=1_000_000_000m}&&
        v.Stamp>=now.AddHours(-6)&&v.Stamp<=now.AddMinutes(5);
    private static string Age(DateTimeOffset time,DateTimeOffset now){
        if(time==default||time>now.AddMinutes(5))return "age unknown";
        var span=now-time;
        return span.TotalHours>=24?$"{(int)span.TotalDays}d ago":span.TotalHours>=1?$"{(int)span.TotalHours}h ago":
            span.TotalMinutes>=1?$"{(int)span.TotalMinutes}m ago":"just now";
    }
    private static Reading Source(string label,SourceRate? rate,bool pending,bool listings,DateTimeOffset now){
        if(rate==null)return new(label,"—",pending?"Checking…":"No Ex reference");
        var count=rate.Count is >=0?
            (listings?$"{rate.Count:N0} "+(rate.Count==1?"listing":"listings"):$"Volume {rate.Count:N0}"):"Count unknown";
        var age=Age(rate.Stamp,now);
        return new(label,Price(rate.Ex)+" Ex",count+" · "+(Fresh(rate,now)?"":"stale · ")+age);
    }

    internal ExchangeView Compare(Brief brief,DateTimeOffset now,string? league){
        if(brief.Market is not {} m||brief.Metrics.Length!=4||brief.Caution!=null)return new(brief);
        if(league!=m.League){
            var safe=brief with {Title="Check league",Tone="gold",ExchangeEx=null,
                Reason="Facet trade history is for "+m.League+". Check prices in the selected league.",
                Metrics=[new("Market","—","League differs"),new("Stack",brief.Units.ToString(),"Units"),
                    new("Price confidence","None","Check league"),new("Value","—","Check orders")]};
            return new(safe);
        }
        var pending=ninjaPending||scoutPending;
        bool a=Fresh(ninja,now),b=Fresh(scout,now);
        decimal ratio=a&&b?Math.Max(ninja!.Ex,scout!.Ex)/Math.Min(ninja.Ex,scout.Ex):1;
        var unit=m.ForgeUnit??brief.ExchangeEx/Math.Max(1,brief.Units);
        bool Apart(decimal v)=>unit is >0&&(v>1.45m*unit||unit>1.45m*v);
        bool independent=ratio>1.45m;
        bool split=m.Conflict||independent||a&&Apart(ninja!.Ex)||b&&Apart(scout!.Ex);
        var prices=brief.Metrics.ToArray();
        if(!m.ForgeConflict&&m.ForgeUnit==null&&(ninja!=null||scout!=null||pending||m.Lineage)){
            prices[0]=Source("poe.ninja",ninja,ninjaPending,false,now);
            prices[1]=Source("PoE2Scout",scout,scoutPending,true,now);
        }
        var instant=DateTimeOffset.FromUnixTimeSeconds(m.Hour);
        string? history=m.Rates.Length==0?null:
            "Facet · Scout trades in the same hour ("+instant.ToLocalTime().ToString("dd MMM HH:mm",CultureInfo.InvariantCulture)+
            " local, "+Age(instant,now)+") · "+string.Join(" · ",m.Rates.Select(x=>
                x.Currency+" market "+Price((decimal)x.Ex)+" Ex ("+x.Traded.ToString("N0",CultureInfo.InvariantCulture)+" traded)"));
        var next=brief with {Metrics=prices,ExchangeEx=split||pending?null:brief.ExchangeEx};
        if(split){
            prices[2]=new("Price confidence","None","Rates disagree");
            prices[3]=new("Per unit","Check orders","Before gold");
            if(m.ForgeUnit is {} forge){
                prices[0]=new("poe.ninja",Price(forge)+" Ex","Per unit");
                prices[1]=b&&Apart(scout!.Ex)?Source("PoE2Scout",scout,false,true,now):Source("Sidekick",ninja,false,false,now);
            }
            string detail=m.ForgeUnit!=null?"The references disagree.":independent?"References differ by "+Price(ratio)+"×.":
                m.Conflict?"Currency markets disagree within the same hour.":"The reference differs from hourly trades.";
            next=next with {Title="Check the exchange",Tone="gold",
                Reason=m.ForgeConflict?brief.Reason:detail+" Check live orders in your currency before selling."};
        }else if(unit==null&&(a||b||m.Lineage)){
            var close=a&&b&&ratio<=1.20m;
            prices[2]=new("Price confidence",close?"Low":"None",close?"References only":"Thin evidence");
            prices[3]=new("Per unit",close?(scout!.Ex<.005m?"":"≈")+Price(scout.Ex>=1?Math.Round(scout.Ex,1):scout.Ex)+" Ex":"Check orders","Before gold");
            next=next with {Title=close?"Exchange reference":m.Lineage?"Lineage support":"Check the exchange",
                Reason=close?"Both references are close. Check stock and live orders before selling.":
                    "Too little matching trade history. Check live orders on the Currency Exchange."};
        }
        // The destructive rune warning remains visible even on a disagreement.
        if(brief.Title=="Destructive socket effect")next=next with {Title=brief.Title,Reason=brief.Reason,Tone=brief.Tone};
        return new(next,split||unit==null||m.Lineage?history:null);
    }
}
