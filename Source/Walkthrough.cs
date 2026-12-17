namespace Facet;
internal sealed partial class Desk
{
    // Use the ordinary engine and real layouts. Practice prices never enter history or market data.
    internal void Walk(int step, bool showMath=false){
        selected=null;view=null;inspecting=false;lastError=null;RefreshStatus();RenderHistory();
        var analyst=new Analyst(catalogue,offline);
        var bow=analyst.Read(samples["bow-jewel"]);
        var other=analyst.Read(samples["split-jewel"]);
        var body=Stack();
        TextBlock Text(string text,string color=Muted)=>Txt(text,15,color,false,true,M(0,4,0,13));
        Border Tip(string heading,string text,string tone=Mint){
            return Box(Stack(Txt(heading,15,tone,true,true),Txt(text,14,Ink,false,true,M(0,5))),Tint(tone),10,M(16,12,16,14),M(0,5,0,7));
        }
        var top=Cols((-1,Small($"Practice   /   {step+1} of 3     •     Offline",Mint)),(0,Btn("Close example",Home,Rail,Muted,"\uE711")));
        var title=Txt(step switch{0=>"A rare Emerald just dropped",1=>"Both rolled perfectly. Which would you keep?",_=>"What could it sell for?"},26,Ink,true,true,M(0,8,0,5));
        switch(step){
            case 0:
                Text(prefs.Overlay?"Hover the jewel in PoE 2 and use "+prefs.Gesture+". Here is the short version of the result.":"Copy the jewel in PoE 2, then press Ctrl + V in Facet. This is the short version of the result.").AddTo(body);
                var card=Cards.Toast(bow,true);
                card.HorizontalAlignment=HorizontalAlignment.Center;
                Box(card,Card,13,M(12,13,12,13),M(0,0,0,8)).AddTo(body);
                Tip("Keep it for a price check.","Stash the item in game. On a real check, Facet also puts a copy in Review automatically.").AddTo(body);
                Text("Unknown means we have no reliable price yet. Price confidence applies only to the currency estimate.").AddTo(body);
                break;
            case 1:
                Text("Each Emerald has four maximum rolls. Look at how many help one character.").AddTo(body);
                Border Compare(Result a){
                    var tone=Accent(a.Verdict);
                    var p=Stack(Cols((-1,Txt(a.Item.Name,18,Ink,true)),(0,Pill(a.Quality,Muted))),
                        Txt(a.Fit.Detail,14,tone,true,true,M(0,4,0,11)));
                    foreach(var mod in a.Item.Explicits){
                        bool same=a.Fit.Members.ContainsKey(mod);
                        var l=mod.Lines.First();
                        var icon=Symbol(same?"\uE73E":"\uE738",13,same?Mint:Dim);
                        var row=Cols((23,icon),(-1,Txt(l.Display,13.6,same?Ink:Muted,false,true)));
                        row.MinHeight=40;row.AddTo(p);
                    }
                    Line(M(0,7,0,10)).AddTo(p);
                    Txt(a.Title+"   ·   "+a.Synergy,14,tone,true,true).AddTo(p);
                    return Box(p,Card,10,M(16,14,16,15));
                }
                Cols((-1,Compare(bow)),(11,Spacer(11)),(-1,Compare(other))).WithMargin(M(0,0,0,10)).AddTo(body);
                Tip("Check Gale Eye first.","A crit bow build can use all four rolls. Gale Shard splits its bonuses between bows, companions and crossbow reloads. A specialist may still want it.").AddTo(body);
                break;
            default:
                var search=Trade.Make(bow)!;
                Text("For a real copy, open Review, select your jewel and click "+search.Caption+". Check the actual rolls, then compare prices from different sellers.").AddTo(body);
                var p=Stack(Small("Search preview   /   Rare Emerald",Sky,M(0,0,0,5)));
                foreach(var f in search.Filters){
                    var req=f.Min is double min?"Min "+F(min):f.Max is double max?"Max "+F(max):"Any roll";
                    Cols((-1,Txt(f.Label,14,Ink,false,true)),(0,Txt(req,13,Sky,true))).WithMargin(M(0,3,0,2)).AddTo(p);
                }
                Box(p,Card,10,M(16,13,16,14),M(0,0,0,6)).AddTo(body);
                Tip("No close matches? Keep the jewel unpriced.","Relax one filter at a time to see what buyers can choose instead. A cheaper three-stat jewel tells you little about a perfect four-stat one.",Gold).AddTo(body);
                if(!showMath){
                    Text("If you do find at least five close matches, Search & price → Add comparisons checks their rolls and asks.").AddTo(body);
                    var show=Btn("Try fictional prices",()=>Walk(2,true),Raised,Ink,"\uE9D9");
                    show.HorizontalAlignment=HorizontalAlignment.Left;show.AddTo(body);
                }else{
                    double[] values=[1,18,19,20,20,22];
                    var quote=Manual.Evaluate(values.Select((v,k)=>new Manual.Entry("practice"+k,v)));
                    var demo=Stack(Small("Fictional asks   /   Six different sellers",Lilac),
                        Txt("1     18     19     20     20     22   Ex",17,Ink,true,false,M(0,5,0,4)),
                        Txt(quote.Value+"   ·   "+quote.Confidence+" price confidence",15,Lilac,true),
                        Txt("The 1 Ex offer is far below the others. The middle half of the five remaining asks gives this practice range. No sale has been confirmed.",14,Ink,false,true,M(0,4)));
                    Box(demo,Plum,10,M(16,12,16,13),M(0,6,0,4)).AddTo(body);
                }
                break;
        }
        var actions=Row();
        if(step>0)Btn("Back",()=>Walk(step-1),Raised,Ink,"\uE72B",M(0,0,8)).AddTo(actions);
        if(step<2)Btn(step==0?"Compare the rolls":"Check the price",()=>Walk(step+1),Mint,Deep,"\uE72A").AddTo(actions);
        else Btn("Finish",Home,Mint,Deep,"\uE73E").AddTo(actions);
        var bottom=Cols((-1,Txt("Examples stay out of your item history.",12.5,Muted,false,true,M(0,0,8))),(0,actions));
        center.Content=Box(Rows((0,Stack(top,title)),(-1,Scroll(body)),(0,Line(M(0,9,0,12))),(0,bottom)),Bg,0,M(23,18,22,17));
    }
}
