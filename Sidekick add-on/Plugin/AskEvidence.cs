using System.Globalization;
using System.Text.RegularExpressions;
using FacetLink;
using Sidekick.Apis.Poe.Trade.Models;
using Sidekick.Apis.Poe.Trade.Results;
using Sidekick.Game;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Stats;
using Sidekick.Game.Providers.Extensions;
using Sidekick.Modules.Items.Trade;
using TradeFilter = Sidekick.Game.Parser.Filters.Types.TradeFilter;

namespace Sidekick.Modules.Items.FacetLink;

// Only the identity of the submitted item and selected stat lines is captured.
// Keep a reference to the exact response. Never re-use the display after a clear,
// a different item, or an earlier request completing behind a more recent one.
internal sealed record AskSearch(Guid Subject, Stat[] Selected, (string Id,double? Min,double? Max)[] Pseudos, TradeSearchResult? Response=null, MapBatch? Batch=null)
{
    internal static AskSearch? Capture(Item item, IEnumerable<TradeFilter> filters,IServiceProvider? services=null){
        if(!FacetSession.Connected || item.Game!=GameType.Poe2)return null;
        try{
            var fields=All(filters).Where(f=>f.Checked).ToArray();
            return new(item.Id,fields.OfType<StatFilter>().Select(f=>TradeRows.Original(f.Stat)).Distinct().ToArray(),
                fields.OfType<PseudoFilter>().Select(f=>(f.Stat.Id??"",f.Min,f.Max)).ToArray(),
                Batch:MapBatch.Start(item,services));
        }catch(Exception){return null;} // Unfamiliar controls cannot interrupt native Search.
    }
    static IEnumerable<TradeFilter> All(IEnumerable<TradeFilter> filters){
        foreach(var f in filters){
            if(f is ExpandableFilter nested){foreach(var child in All(nested.Filters))yield return child;}
            else yield return f;
        }
    }
    internal AskSearch? Bind(TradeSearchResult? response)=>response==null?null:this with {Response=response};
}

internal sealed record AskCard(Reading Confidence, Reading Price, string Note, string Details, bool Suggested=false, AskState Status=AskState.Manual,
    AskKind Kind=AskKind.None,int Sellers=0,AskReason Reason=AskReason.None){
    internal AskUpdate Quick(long id){
        if(Suggested)return new(id,AskState.Suggested,Price.Value,Confidence.Value);
        if(Kind!=AskKind.None)return new(id,Status,Price.Value,"",Kind,Sellers,Reason);
        return new(id,Status,Reason:Reason);
    }
}
internal static partial class AskEvidence
{
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    const int MaxSellers=10;
    static readonly TimeSpan Recent=TimeSpan.FromHours(48);
    static readonly TimeSpan AgeLimit=TimeSpan.FromDays(7);
    static readonly Regex Numbers=new(@"[+-]?\d+(?:\.\d+)?",RegexOptions.CultureInvariant);
    static readonly Regex Spaces=new(@"\s+",RegexOptions.CultureInvariant);
    static readonly Regex AddedRange=new(@"^adds ([0-9.]+)\s*[-–]\s*([0-9.]+) ",RegexOptions.CultureInvariant);
    static readonly Regex Absolute=new(@"(?:level of|additional (?:arrow|projectile)|number of|charm slots|per |reduced |less |damage taken|[0-9] seconds)",RegexOptions.CultureInvariant);
    internal static string? Denomination(string? name)=>name?.Trim().ToLowerInvariant() switch{
        "exalted" or "exalted-orb" or "exalted orb" or "ex"=>"Ex",
        "chaos" or "chaos-orb" or "chaos orb"=>"Chaos",
        "divine" or "divine-orb" or "divine orb" or "div"=>"Div",
        "regal" or "regal-orb" or "regal orb"=>"Regal",
        "alchemy" or "orb-of-alchemy" or "orb of alchemy"=>"Alch",
        "vaal" or "vaal-orb" or "vaal orb"=>"Vaal",
        "chance" or "orb-of-chance" or "orb of chance"=>"Chance",
        "annul" or "annulment" or "orb-of-annulment"=>"Annul",
        "mirror" or "mirror-of-kalandra"=>"Mirror",
        "transmute" or "transmutation"=>"Transmute",
        "aug" or "augmentation"=>"Aug",
        "artificers" or "artificers-orb"=>"Artificer",
        _=>null
    };
    static bool Eq(string? a,string? b)=>!string.IsNullOrWhiteSpace(a)&&string.Equals(a.Trim(),b?.Trim(),StringComparison.OrdinalIgnoreCase);
    static string Show(decimal x)=>x.ToString("0.####",Inv);
    static string Band(decimal lo,decimal hi,string currency)=>(lo==hi?Show(lo):Show(lo)+"–"+Show(hi))+" "+currency;
    static string CountLabel(int n)=>n==1?"1 seller":n+" sellers";
    static AskCard Empty(string price,string hint,string info)=>new(new("Price confidence","—",info),new("Asking price",price,hint),"","");
    // A numeric match is always tied to its line, category and sign. Comparing on
    // "lightning" alone, or counting an implicit as an explicit, is unsafe.
    private sealed record Line(string Key, double[] Values, bool Exact, string? Hash){
        internal static Line? Parse(string? raw, string? hash=null){
            if(string.IsNullOrWhiteSpace(raw)||raw.Length>600)return null;
            var text=Spaces.Replace(raw.RemoveSquareBrackets().Trim().ToLowerInvariant()," ");
            text=AddedRange.Replace(text,"adds $1 to $2 ");
            // Lists of defences and multi-line unique rules contain ordinary
            // punctuation. Ambiguous numbers still require manual inspection.
            if(Regex.IsMatch(text,@"\d,\d",RegexOptions.CultureInvariant))return null;
            var numbers=Numbers.Matches(text).Select(x=>double.Parse(x.Value,Inv)).ToArray();
            if(numbers.Any(x=>!double.IsFinite(x)||Math.Abs(x)>10000000))return null;
            return new(Numbers.Replace(text,"#"),numbers,Absolute.IsMatch(text)||numbers.Length>2||
                numbers.Length==2&&!text.StartsWith("adds ",StringComparison.Ordinal),hash);
        }
        internal bool Near(Line other,bool strict,double? min=null,double? max=null){
            if(Key!=other.Key || Values.Length!=other.Values.Length)return false;
            if(Values.Length==0)return true;
            if(Exact||Values.Any(x=>x<=0)||other.Values.Any(x=>x<=0))return Values.SequenceEqual(other.Values);
            double a=Values.Average(),b=other.Values.Average();
            if(min.HasValue&&min>=0&&b+1e-6<min || max.HasValue&&max>=0&&b-1e-6>max)return false;
            // Flat damage rolls: compare the average, with limits on each endpoint.
            if(Values.Length==2&&Values.Zip(other.Values).Any(p=>p.Second<p.First*.50||p.Second>p.First*1.65))return false;
            return b>=a*(strict?.94:.80)&&b<=a*(strict?1.06:1.35);
        }
    }
    private sealed record Needed(Stat Stat,Line Text,Comparison? Cue){
        internal bool Matches(Line other,bool strict){
            if(other.Hash?.StartsWith("explicit.stat_",StringComparison.Ordinal)==true&&
               !Stat.Definitions.Any(d=>d.TradeIds?.Contains(other.Hash)==true))return false;
            return Text.Near(other,strict,Cue?.Minimum,Cue?.Maximum);
        }
    }
    private static Needed[] SelectedLines(Item item,Brief brief,out bool mapped){
        var stats=item.Stats.Where(s=>s.Category==StatCategory.Explicit&&s.Definitions.Count>0&&
            s.Definitions.All(d=>!d.MatchedFuzzily)).ToArray();
        var terms=new List<Needed>();
        mapped=false;
        if(brief.Focus.Length>0){
            foreach(var cue in brief.Focus){
                if(cue.Total!=null)continue; // Independently reconstructed below.
                var choices=stats.Where(s=>s.Definitions.Any(d=>d.TradeIds?.Contains(cue.StatId)==true)).ToArray();
                if(choices.Length!=1||Line.Parse(choices[0].Text) is not {} line||terms.Any(m=>m.Stat==choices[0]))return [];
                terms.Add(new(choices[0],line,cue));
            }
            mapped=true;
        }else{
            foreach(var s in stats)if(Line.Parse(s.Text) is {} line)terms.Add(new(s,line,null));
            mapped=terms.Count==stats.Length&&stats.Length>0&&
                (brief.Basis?.Lines==stats.Length||item.Properties.Rarity==Rarity.Unique);
        }
        if(terms.Select(m=>m.Text.Key).Distinct().Count()!=terms.Count){mapped=false;return [];}
        return terms.ToArray();
    }
    static bool ComparableBase(Item item,ListingBasis basis,ApiItem row){
        var p=item.Properties;
        if(!Eq(basis.Base,string.IsNullOrWhiteSpace(row.BaseType)?row.Type:row.BaseType)||row.Rarity!=p.Rarity||
           !row.Identified||p.Unidentified||row.Corrupted!=p.Corrupted||row.TwiceCorrupted!=p.TwiceCorrupted||
           row.Mirrored!=p.Mirrored||row.Split!=p.Split||row.Fractured!=p.Fractured&&basis.State?.Fractured!=true||row.Sanctified||row.Mutated||
           row.VeiledMods?.Count>0||row.IsRelic||row.StackSize>1)return false;
        if(p.Rarity==Rarity.Unique&&!Eq(row.Name,item.Name))return false;
        if(p.Rarity==Rarity.Normal&&(p.ItemLevel<=0||row.ItemLevel!=p.ItemLevel||row.ExplicitMods?.Count>0||
            (row.Sockets?.Count??0)!=(p.Sockets?.Count??0)||(row.Quality??0)!=p.Quality))return false;
        return true;
    }
    static bool ComparableProperties(Item item,ApiItem row,ListingBasis basis){
        var p=item.Properties;
        if(row.ExplicitMods?.Any(m=>m.Flags?.Mutated==true)==true||
           row.BuiltInSupport!=null||row.EnchantMods?.Count>0||
           item.Stats.Any(s=>s.Category is StatCategory.Enchant or StatCategory.Mutated))return false;
        if(!WardMatches(item,row))return false;
        if((row.Sockets?.Count??0)!=(p.Sockets?.Count??0))return false;
        // A locked charm with different quality can have a different duration.
        // Never treat it as an ordinary quality upgrade in the price sample.
        if(!basis.Catalyst&&(p.Corrupted||p.Quality>20||row.Quality>20)&&(row.Quality??0)!=p.Quality)return false;
        // The same names on an armour piece or weapon are insufficient. Compare the
        // publisher's quality-adjusted totals in the same units on both sides.
        bool Close(double? actual,double? other)=>actual is not >0||other>=actual*.87&&other<=actual*1.25;
        if(!Close(p.TotalDpsWithQuality,row.Extended?.DamagePerSecondAtMax)||
           !Close(p.ArmourWithQuality,row.Extended?.ArmourAtMax)||
           !Close(p.EnergyShieldWithQuality,row.Extended?.EnergyShieldAtMax)||
           !Close(p.EvasionRatingWithQuality,row.Extended?.EvasionAtMax))return false;
        if(p.TotalDpsWithQuality is >0){
            if(p.PhysicalDpsWithQuality>p.TotalDpsWithQuality*.4&&!Close(p.PhysicalDpsWithQuality,row.Extended?.PhysicalDpsAtMax))return false;
            if(p.ElementalDps>p.TotalDpsWithQuality*.4&&!Close(p.ElementalDps,row.Extended?.ElementalDpsAtMax))return false;
        }
        var imps=item.Stats.Where(s=>s.Category==StatCategory.Implicit).ToArray();
        if(imps.Length!=(row.ImplicitMods?.Count??0))return false;
        foreach(var imp in imps){
            if(Line.Parse(imp.Text) is not {} line||row.ImplicitMods!.Count(m=>Line.Parse(m.Description) is {} other&&line.Near(other,p.Rarity is Rarity.Normal or Rarity.Unique))!=1)return false;
        }
        return true;
    }
    private sealed record Offer(string Account,string Unit,decimal Amount,double Score,bool SameState,bool Fresh);

    internal static AskCard? Read(Item item, Brief brief, TradeService service,DateTimeOffset now){
        if(item.Game!=GameType.Poe2||brief.Basis is not {} basis||brief.Metrics.Length!=4||
           item.Properties.Unidentified||!Eq(item.Properties.Rarity.ToString(),basis.Rarity))return null;
        if(service.IsLoading&&service.TradeItems.Count==0)return Empty("Loading…","Sidekick search","Waiting for offers");
        if(service.Rejected!=null)return Empty("Edit filters","See Trade","Filter rejected");
        if(!string.IsNullOrEmpty(service.ResultError))return Empty("Search again","Results incomplete","Search failed");
        if(service.ItemTradeResult==null){
            if(brief.Metrics[3].Value!="Unknown")return null;
            return Empty("Click Search","Choose filters","Needs listings");
        }
        if(service.FacetSearch is not {} search||search.Subject!=item.Id||
           !ReferenceEquals(search.Response,service.ItemTradeResult))
            return Empty("Search again","Item changed","No current sample");
        var rows=service.TradeItems;
        if(rows.Count==0)return Empty("No listings","Broaden the search","No sellers");
        var ids=service.ItemTradeResult.Result?.ToHashSet(StringComparer.Ordinal);
        if(ids==null||ids.Count==0)return Empty("Search again","No matching result","No current sample");
        bool spirit=Spirit.Applies(item);
        if(spirit){
            brief=Spirit.Identify(item,brief);
            if(brief.Caution!=null)return Empty("Check Spirit","Compare manually","Unverified effect");
        }
        var keys=SelectedLines(item,brief,out var mapped);
        var pseudos=brief.Focus.Where(x=>x.Total!=null).ToArray();
        var planned=pseudos.All(c=>search.Pseudos.Count(s=>s.Id==c.StatId&&s.Min==c.Minimum&&s.Max==c.Maximum)==1);
        mapped&=planned&&pseudos.All(c=>c.Total>0&&item.PseudoStats.Count(s=>s.Id==c.StatId&&s.Value==c.Total)==1);
        var keyCount=keys.Length+pseudos.Length;
        var p=item.Properties;
        bool plain=p.Rarity==Rarity.Normal,unique=p.Rarity==Rarity.Unique;
        bool narrow=!plain&&!unique&&brief.Focus.Length>0&&mapped&&
            (search.Pseudos.Length!=pseudos.Length||search.Selected.Any(s=>s.Category is StatCategory.Explicit or StatCategory.Fractured or StatCategory.Crafted or StatCategory.Desecrated&&keys.All(k=>k.Stat!=s)));
        var matches=new List<Offer>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        int noPrice=0,stale=0,candidateCount=0;
        foreach(var result in rows){
            if(result?.Item is not {} row||string.IsNullOrEmpty(result.Id)||!ids.Contains(result.Id)||!seen.Add(result.Id)||
               !ComparableBase(item,basis,row))continue;
            candidateCount++;
            var listing=result.Listing;
            if(listing?.Price is not {Amount:>=.0001m and <=1000000000m} price||decimal.Round(price.Amount,4)!=price.Amount||
               Denomination(price.Currency) is not {} unit||string.IsNullOrWhiteSpace(listing.Account?.Name)){noPrice++;continue;}
            var age=now-listing.Indexed;
            if(listing.Indexed!=default&&(age>AgeLimit||age<TimeSpan.FromMinutes(-5))){stale++;continue;}
            bool close=ComparableProperties(item,row,basis);
            double score=1;
            if(!plain){
                var mods=(row.ExplicitMods??[]).Select(m=>Line.Parse(m.Description,m.Hash)).OfType<Line>().ToArray();
                bool complete=mods.Length==row.ExplicitMods?.Count;
                if(spirit){
                    // The native copy can include the fixed Golden Charm bonus as
                    // an explicit. Accept either layout, never another effect.
                    if(!complete||mods.Length>2||!mapped||keys.Length!=1)continue;
                    mods=mods.Where(m=>m is not { Key:"#% increased rarity of items found", Values:[15] }).ToArray();
                    if(mods.Length!=1||mods[0].Key!=keys[0].Text.Key||
                        mods[0].Values is not [>=10 and <=20]||mods[0].Values[0]%1!=0||
                        mods[0].Hash is {Length:>0} hash&&hash!=brief.Focus[0].StatId)continue;
                }
                close&=mapped&&keyCount>0&&keys.All(k=>mods.Count(m=>k.Matches(m,unique))==1);
                if(unique)close&=keys.Length==mods.Length&&complete;
                if(close&&!unique&&!basis.Jewel)score=Similarity(item,row,keys,pseudos,mods);
            }
            matches.Add(new(listing.Account.Name.Trim(),unit,price.Amount,close?score:0,SameOrigins(item,row),age<=Recent));
        }
        if(matches.Count==0){
            string detail=candidateCount==0?"Check base and state":stale>0?"Listings too old":noPrice>0?"No usable prices":"Check filters";
            return Empty("No match",detail,$"0 of {rows.Count} loaded") with {
                Reason=candidateCount==0?AskReason.Different:stale>0?AskReason.Old:noPrice>0?AskReason.NoPrice:AskReason.Empty };
        }
        // Prefer close matches. If none qualify we can describe the displayed asks,
        // but never promote a broad base search to a recommendation.
        var nearGear=matches.Where(x=>x.Score>=.80).ToArray();
        bool equipmentOnly=nearGear.Length>0&&!nearGear.Any(x=>x.SameState);
        bool closeOnly=nearGear.Length>0&&!equipmentOnly;
        var sample=closeOnly?nearGear.Where(x=>x.SameState).ToArray():equipmentOnly?nearGear:matches.ToArray();
        // Keep one lowest quote per seller per denomination. Pick one market by
        // independent seller count, never by nominal price or an invented FX rate.
        var groups=sample.GroupBy(x=>x.Unit)
            .Select(g=>g.GroupBy(x=>x.Account,StringComparer.OrdinalIgnoreCase)
                .Select(g=>g.OrderBy(x=>x.Amount).ThenByDescending(x=>x.Fresh).First()).OrderBy(x=>x.Amount).ToArray())
            .OrderByDescending(g=>g.Length).ThenBy(g=>g[0].Unit,StringComparer.Ordinal).ToArray();
        var primary=groups[0];
        var offers=primary.OrderByDescending(x=>x.Score).ThenBy(x=>x.Amount).Take(MaxSellers).OrderBy(x=>x.Amount).ToArray();
        int n=offers.Length;
        var currency=offers[0].Unit;
        int all=sample.Select(x=>x.Account).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        bool mixed=groups.Length>1;
        decimal At(int index)=>offers[index].Amount;
        // An observed lower median, never an interpolation between currencies or lots.
        decimal center=At((n-1)/2);
        decimal low=At((n-1)/4),high=At((int)Math.Ceiling(.75*(n-1)));
        int near=offers.Count(x=>x.Amount>=center*.80m&&x.Amount<=center*1.20m);
        int fresh=offers.Count(x=>x.Fresh);
        var percent=(int)Math.Round(100.0*near/n,MidpointRounding.AwayFromZero);
        bool totals=p.TotalDpsWithQuality>0||p.Armour>0||p.EnergyShield>0||p.EvasionRating>0;
        bool evidence=plain||mapped&&(keyCount>=2||unique||totals&&keyCount==1);
        string? reason=brief.Caution!=null?"Check the item copy and rolls before pricing.":basis.Limit;
        if(reason==null&&narrow)reason=$"Extra filters can inflate prices. Use {brief.Focus.Length} Facet {(brief.Focus.Length==1?"stat":"stats")}, then Search.";
        if(reason==null&&equipmentOnly)reason="Similar equipped stats only. Compare the special modifiers separately.";
        if(reason==null&&!closeOnly)reason=unique?"Same name only. Compare the exact rolls.":plain?"Check implicits and sockets.":"Same base only. Check the rolls and item totals.";
        if(reason==null&&!evidence)reason="Too few verified stats. Check these offers manually.";
        if(reason==null&&mixed&&(primary.Length*4<all*3||groups[1].Length==primary.Length))reason="Mixed currencies. Compare each currency separately.";
        var status=reason!=null?AskState.Manual:n<5||fresh<5||fresh*5<n*3?AskState.Few:AskState.Spread;
        if(reason==null&&n<5)reason="Few sellers. Check more offers before choosing a price.";
        if(reason==null&&(fresh<5||fresh*5<n*3))reason="Too few recent asks. Check the listing ages.";
        if(reason==null&&(near*5<n*3||At(n/2)>center*1.20m||
            (n%2==1&&center>At((n-1)/2-1)*1.25m)||high>low*1.65m))
            reason="Asks are spread out. Check the cheapest comparable items.";
        bool suggest=reason==null;
        string spread=Band(low,high,currency);
        string matchLabel=closeOnly?(plain?"Same base":unique?"Similar rolls":$"{keyCount} matched stat{(keyCount==1?"":"s")}"):"Base only";
        string confidence=!closeOnly||basis.Limit!=null||brief.Caution!=null||!evidence||narrow?"Unrated":
            suggest&&!basis.Catalyst&&brief.CatalogueNotice==null&&n>=7&&near*4>=n*3&&fresh*4>=n*3&&!mixed?"Medium":"Low";
        string confidenceHint=confidence switch{
            "Medium"=>CountLabel(n)+" · close rolls",
            "Low" when basis.Catalyst=>"Check quality",
            "Low" when brief.CatalogueNotice!=null=>"Check game data",
            "Low" when n<7=>"Small sample",
            "Low" when mixed=>"Mixed currencies",
            "Low" when fresh*4<n*3=>"Check listing ages",
            "Low"=>"Wide spread",
            _=>narrow?"Extra filters":!closeOnly?"Rolls differ":!evidence?"Check stats":"Manual check"
        };
        string priceLabel=suggest?Show(center)+" "+currency:spread;
        string unitNote=mixed?$" Only {currency} asks counted.":"";
        string support=$"{near}/{n} sellers ({percent}%) within 20% of {Show(center)} {currency}.";
        string note=reason??support+(basis.Catalyst?" Check catalyst quality.":"");
        if(!suggest&&n>=5&&reason?.StartsWith("Asks are spread")==true)
            note=support+" Check the range before listing.";
        string samplePrices=string.Join(", ",offers.Select(o=>Show(o.Amount)))+" "+currency;
        var why=$"Last search · {rows.Count} listings loaded. {CountLabel(n)} in {currency}. "+
            (closeOnly?"Compared the same base, rarity, item state and key rolls. ":"Wider search results only. ")+
            $"Counted {samplePrices}. The lowest ask from each seller counts once, up to {MaxSellers} sellers. "+
            (n>=3?$"The range covers the middle half. {support} ":"")+
            "The percentage measures agreement among asks. It does not predict a sale. "+
            (basis.Catalyst?"Catalyst quality can change rolls, so confidence stays low. ":"")+
            (n<7?"Small samples have limited confidence. ":"")+
            "Other rolls and open crafting slots may change the price.";
        var kind=suggest?AskKind.None:closeOnly&&!narrow?AskKind.Similar:AskKind.Filtered;
        var explain=suggest?AskReason.None:brief.Caution!=null||basis.Limit!=null?AskReason.CheckItem:
            narrow?AskReason.Filters:equipmentOnly?AskReason.Equipment:!closeOnly?AskReason.Properties:!evidence?AskReason.Stats:
            mixed&&(primary.Length*4<all*3||groups[1].Length==primary.Length)?AskReason.Mixed:
            n<5?AskReason.Few:fresh<5||fresh*5<n*3?AskReason.Old:AskReason.Wide;
        return new(new("Price confidence",confidence,confidenceHint,confidence=="Medium"),
            new(suggest?"Suggested ask":closeOnly&&!narrow?"Similar asks":equipmentOnly&&!narrow?"Equipment asks":"Filtered asks",
                priceLabel,suggest?(low==high?matchLabel:spread):CountLabel(n)+" · "+(closeOnly?"check rolls":equipmentOnly?"check modifiers":"base only"),suggest),
            note+unitNote,why,suggest,suggest?AskState.Suggested:status,kind,n,explain);
    }
}
