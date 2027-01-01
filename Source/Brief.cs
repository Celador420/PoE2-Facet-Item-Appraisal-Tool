using FacetLink;
namespace Facet;
internal static partial class Cards
{
    internal const double QuickWidth=628;
    internal static string Statistics(Item i)=>Join(i.Dps,i.Defences,i.Radius!=""?"Radius · "+i.Radius:null,
        i.Aps>0?F(i.Aps)+" APS":null,i.Crit>0?F(i.Crit)+"% crit":null,i.Quality>0?i.Quality+"% quality":null,
        i.Sockets>0?i.Sockets+" sockets":null,i.Requires>0?"Req. level "+i.Requires:null);
    // A data notice can allow a validated advanced copy. A real copy/variant
    // caution remains a hard stop, including when both conditions are present.
    internal static Brief Paired(Result r,string? notice){
        var brief=Summarize(r);
        if(notice==null||r.Item.Family is "Currency" or "Augment" or "Support")return brief;
        if(brief.Gear is {} gear)brief=brief with {Gear=gear with {Guide="Game data changed. Verify ranges before relying on these estimates. "+gear.Guide}};
        var i=r.Item;
        if(!i.Advanced||i.Partial||i.Rarity is not ("Rare" or "Magic")||i.Augmented||
           i.Explicits.Any(m=>m.Header==""||m.Lines.Any(l=>l.OutOfRange))||brief.Focus.Length==0)
            return brief with {Caution=brief.Caution??notice};
        return brief with {CatalogueNotice=notice};
    }
    internal static Brief Summarize(Result r,string? warning=null){
        var stats=Context(r);
        var tone=Accent(r.Verdict) switch{Mint=>"mint",Gold=>"gold",Sky=>"sky",Lilac=>"lilac",_=>"muted"};
        var metrics=Facts(r).Select(m=>new Reading(m.Item1,m.Item2,m.Item3,m.Item4==Mint)).ToArray();
        // Pass numerical gear minimums separately so the paired search need not parse UI text.
        var link=r.Item is {Unidentified:false,Unique:false}&&r.Item.Rarity is "Rare" or "Magic"?Trade.Make(r):null;
        var filters=r.Item.Partial?null:link?.Filters.Take(4).Select(f=>new Comparison(f.Label,f.Threshold,f.Id,f.Min,f.Max)).ToArray();
        if(link!=null&&r.Item.Partial&&!r.Item.Advanced)
            warning??="Some rolls could not be separated. Check the original tooltip and set filters manually.";
        if(r.Item.Augmented&&metrics.Length>0)metrics[0]=metrics[0] with {Hint="Check raw rolls"};
        else if(link!=null&&!r.Item.Advanced&&r.Item.Explicits.Any(m=>m.Clear&&m.Inferred&&m.TierCount>1)&&metrics.Length>0)
            metrics[0]=metrics[0] with {Hint=metrics[0].Hint+" · inferred"};
        var basis=BasisFor(r);
        var rolls=GearComparison.Resolved(r.Item);
        var brief=new Brief(r.Item.Identity,Kind(r.Item),r.Title,r.Reason,tone,stats,metrics,filters??[],warning,link?.Properties.ToArray(),basis,link?.Totals.ToArray(),
            Gear:ReviewInfo(r),Resolved:rolls,Identity:rolls==null?null:GearComparison.Identity(r.Item),
            ExchangeEx:r.Item.Family is "Currency" or "Augment" && !r.Price.Disputed && r.Price.ForgeAt==0 &&
                r.Price.Ex is >0 and <=1_000_000_000 ? (decimal)r.Price.Ex.Value : null,
            Units:Max(1,r.Item.Stack),
            Map:r.Map!=null&&r.Item is {Map:{} copy,Mirrored:false,Sanctified:false,Unmodifiable:false,Fractured:false}
                ?MapTarget.Create(new(r.Item.Base,r.Item.Rarity,r.Item.Corrupted),copy):null,
            Market:r.Item.Family is "Currency" or "Augment"?new ExchangeInfo(Settings.League,r.Price.Hour,
                r.Price.Rates.Select(p=>new ExchangeRate(p.Currency,p.Count,p.Native,p.Ex)).ToArray(),
                r.Price.Disputed,r.Item.Rarity=="Gem",
                r.Price.ForgeAt>0&&r.Price.Ex is double estimate?(decimal)(estimate/Max(1,r.Item.Stack)):null,r.Price.ForgeConflictEx.HasValue):null);
        return basis is {Limit:null}&&r.Item is {Rarity:"Rare",Advanced:true,Jewel:false}
            ?GearComparison.Select(r,brief):brief;
    }
    static GearInfo? ReviewInfo(Result r){
        if(r.Map!=null)return r.Map.Details;
        var i=r.Item;
        if(r.Review is {} g)
            return new(Join(g.Condition,g.Other),EquipmentReview.Explanation(g),g.Groups.Select(x=>x.Info(i.Level)).ToArray(),EquipmentReview.Advice(r));
        if(!i.Unique||i.Unidentified||i.Variant!=null||i.IncompleteUnique||i.Uncertain||i.UniqueInfo==null)return null;
        var rows=i.Mods.Where(x=>x.Source=="unique"&&x.Clear).SelectMany(x=>x.Lines)
            .Where(l=>l.Values.Any(v=>v.Range?.Variable==true)).Select(l=>new RollInfo(l.Display,"Unique roll","",
                RatedGroup.Band([l]),"")).ToArray();
        return rows.Length==0?null:new(i.Corrupted?"Corrupted · locked":i.Locked?"Restricted unique":"Unique rolls","Match the same name, base and effects. A good roll alone cannot establish demand.",rows);
    }
    static ListingBasis? BasisFor(Result a){
        var i=a.Item;
        if(!i.Gear||i.Unidentified||i.MapBase||i.BaseInfo==null||i.Base==""||i.Kind is "Relic" or "Flask"||i.Kind=="Charm"&&!i.Unique)return null;
        var restricted=i.Fractured||i.Locked||i.SpecialBase;
        var supported=i.Advanced&&!i.Jewel&&!i.Mirrored&&!i.Sanctified&&!i.Unmodifiable&&
            (!i.SpecialBase||i.Runeforged)&&i.Rarity is "Rare" or "Unique"&&
            (!i.Fractured||i.Explicits.Any(m=>m.Source=="fractured"))&&
            !i.Original.Contains("Twice Corrupted")&&!i.Original.Contains("Doubly Corrupted")&&!i.Original.Contains("Double Corrupted");
        string? limit=i.Variant!=null||i.Unique&&i.Jewel||i.BaseInfo.Sub=="Radius"?"Match the exact variant manually.":
            restricted&&!supported?"Check this item's special properties and crafting state.":
            i.Partial||i.Unique&&(i.UniqueInfo==null||i.IncompleteUnique)?"Some rolls could not be verified.":null;
        // A catalyst can change shown numbers. Only send the identities of plainly positive
        // lines, never thresholds derived from the augmented tooltip.
        string[] native=[];
        if(limit==null&&i.Augmented&&i.Rarity=="Rare"&&i.Kind is "Ring" or "Amulet"&&a.Fit.Count>=2){
            native=i.Explicits.Where(m=>m.Clear&&m.Source=="explicit"&&m.Lines.Count()==1&&a.Fit.Members.ContainsKey(m))
                .Select(m=>(m,l:m.Lines.First()))
                .Where(x=>x.l.Direction==1&&x.l.TradeSign is null or 1&&!x.l.Conditional&&!x.l.OutOfRange&&
                    x.l.Values.Length is 1 or 2&&x.l.Values.All(v=>v.Value>0)&&Regex.IsMatch(x.l.TradeId,@"^explicit\.stat_\d+$"))
                .OrderByDescending(x=>Trade.IsKey(x.m)).ThenByDescending(x=>a.Fit.Members[x.m])
                .ThenByDescending(x=>x.l.Shape.Contains("all elemental resistances"))
                .ThenByDescending(x=>x.m.Strength??0).Select(x=>x.l.TradeId).Distinct().Take(3).ToArray();
        }
        return new(i.Base,i.Rarity,i.Explicits.Sum(m=>m.Lines.Count()),i.Jewel,i.Augmented,limit,native,
            new(i.Corrupted,i.Fractured,i.Explicits.Any(m=>m.Source=="desecrated"),i.Ward,i.Mods.Any(m=>m.Source=="rune")));
    }
    internal static FrameworkElement QuickBody(Result a,string? warning,AskUpdate? quote=null){
        var metrics=Metrics(a,linkedQuick:true,quote:quote);
        metrics.Margin=M(0,10,0,0);
        var main=Stack(VerdictRow(a,quote:quote),metrics);
        if(a.Map!=null&&warning==null&&quote!=null){
            var asks=quote is {State:AskState.MapAsks,Valid:true,Map:{} read}?read:
                new MapQuote(quote.State==AskState.Waiting?MapRead.Loading:MapRead.Unavailable);
            Txt(asks.Line,13,asks.Estimate!=null?Mint:asks.Main!=null?Sky:Muted,asks.Main!=null,true,M(2,9,0,0)).AddTo(main);
        }
        string stats=Context(a);
        var extra=stats!=""&&stats!=a.Reason?stats:
            a.Price.Reference&&quote?.State is not (AskState.Waiting or AskState.Suggested)?"Name and base reference only · check this roll":
            a.Item.Open("Prefix")!=null?a.Slots:"";
        if(quote is {Kind:not AskKind.None,Valid:true} observed){
            var info=observed.Reason switch{
                AskReason.Properties=>"Same base, different rolls or item totals. Compare before listing.",
                AskReason.Equipment=>"Similar equipped stats only. The special modifiers may change the price.",
                AskReason.Filters=>"Extra stats narrowed this search. Check the full results.",
                AskReason.Mixed=>"Currencies differ. Only the displayed currency is counted.",
                AskReason.Stats=>"Too few matched stats. Check these offers manually.",
                AskReason.Old=>"Too few recent offers. Check listing ages.",
                AskReason.Few=>"Too few sellers for a suggested price.",
                AskReason.Wide=>"Sellers disagree. Check the cheapest similar items.",
                _=>"Check the item details before listing."
            };
            Txt(info,12.5,Gold,false,true,M(2,9,0,0)).AddTo(main);
        }
        if(warning==null&&quote?.State!=AskState.Suggested&&EquipmentReview.Advice(a) is {} fit)
            extra="Watch for underselling · "+fit.Combination+". If matches are scarce, start higher and lower gradually.";
        if(warning!=null)extra=a.Map!=null?Join(extra,warning):warning;
        if(!string.IsNullOrEmpty(extra))Txt(extra,12.5,warning==null?Muted:Gold,false,true,M(2,10,0,0)).AddTo(main);
        var b=Box(main,Bg,0,M(13,1,13,13),null,Stroke);
        b.Width=QuickWidth;b.CornerRadius=new(0,0,12,12);b.BorderThickness=new(1,0,1,1);
        return b;
    }
    internal static string Context(Result r){
        if(r.Map!=null)return r.Map.Context;
        var i=r.Item;
        string facts=Statistics(i);
        if(i.Variant is {} v)return Join(facts,v.Review?"Verify the original effects before pricing.":v.Kind switch{
            "prism"=>v.Keys.Count==1&&v.Keys[0].Exact>1?"Few results? Check the same skill one level lower separately.":"A different skill can change the price completely.",
            "timeless"=>"Test the same socket. A higher seed does not mean a better roll.",
            "radius"=>"Check which passives you can reach from your planned socket.",
            "notables"=>"Check whether a single build benefits from both passives.",
            "flesh" or "ring"=>"For the same effect, a smaller penalty is better.",
            "heart"=>"Compare all revealed effects together before setting a price.",
            "dark"=>"Small and notable passives grant different bonuses. Check both.",
            "voices"=>"Keep other socket counts out of your price comparison.",
            "adorn"=>"Count the corrupted magic jewels you can use with it.",
            _=>v.Definition.Goal
        });
        if(i.Kind=="Relic"&&i.Reference!=null&&!i.Unidentified)
            return Join(ReferenceBook.Shape(i),i.Open("Prefix")!=null?r.Slots:null);
        return Join(facts,r.ReferenceHint!=""&&r.ReferenceHint!=r.Reason?r.ReferenceHint:null);
    }
    internal static Border QuickBar(Result a,bool pinned,Action toggle,Action close,Action drag,bool example=false){
        var name=Txt(a.Item.Identity,20,RarityColor(a.Item),true);
        var info=Txt(Kind(a.Item),12.5,Muted,false,false,M(0,2));
        var dots=new System.Windows.Controls.Primitives.UniformGrid{Rows=3,Columns=2,Width=11,Height=19,
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
        for(int i=0;i<6;i++)Dot(Dim,3,M(1,1,1,1)).AddTo(dots);
        var left=Box(Cols((23,dots),(-1,Stack(name,info))),Bg,0,M(13,6,10,6));
        left.Cursor=Cursors.SizeAll;left.ToolTip="Drag to move this card";
        left.PreviewMouseLeftButtonDown+=(_,e)=>{e.Handled=true;drag();};
        var pin=Btn(pinned?"Pinned":"Pin",toggle,pinned?Pine:Raised,pinned?Mint:Ink,pinned?"\uE77A":"\uE718",M(0,0,7),
            pinned?"Resume automatic dismissal":"Hold this card until another check or ×");
        pin.Focusable=false;
        var x=Btn("",close,Rail,Muted,"\uE711",M(0,0,12),"Dismiss the card");
        x.Focusable=false;
        var brand=Row(Gem(19),Spacer(6),Small(example?"Preview":Release.App,Mint));
        brand.Margin=M(0,0,16);brand.VerticalAlignment=VerticalAlignment.Center;
        var b=Box(Cols((-1,left),(0,brand),(0,pin),(0,x)),Bg,0,M(0,2,0,1),null,Stroke);
        b.CornerRadius=new(12,12,0,0);b.BorderThickness=new(1,1,1,0);
        b.Width=QuickWidth;b.Height=65;b.ClipToBounds=true;
        return b;
    }
}
