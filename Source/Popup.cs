using FacetLink;
using System.Windows.Threading;
using System.Runtime.InteropServices;
namespace Facet;
internal sealed class Preferences
{
    public bool Overlay{get;set;}=true;
    public bool Pinned{get;set;}
    public bool CardPinned{get;set;}
    public double? CardX{get;set;}
    public double? CardY{get;set;}
    [JsonIgnore] public bool Moved=>CardX is >=0 and <=1&&CardY is >=0 and <=1;
    public bool CardsEnabled{get;set;}=true;
    public CopyMode Mode{get;set;}=CopyMode.OnCopy;
    public Chord ConfirmKey{get;set;}=Chord.Default;
    [JsonIgnore] public string Gesture=>!Overlay?"Ctrl + V":Mode switch{
        CopyMode.Advanced=>"Ctrl + Alt + C",CopyMode.Confirm=>"Ctrl + C → "+ConfirmKey.Label,_=>"Ctrl + C"
    };
    [JsonIgnore] public string Hint=>!Overlay?"Copy an item in PoE 2, then paste in Facet. There are no game shortcut checks.":Mode switch{
        CopyMode.Confirm=>"Copy an item, then press "+ConfirmKey.Label+" within 10 seconds. Choose a shortcut unused by the game.",
        CopyMode.Advanced=>"Only Ctrl + Alt + C triggers a check. Advanced copy includes more tier and modifier details.",
        _=>"Ctrl + C checks a normal copy. Ctrl + Alt + C still works for extra tier and hybrid details."
    };
    public bool Market{get;set;}=true;
    public bool CheckOnStart{get;set;}=true;
    public int Position{get;set;}=0;
    public int Seconds{get;set;}=6;
    public bool FocusOnly{get;set;}
    public bool HighlightsOnly{get;set;}
    public bool Show(Result a)=>Overlay&&CardsEnabled&&(HighlightsOnly?a.Verdict is Verdict.Investigate or Verdict.Base:!FocusOnly||a.Noteworthy||a.Verdict==Verdict.Identify);
    internal static Preferences Decode(string json){
        var p=JsonSerializer.Deserialize<Preferences>(json)??new();
        if(!p.ConfirmKey.Valid)p.ConfirmKey=Chord.Default;
        if(!Enum.IsDefined(p.Mode))p.Mode=CopyMode.OnCopy;
        if(p.Seconds is not (0 or 4 or 6 or 10))p.Seconds=6;
        if(p.Position is <0 or >3)p.Position=0;
        if(!p.Moved)p.CardX=p.CardY=null;
        return p;
    }
    public static Preferences Load(){
        try{
            return Decode(File.ReadAllText(Path.Combine(Settings.Local,"settings.json")));
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){}
        return new();
    }
    public void Save()=>Settings.AtomicWrite(Path.Combine(Settings.Local,"settings.json"),JsonSerializer.Serialize(this));
}
internal static partial class Cards
{
    public static UIElement VerdictRow(Result a,bool compact=false,AskUpdate? quote=null){
        var color=Accent(a.Verdict);
        var caption=quote is {State:AskState.Suggested,Valid:true}&&a.Title=="Keep for a price check"?"Comparable listings found":a.Title;
        var title=Txt(caption,compact?14:15,color,true);
        var reason=Txt(a.Reason,compact?13:14,Ink,false,true,M(0,compact?3:4));
        if(compact)reason.MaxHeight=58;
        var text=Stack(title,reason);
        var icon=Symbol(a.Verdict switch{Verdict.Investigate=>"\uE721",Verdict.Base=>"\uE943",Verdict.Review or Verdict.Identify=>"\uE946",_=>"\uE73E"},compact?15:18,color);
        icon.VerticalAlignment=VerticalAlignment.Top;icon.Margin=M(0,4);
        return Box(Cols((compact?24:31,icon),(-1,text)),Tint(color),8,compact?M(12,9,12,10):M(16,12,16,14));
    }
    private static (string,string,string,string)[] Facts(Result a,bool compact=false){
        if(a.Map is {} map)return map.Fields.Select(f=>(f.Label,f.Value,f.Hint,f.Strong?Mint:
            f.Label=="Watch for"||f is {Label:"Revives",Value:"None"}||f.Value=="Unverified"?Gold:Ink)).ToArray();
        var price=a.Price;
        string quality=a.Quality,synergy=a.Synergy;
        var metrics=new[]{
            (a.Item.Family is "Currency" or "Augment"?"Unit price":"Roll quality",a.Item.Family is "Currency" or "Augment"&&price.Ex.HasValue?price.Unit??Quote.Amount(price.Ex.Value/a.Item.Stack)+" Ex":quality,a.Item.Family is "Currency" or "Augment"?a.Item.Socketable?.Type??"Fixed properties":a.RollHint,a.Top>0||a.Maxed>0&&quality!="Lower tiers"&&quality!="Low rolls"||quality.StartsWith("Best at iLvl")?Mint:Ink),
            ("Synergy",synergy,a.SynergyHint,a.HighlightPair||!a.Item.Partial&&a.Fit.Count>=3&&a.Fit.Label!="Split"?Mint:a.Fit.Label=="Split"?Gold:Ink),
            (compact?"Price conf.":"Price confidence",price.Confidence,price.Confidence=="None"?price.Disputed?"Rates disagree":a.Item.Unidentified?"Unidentified":a.Item.Gear&&!a.Item.Unique?"Needs listings":price.Lines.Count>0?"Insufficient data":"No recent match":price.Reference?"Listings only":price.Basis=="Manual prices"?"Your matches":"Hourly trades",price.Confidence=="Low"?Gold:Muted),
            (price.Reference?"Value · ref":"Value",price.Value,price.Reference?"Name + base only":price.Ex==null?a.Item.Family is "Currency" or "Augment"?"Check exchange":"Check listings":price.Basis,price.Ex==null?Muted:Ink)
        };
        if(price.ForgeAt>0){
            metrics[0]=("Unit estimate",price.Unit!,"poe.ninja",Ink);
            metrics[1]=("Stack",a.Item.Stack.ToString("N0",Inv),"Forgemarks",Ink);
            metrics[2]=("Price confidence","Low","Reference only",Gold);
            metrics[3]=("Stack estimate",price.Value,"Before gold",Ink);
        }else if(price.ForgeConflictEx is {} forge&&price.Rates.FirstOrDefault() is {} scout){
            metrics[0]=("poe.ninja",Quote.Amount(forge)+" Ex","Estimate each",Gold);
            metrics[1]=("PoE2Scout",Quote.Amount(scout.Ex)+" Ex","Hourly average",Gold);
            metrics[3]=("Per unit","Check orders","Before gold",Gold);
        }else if(price.Disputed&&price.Rates.Length>=2){
            for(int k=0;k<2;k++){
                var row=price.Rates[k];
                metrics[k]=(row.Currency+" market",Quote.Amount(row.Ex)+" Ex",$"{row.Count:N0} traded",Gold);
            }
            metrics[3]=("Per unit","Check orders","Before gold",Gold);
        }else if(a.Item.Family=="Currency"){
            metrics[1]=price.Rates.FirstOrDefault() is {} row?("Units traded",row.Count.ToString("N0",Inv),"Hourly volume",Muted):
                ("Market",a.Item.Rarity=="Gem"?"Lineage":"Currency","Check orders",Muted);
        }
        if(a.Review is {} review){
            metrics[0]=("Core rolls",review.Quality,"60%+ of max",review.Strong>=2?Mint:Ink);
            metrics[1]=("Synergy",review.Use,review.Hint,review.Strong>=2?Mint:Ink);
        }
        return metrics;
    }
    public static FrameworkElement Metrics(Result a,bool compact=false,bool linkedQuick=false,AskUpdate? quote=null){
        var price=a.Price;
        var readings=Facts(a,compact);
        if(a.Map!=null)linkedQuick=false; // Never replace a hazard or revives with pricing.
        if(linkedQuick&&quote is {State:AskState.Suggested,Valid:true} ask){
            readings[2]=("Price confidence",ask.Grade,"Similar listings",ask.Grade=="Medium"?Mint:Gold);
            readings[3]=("Suggested ask",ask.Amount,"Asking prices",Mint);
        }else if(linkedQuick&&quote is {Kind:not AskKind.None,Valid:true} shown){
            string why=shown.Reason switch{
                AskReason.Filters=>"Extra filters",AskReason.Properties=>"Rolls differ",AskReason.Stats=>"Check stats",
                AskReason.Few=>"Few sellers",AskReason.Old=>"Older listings",AskReason.Mixed=>"Mixed currencies",
                AskReason.Wide=>"Prices vary",AskReason.Equipment=>"Special mods",_=>"Check the item"
            };
            bool similar=shown.Kind==AskKind.Similar;
            readings[2]=("Price confidence",similar&&shown.Reason is AskReason.Few or AskReason.Wide or AskReason.Old?"Low":"Unrated",why,Gold);
            readings[3]=(similar?"Similar asks":shown.Reason==AskReason.Equipment?"Equipment asks":"Filtered asks",shown.Amount,shown.Sellers==1?"1 seller only":shown.Sellers+" sellers",Sky);
        }else if(linkedQuick&&quote?.State==AskState.Waiting){
            readings[2]=("Price confidence","—","Waiting for offers",Muted);
            readings[3]=("Suggested ask","Checking…","Sidekick search",Sky);
        }else if(linkedQuick&&a.Item.Gear&&!a.Item.Unidentified&&!a.Item.MapBase){
            var reason=quote?.State switch{
                AskState.Few=>"Too few sellers",AskState.Spread=>"Prices vary",
                AskState.NoMatches=>"No listings",AskState.Failed=>"Search failed",
                AskState.TimedOut=>"Timed out",AskState.Busy=>"Search busy",
                AskState.Manual=>quote.Reason switch{
                    AskReason.Different=>"Base differs",AskReason.Old=>"Outdated",AskReason.NoPrice=>"No usable ask",
                    AskReason.Stats=>"Stats differ",AskReason.CheckItem=>"Check copy",_=>"Check filters"},
                AskState.Insufficient=>"One stat only",_=>"Manual check"
            };
            if(price.Ex==null){
                readings[2]=("Price confidence","—","No reliable ask",Muted);
                readings[3]=("Listings",reason,"See full search",Gold);
            }else if(quote!=null&&price.Reference)
                readings[3]=("Base reference",price.Value,reason,Gold);
        }
        var cols=readings.Select((m,k)=>{
            var t=Txt(m.Item2,compact?15:18,m.Item4,true);
            var view=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,Child=t,Height=compact?22:27};
            var label=Txt(m.Item1,compact?11.8:12.5,Muted,true);
            var stack=Stack(label,view);
            if(!compact){
                var hint=Txt(m.Item3,12,Dim,false,false,M(0,3));
                hint.ToolTip=m.Item3;stack.Children.Add(hint);
            }
            var b=Box(stack,compact?Rail:Card,8,compact?M(8,7,8,8):M(13,11,11,12),M(0,0,k==3?0:compact?5:9));
            b.ToolTip=k switch{0 when a.Review!=null=>EquipmentReview.Explanation(a.Review),0=>"Affix tier and the roll inside its range. Fixed values are separate.",1=>"How many modifiers help a single supported build.",2=>"Confidence in price evidence only. This is not a probability of sale.",_=>price.Evidence};
            return(k==3?-1.14:-1d,(UIElement)b);
        }).ToArray();
        return Cols(cols);
    }
    public static string Kind(Item i)=>Join(i.Name!=""?i.Base:i.Kind==i.Base?null:i.Kind,i.Rarity,i.Level>0?"iLvl "+i.Level:null,i.Flags);
    public static FrameworkElement Toast(Result a,bool sample=false,string? warning=null){
        var i=a.Item;
        var name=Txt(i.Identity,18,RarityColor(i),true);
        var head=Cols((35,Gem(27)),(-1,Stack(name,Txt(Kind(i),12.5,Muted))),(0,Small(sample?"Sample":"Facet",Dim)));
        var metrics=Metrics(a,true);metrics.Margin=M(0,12,0,9);
        string info=a.Price.ForgeAt>0?"poe.ninja estimate · check live orders":a.Price.Reference?"General asking price only · check this roll":a.Fit.Count>1?Join(a.Fit.Detail,a.RollHint):a.Price.Ex!=null?Join(a.Price.Basis,a.Item.Family is "Currency" or "Augment"?"Hourly history":null):i.Unidentified?"Details in Facet":Join(a.RollHint,a.SynergyHint);
        var bottom=Txt(warning??info,12,warning!=null?Gold:Muted,false,false,M(2,9));
        var b=Box(Stack(head,metrics,VerdictRow(a,true),bottom),Bg,12,M(14,12,14,12),null,Stroke);
        b.Width=482;return b;
    }
    public static FrameworkElement ErrorToast(string text){
        var b=Box(Cols((42,Gem(28)),(-1,Stack(Txt("No new item",15,Gold,true),Txt(text,13,Ink,false,true,M(0,3))))),Bg,12,M(15,13,17,14),null,Stroke);
        b.Width=427;return b;
    }
}
