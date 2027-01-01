using System.Diagnostics;
namespace Facet;
internal sealed partial class Desk
{
    internal void SwitchTab(int target){tab=target;if(selected!=null){view=For(selected);ShowItem();}}
    ScrollViewer? detailScroll;
    void ShowItem(){
        if(view is not {} a||selected is not {} e)return;
        var i=a.Item;
        var col=RarityColor(i);
        var h=Stack(Txt(i.Identity,25,col,true),Txt(Cards.Kind(i),13.5,Muted,false,true,M(0,3)));
        var actions=Row();
        var search=Trade.Make(a,choice:e.Search);
        if(e.Sample)Pill("Example · offline",Lilac).AddTo(actions);
        else {
            var star=Saved(e);
            Btn(star?"Saved":"Save",ToggleSaved,star?Honey:Raised,star?Gold:Ink,star?"\uE735":"\uE734",null,star?"Remove from Saved · Ctrl + S":"Save a copy locally · Ctrl + S").AddTo(actions);
            if(search!=null)Btn(search.Caption,()=>OpenTrade(search),Pine,Mint,"\uE8A7",M(8),"Open the official trade site. Adjust filters in Search & price.\n"+string.Join("\n",search.Filters.Select(f=>f.Label+" · "+f.Threshold).Concat(search.Properties))).AddTo(actions);
        }
        var heading=Cols((-1,h),(10,Spacer(10)),(0,actions));
        var common=Stack(heading,new Border{Height=15},Cards.VerdictRow(a),new Border{Height=13},Cards.Metrics(a));
        string stats=Cards.Statistics(i);
        if(stats!="")Txt(stats,13,Muted,false,true,M(1,13,1,1)).AddTo(common);
        var nav=Row();
        var labels=i.Gear?new[]{"Modifiers",i.Variant!=null?"Variant guide":i.MapBase?"Base levels":"Crafting","Search & price","Item text"}:new[]{"Effects","","Price evidence","Item text"};
        for(int k=0;k<labels.Length;k++){
            if(labels[k]=="")continue;
            int dest=k;
            var button=Btn(labels[k],()=>SwitchTab(dest),tab==k?Raised:Bg,tab==k?Ink:Muted,null,M(0,0,4));
            if(k==tab)button.BorderBrush=Paint(Stroke);
            button.AddTo(nav);
        }
        nav.Margin=M(0,15,0,10);nav.AddTo(common);Line().AddTo(common);
        var pane=tab switch{1=>CraftPanel(a),2=>PricesPanel(a),3=>RawPanel(i),_=>ModsPanel(a,search)};
        pane.Margin=M(0,13,5,20);
        detailScroll=Scroll(compactDetails?Stack(common,pane):pane);
        center.Content=compactDetails?Box(detailScroll,Bg,0,M(18,13,12)):
            Box(Rows((0,common),(-1,detailScroll)),Bg,0,M(23,18,18));
    }
    void OpenTrade(TradeLink link){
        if(preview||selected?.Sample==true||!link.Url.StartsWith(Trade.Prefix,StringComparison.Ordinal))return;
        try{Process.Start(new ProcessStartInfo(link.Url){UseShellExecute=true});}
        catch{Error("Windows could not open your default browser.");}
    }
    static string RangeText(StatLine l){
        var texts=l.Values.Select(v=>{
            if(v.Range is not {Variable:true} r)return "";
            var q=v.Goodness(l.Direction);
            return F(v.Value)+" of "+F(r.Lo)+"–"+F(r.Hi)+(q.HasValue?"  ·  "+(q==1?"Max":q==0?"Min":Pct(q.Value)):"");
        }).Where(x=>x!="").ToArray();
        return string.Join("    /    ",texts);
    }
    static Border ModCard(Affix m,Result a,TradeLink? link){
        var tone=m.Conflict||m.Unknown?Gold:m.Source switch{"fractured"=>Gold,"rune"=>Sky,"desecrated"=>Lilac,_=>m.Side=="Prefix"?Mint:m.Side=="Suffix"?Sky:Muted};
        var type=m.EffectiveTier!=null&&(!a.Item.Jewel||m.TierCount!=1)||m.Rank!=null?m.TLabel:m.Side!=""?m.Side:m.Source=="unique"?"Unique":Inv.TextInfo.ToTitleCase(m.Source);
        var text=Stack();
        var header=Stack();
        var t=Txt(type,13.2,tone,true);t.TextAlignment=TextAlignment.Center;
        var badge=Box(new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Height=20,Child=t},Tint(tone),6,M(5,2,5,3));
        badge.AddTo(header);
        if(m.Side!=""&&type!=m.Side)Txt(m.Side,11.8,Muted,false,false,M(0,3)).WithCenter().AddTo(header);
        string sub=Join(m.Name,m.Source=="explicit"||type.Is(m.Source)?null:Inv.TextInfo.ToTitleCase(m.Source),
            m.Def!=null&&m.Def.Level>1&&m.Def.Kind!="Special"?"iLvl "+m.Def.Level:null,m.BestAllowed is >1&&m.EffectiveTier!=null?"Best here T"+m.BestAllowed:null);
        foreach(var l in m.Lines){
            var val=Txt(l.Shown,14.2,Ink,true,true);
            val.ToolTip=l.Raw;
            var range=RangeText(l);
            if(!string.IsNullOrEmpty(range)){
                var values=Txt(range.Replace("    /    ","\n"),12.6,l.OutOfRange?Coral:Muted,false,true,M(10,0));
                values.MaxWidth=190;values.TextAlignment=TextAlignment.Right;
                Cols((-1,val),(0,values)).AddTo(text);
            }else val.AddTo(text);
        }
        bool helps=a.Fit.Members.ContainsKey(m)&&m.Clear&&(!a.HighlightPair||a.Pair!.Contains(m));
        string? scope=null;
        if(m.Explicit&&m.Clear&&link!=null&&m.Lines.Any(l=>l.TradeId!="")&&a.Item.Rarity is "Rare" or "Magic")
            scope=link.Includes(m)?"In search":link.Properties.Count>0?"No separate filter":"Left out of search";
        var group=a.Review?.Groups.FirstOrDefault(x=>x.Affix==m);
        string meta=Join(a.Pair?.Contains(m)==true?"Key stat":null,sub,group!=null?Join(group.Role,group.Strength):
            helps?a.HighlightPair?a.Pair!.Use:a.Fit.Name:null,scope,m.Issue);
        if(meta!="")Txt(meta,12,m.Issue!=""?Gold:a.Pair?.Contains(m)==true||helps?Mint:Dim,false,true,M(0,2)).AddTo(text);
        var card=Box(Cols((71,header),(15,Spacer(15)),(-1,text)),Card,8,M(12,9,13,10),M(0,0,0,6));
        card.ToolTip=m.Header==""?"Plain copy · ranges can be inferred from the catalogue.":m.Header;
        return card;
    }
    static void AddLine(Panel p,string s,string color=Muted){
        Txt(s,13.5,color,false,true,M(0,1,0,8)).AddTo(p);
    }
    static void Messages(Panel p,IEnumerable<string> lines,string tone=Gold){
        var ss=lines.Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct().ToList();
        if(ss.Count==0)return;
        Box(Txt(string.Join("\n",ss),13,tone,false,true),Tint(tone),8,M(13,10,13,11),M(0,1,0,10)).AddTo(p);
    }
    StackPanel ModsPanel(Result a,TradeLink? link){
        var i=a.Item;
        var p=Stack();
        if(i.Explicits.Any()){
            UIElement edit=link!=null&&i.Rarity is "Rare" or "Magic"&&Trade.Choices(a).Count>0?ButtonOf(Txt("Edit search  →",12.5,Sky,true),()=>SwitchTab(2),Bg,M(5,2,5,3),null,"Choose the stats and minimum rolls for this comparison"):Txt(i.Jewel?"Roll inside range":"T1 is highest  ·  * inferred",12,Dim);
            Cols((-1,Small($"{i.Explicits.Count()} affix{(i.Explicits.Count()==1?"":"es")}   /   "+a.Slots,Muted)),(0,edit)).WithMargin(M(0,1,0,10)).AddTo(p);
        }
        if(i.Unidentified||i.Partial||i.Locked)Messages(p,i.Warnings);
        if(i.Variant is {} v)JewelInfo(p,v);
        else if(i.Unique&&a.Notes.Count>0)Messages(p,a.Notes,Sky);
        if(a.Map is {} map){
            AddLine(p,map.Details.Guide);
            if(map.Context!="")AddLine(p,map.Context,Sky);
            foreach(var r in map.Details.Rolls){
                AddLine(p,r.Text,Ink);
                AddLine(p,Join(r.Tier,r.Strength,r.Band),r.Role=="Core"?Mint:Sky);
            }
        }else if(i.MapBase&&!i.Unidentified)AddLine(p,"Open Base levels to see the ordinary modifier pool. Item text contains the actual map effects.");
        if(i.Rarity=="Normal")Messages(p,a.Notes,Lilac);
        if(i.Family=="Currency"&&i.Effects.Count==0)AddLine(p,"For currency, use Price evidence to see completed trades, volume and the reference for this stack.");
        foreach(var m in i.Mods.OrderBy(m=>m.Explicit||m.Source=="unique"?0:m.Source=="implicit"?1:2).ThenBy(m=>a.Pair?.Contains(m)==true?0:1))ModCard(m,a,link).AddTo(p);
        if(a.Indexed.Length>0)PairInfo(p,a);
        if(i.Mods.Count==0&&!i.Unidentified&&i.Gear&&i.Rarity=="Normal"&&!i.MapBase&&a.Levels.Length>0){
            AddLine(p,"No rolled affixes on this base. Open Crafting to see the item-level thresholds.");
        }
        if(i.Socketable is {} aug){
            Small(Join(aug.Type,aug.Limit==""?null:"Limit "+aug.Limit),Sky,M(0,0,0,8)).AddTo(p);
            foreach(string effect in i.Effects)Box(Txt(effect,14,Ink,false,true),Card,7,M(13,10,13,11),M(0,0,0,7)).AddTo(p);
            if(aug.Bonded.Length>0){
                Small("Bonded effects",Lilac,M(0,8,0,6)).AddTo(p);
                AddLine(p,"Only count these lines if your build enables bonded bonuses for the relevant socket.",Muted);
                foreach(string s in aug.Bonded)AddLine(p,s);
            }
        }else if(!i.Unique&&i.Rarity!="Normal")foreach(string s in a.Notes.Where(s=>!a.Indexed.Any(m=>m.Rule.Why==s)))AddLine(p,s);
        if(i.Effects.Count>0&&i.Family!="Augment")foreach(string s in i.Effects)AddLine(p,s);
        if(!i.Unidentified&&!i.Partial&&!i.Locked)Messages(p,i.Warnings);
        if(i.Explicits.Any())AddLine(p,"Each card is one modifier. Percentages show the roll inside its range."+(i.Jewel?"":" T1 is highest. An asterisk marks an inferred tier."),Dim);
        return p;
    }
    static StackPanel CraftPanel(Result a){
        var i=a.Item;var p=Stack();var b=i.BaseInfo;
        if(i.Variant is {} jewel){
            Small("How to compare",Mint,M(0,0,0,8)).AddTo(p);
            AddLine(p,jewel.Definition.Goal,Ink);
            foreach(var note in a.Notes)AddLine(p,note);
            if(jewel.Review)Messages(p,i.Warnings);
            return p;
        }
        Small("Current state",Muted,M(0,0,0,9)).AddTo(p);
        if(i.MapBase)AddLine(p,Join(i.Base,i.Level>0?"Item level "+i.Level:null,i.Flags));
        else if(i.Unique)AddLine(p,"Unique items use their own properties. Normal prefix and suffix targets do not apply.");
        else if(i.Rarity=="Normal")AddLine(p,Join(i.Base,i.Level>0?"Item level "+i.Level:null,i.Flags));
        else if(i.Open("Prefix") is int pfx&&i.Open("Suffix") is int sfx){
            AddLine(p,$"Open prefixes  {pfx} / {i.Capacity}     •     Open suffixes  {sfx} / {i.Capacity}",Ink);
        }else AddLine(p,"Cannot confirm open slots for this copy.",Gold);
        if(i.Partial||i.Locked||i.SpecialBase)Messages(p,i.Warnings);
        if(a.Method!="")AddLine(p,a.Method);
        if(i.Explicits.Any(x=>x.Source=="fractured"))AddLine(p,"Locked by fracture · "+string.Join(" / ",i.Explicits.Where(x=>x.Source=="fractured").SelectMany(x=>x.Lines).Select(l=>l.Display)),Gold);
        if(a.Craft.Count>0&&(i.Rarity!="Normal"||a.Levels.Length==0)){
            Small("Selected normal rolls",Muted,M(0,11,0,8)).AddTo(p);
            foreach(string x in a.Craft)Box(Txt(x,14,Ink,false,true),Card,7,M(13,10,13,11),M(0,0,0,7)).AddTo(p);
            AddLine(p,"These are independent possibilities for the base and open side. The lines may compete. No odds or future value are assumed.",Dim);
        }
        if(!i.Unique&&b!=null&&b.OrdinarySockets is >0)AddLine(p,$"Standard socket limit · {b.NormalSockets}   /   On this item · {i.Sockets}");
        if(!i.Unique&&b!=null&&b.Stats.Count>0){
            string baseStats=Join(b.Stats.TryGetValue("Armour",out var ar)?ar+" armour":null,b.Stats.TryGetValue("Evasion",out var ev)?ev+" evasion":null,
                b.Stats.TryGetValue("EnergyShield",out var es)?es+" ES":null,b.Stats.TryGetValue("PhysicalMin",out var v)?v+"–"+b.Stats.GetValueOrDefault("PhysicalMax")+" physical":null,
                b.Stats.TryGetValue("AttackRateBase",out var aspeed)?aspeed+" APS":null);
            if(baseStats!="")AddLine(p,"Unmodified base · "+baseStats);
        }
        if(a.Levels.Length>0)BasePanel(p,a);
        foreach(string s in a.Notes)AddLine(p,s);
        if(i.Jewel)AddLine(p,"A standard rare jewel has up to two prefixes and two suffixes. Special implicit modifiers and socket radius effects need a separate check.");
        return p;
    }
    StackPanel PricesPanel(Result a){
        var p=Stack();var q=a.Price;var i=a.Item;
        var match=Trade.Make(a,choice:selected?.Search);var broad=Trade.Make(a,true);var similar=Trade.Make(a,similar:true);
        bool editable=match!=null&&selected!=null&&i.Rarity is "Rare" or "Magic"&&Trade.Choices(a).Count>0;
        if(editable)SearchEditor(a,match!,selected!).AddTo(p);
        Small(Join(Settings.League,q.Basis),Muted,M(1,0,1,8)).AddTo(p);
        AddLine(p,q.Evidence,Ink);
        if(match?.Filters.Any(f=>f.Min<0||f.Max<0)==true)AddLine(p,"The trade page uses negative numbers for reductions. For example, −10 means 10% reduced on a percentage roll.",Dim);
        if(i.Variant is {} jewel)AddLine(p,jewel.CanFilter?"The comparison matches the verified effects and their exact numbers. If there are too few results, widen individual rolls on the trade page.":"A search by name includes other variants. Match these effects manually before comparing asks.",Gold);
        if(!preview&&selected is {Sample:false}&&Listing.Read(i.Original,prefs.Market?market:offline,Market.Now) is {} own)
            Messages(p,["This listing only · "+own.Hint+" This ask is excluded from automatic valuation."],Sky);
        if(q.Lines.Count>0){
            foreach(string row in q.Lines)AddLine(p,row);
        }
        if(i.Family=="Augment")foreach(string s in i.Effects)AddLine(p,s);
        if(selected?.Sample==true){Messages(p,["Offline example. Live comparisons are available for real items in Conquerors of Wraeclast."],Lilac);return p;}
        if(match!=null){
            Line(M(0,5,0,13)).AddTo(p);
            var buttons=new WrapPanel();
            Btn(match.Caption,()=>OpenTrade(match),Pine,Mint,"\uE8A7").AddTo(buttons);
            if(similar!=null)Btn("Similar gear",()=>OpenTrade(similar),Raised,Ink,null,M(8),"Wider search · same item class, up to 2 related modifiers and looser final totals").AddTo(buttons);
            if(broad!=null&&broad.Url!=match.Url)Btn("Same base only",()=>OpenTrade(broad),Raised,Ink,null,M(8)).AddTo(buttons);
            if(i.Gear&&Manual.Compatible(i,i,out _))
                Btn("Add comparisons",()=>OpenComparisons(a),Raised,Ink,"\uE710",M(8),"Add prices from matching item copies").AddTo(buttons);
            buttons.Margin=M(0,0,0,10);buttons.AddTo(p);
            if(editable)AddLine(p,"Match the base, rolls and open slots before setting a price. Add comparisons checks close copies more strictly than this search.",Dim);
            else if(match.Filters.Count>0||match.Properties.Count>0){
                AddLine(p,"The search uses the same base and these filters. Check the remaining stats, open slots and seller before comparing prices.",Dim);
                foreach(var f in match.Filters)AddLine(p,Join(f.Label,f.Threshold));
                foreach(var s in match.Properties)AddLine(p,s);
                if(similar!=null)AddLine(p,"Too few results? Similar gear allows other bases in this class and keeps at most two key stats. Treat these prices as context only.",Dim);
            }else AddLine(p,"This opens the base listing page. No modifier comparison has been verified.");
        }
        if(i.Family=="Augment")AddLine(p,"Website listings and the in-game Currency Exchange are separate. Check the live exchange in game.",Gold);
        if(!prefs.Market)Messages(p,["Market data is switched off in Settings."]);
        return p;
    }
    static StackPanel RawPanel(Item i){
        var p=Stack();Small("Original item text",Muted,M(0,0,0,9)).AddTo(p);
        var text=new TextBox{Text=i.Original,IsReadOnly=true,FontFamily=new("Cascadia Mono, Consolas"),FontSize=13.2,TextWrapping=TextWrapping.Wrap,BorderThickness=new(0),Background=Paint(Card),Foreground=Paint(Ink),CaretBrush=Paint(Mint),Padding=M(12,10,12,10)};
        text.AddTo(p);return p;
    }
}
internal static class CenterHelper{public static TextBlock WithCenter(this TextBlock t){t.HorizontalAlignment=HorizontalAlignment.Center;return t;}}
