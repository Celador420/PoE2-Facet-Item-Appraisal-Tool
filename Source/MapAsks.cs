using System.Globalization;
using System.Text.Json.Serialization;

namespace FacetLink;

// A compact comparison target. The two processes never exchange a search,
// listing ID, seller, player text or history for this feature.
public sealed record MapRewards(int Effectiveness,int Monsters,int Items,int Pack,int Drops);
public sealed record MapEffect(string Key,int Value,int Min,int Max);
public sealed record MapTarget(string Base,string Rarity,bool Corrupted,int Remaining,MapRewards? Rewards,MapEffect[] Effects)
{
    internal static MapTarget? Create(MapInput input,MapCopy copy){
        if(copy.Issue!=""||input.Rarity is not ("Rare" or "Magic")||copy.Rolls.Count==0||copy.Restricted)return null;
        bool tablet=input.Kind=="Tablet";
        int left=tablet?copy.Uses??-1:copy.Header.GetValueOrDefault("Revives Available",-1);
        MapRewards? rewards=null;
        if(tablet){
            if(left is <1 or >99)return null;
        }else{
            if(input.Base is not ("Waystone (Tier 15)" or "Waystone (Tier 16)")||left is <0 or >9||!copy.CheckTotals())return null;
            int value(string field)=>copy.Header.GetValueOrDefault(field);
            rewards=new(value(MapCopy.Effectiveness),value(MapCopy.MonsterRarity),value(MapCopy.ItemRarity),
                value(MapCopy.Pack),value(MapCopy.Drops));
        }
        var effects=copy.Rolls.Select(r=>new MapEffect(tablet?r.Mod.Id:r.Mod.Family,r.Value,r.Low,r.High))
            .OrderBy(x=>x.Key,StringComparer.Ordinal).ToArray();
        return new(input.Base,input.Rarity,input.Corrupted,left,rewards,effects);
    }
}

internal enum MapRead { Search, NoMatch, Failed, Unavailable, Loading, Expired, Similar, Wider, Spread, Estimate }
internal sealed record AskBand(string Currency,decimal Low,decimal High,int Sellers)
{
    internal bool Valid=>Currency is "Ex" or "Chaos" or "Div" or "Regal" or "Alch" or "Vaal" or "Chance"
        or "Annul" or "Mirror" or "Transmute" or "Aug" or "Artificer"&&
        Sellers is >=1 and <=2000&&Low>=.0001m&&Low<=High&&High<=1_000_000_000m&&
        decimal.Round(Low,4)==Low&&decimal.Round(High,4)==High&&(Sellers>1||Low==High);
    [JsonIgnore] internal string Text=>Format(Low)+(Low==High?"":"–"+Format(High))+" "+Currency;
    internal static string Format(decimal amount)=>amount.ToString("0.####",CultureInfo.InvariantCulture);
}

// The quick card renders only validated amounts in supported units. A raw ask
// or a range of asks must never be treated as an estimated selling price.
internal sealed record MapQuote(MapRead State,AskBand? Main=null,AskBand? Other=null,decimal? Estimate=null,
    int AgeSeconds=0,bool Current=false,int ExtraUnits=0)
{
    internal const int Lifetime=7200;
    internal bool Valid {
        get{
            if(!Enum.IsDefined(State)||AgeSeconds is <0 or >=Lifetime||ExtraUnits is <0 or >10)return false;
            if(State is not (MapRead.Similar or MapRead.Wider or MapRead.Spread or MapRead.Estimate))
                return Main==null&&Other==null&&Estimate==null&&AgeSeconds==0&&!Current&&ExtraUnits==0;
            if(Main is not {Valid:true}||Other is {Valid:false}||Other?.Currency==Main.Currency||
               Other==null&&ExtraUnits!=0||Other!=null&&Main.Sellers<Other.Sellers)return false;
            return State==MapRead.Estimate
                ?Estimate is decimal p&&decimal.Round(p,4)==p&&Main.Sellers>=5&&p>=Main.Low&&p<=Main.High&&
                    Main.High<=Main.Low*1.5m&&(Other==null||Main.Sellers>Other.Sellers)
                :Estimate==null;
        }
    }
    internal string Title=>State switch{
        MapRead.Search=>"No recent asks",
        MapRead.NoMatch=>"No comparable asks",
        MapRead.Failed=>"Search incomplete",
        MapRead.Unavailable=>"Ask history unavailable",
        MapRead.Loading=>"Checking loaded asks…",
        MapRead.Expired=>"Asks expired",
        MapRead.Estimate=>"Estimated ask",
        MapRead.Wider=>Other==null&&Main?.Sellers==1?"Wider ask":"Wider asks",
        MapRead.Spread=>"Asks vary",
        _=>Other==null&&Main?.Sellers==1?"Similar ask":"Similar asks"
    };
    internal string Detail {
        get{
            if(Main==null)return State switch{
                MapRead.Search or MapRead.Expired=>"Search in Sidekick to compare",
                MapRead.NoMatch=>"Check filters or load more listings",
                MapRead.Failed=>"Try Search again",
                MapRead.Unavailable=>"Check the league and listings",
                _=>""
            };
            string count(int n)=>n==1?"1 seller":n+" sellers";
            string text=Estimate is decimal p?AskBand.Format(p)+" "+Main.Currency:Main.Text;
            text+=" · "+count(Main.Sellers);
            if(Other!=null)text+="  /  "+Other.Text+" · "+count(Other.Sellers);
            if(ExtraUnits>0)text+=" · +"+ExtraUnits+(ExtraUnits==1?" currency":" currencies");
            return text+" · "+(Current&&AgeSeconds<60?"this search":
                AgeSeconds<60?"seen just now":$"seen {AgeSeconds/60}m ago");
        }
    }
    internal string Explain(bool tablet,int loaded){
        string source=Current?$"This search loaded {loaded} "+(loaded==1?"listing.":"listings."):
            "These asks come from manual searches in this league.";
        string basis=tablet?"Same tablet, uses and effects.":"Same tier, modifier count and revives. Rewards and danger can vary.";
        string price=State switch{
            MapRead.Wider=>"Only broader matches were available. Check the rolls. ",
            MapRead.Estimate=>$"At least five sellers agree on {Main?.Text}. ",
            MapRead.Spread=>"Prices vary too much to estimate an ask. ",
            _=>""
        };
        return source+" "+basis+" "+price+"Each seller counts once. Age refers to the oldest observation used. "+
            "Asks may change or expire. History clears after two hours or when Sidekick closes.";
    }
    internal string Line=>Title+(Detail.Length==0?"":(Main==null?"  ·  ":"  ")+Detail);
}
