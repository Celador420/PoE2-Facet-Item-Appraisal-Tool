namespace Facet;
internal sealed partial class Desk
{
    // One entry owns the switches for both Compare buttons. No request until the player opens a link.
    FrameworkElement SearchEditor(Result a,TradeLink link,Entry entry){
        var choice=entry.Search;
        var options=Trade.Choices(a,choice.Tight);
        var included=link.Filters.Where(f=>f.From!=null).Select(x=>x.Id).ToHashSet();
        void Change(Action edit){
            if(selected!=entry)return;
            var offset=detailScroll?.VerticalOffset??0;
            edit();ShowItem();
            if(offset>0)detailScroll?.ScrollToVerticalOffset(offset);
        }
        void Toggle(string id)=>Change(()=>{
            var set=choice.Ids??=new(included);
            if(!set.Add(id))set.Remove(id);
        });
        var p=Stack();
        var mode=Row(
            Btn("Nearby",()=>Change(()=>choice.Tight=false),choice.Tight?Card:Pine,choice.Tight?Muted:Mint,null,null,"Allow slightly lower rolls within the comparison"),
            Btn("My rolls",()=>Change(()=>choice.Tight=true),choice.Tight?Pine:Card,choice.Tight?Mint:Muted,null,M(4),"Match or beat my selected single-value rolls"),
            Btn("Reset",()=>Change(choice.Reset),Raised,Ink,"\uE72C",M(7),"Restore the automatic filters for this item"));
        Cols((-1,Txt(choice.Changed?"Custom filters":"Suggested filters",16,Ink,true)),(0,mode)).AddTo(p);
        var region=a.Item.BaseInfo?.Sub=="Radius"?"Match the passive type and check the radius on the listing.":
            choice.Changed?"Only selected lines are required. The search keeps your changes for this item.":
            link.Properties.Count>0?"The search already checks the totals below. Click any additional stat to include it.":
            a.Pair!=null&&options.Count(f=>f.From!=null&&a.Pair.Contains(f.From)&&included.Contains(f.Id))==2?"The strongest pairing is selected first. Click any line to add or remove it.":
            "Click a line to change which stats a listing must have.";
        Txt(region,13,Muted,false,true,M(0,6,0,9)).AddTo(p);
        foreach(var f in options){
            bool on=included.Contains(f.Id);
            var icon=Symbol(on?"\uE73D":"\uE739",15,on?Mint:Dim);
            var name=Txt(f.Label,13.2,on?Ink:Muted,on,true);
            var limit=Txt(on?f.Threshold:"Excluded",12.5,on?Mint:Dim,true,false,M(9));
            var grid=Cols((25,icon),(-1,name),(0,limit));
            var control=ButtonOf(grid,()=>Toggle(f.Id),on?Pine:Card,M(12,8,12,9),M(0,0,0,4),
                (on?"Remove ":"Include ")+f.Label+"   ·   "+f.Threshold);
            System.Windows.Automation.AutomationProperties.SetName(control,(on?"Selected ":"Excluded ")+f.Label);
            control.AddTo(p);
        }
        if(link.Properties.Count>0)Txt(Join(link.Properties.ToArray()),13,Sky,true,true,M(0,4,0,3)).AddTo(p);
        var extras=new WrapPanel();
        if(a.Pair is {} pair&&options.Count>2&&options.Count(f=>f.From!=null&&pair.Contains(f.From))==2)
            Btn("Pair only",()=>Change(()=>choice.Ids=options.Where(f=>pair.Contains(f.From!)).Select(f=>f.Id).ToHashSet()),Raised,Ink,null,M(0,4,7,0),"Keep the two key modifiers").AddTo(extras);
        if(included.Count<options.Count)
            Btn("All stats",()=>Change(()=>choice.Ids=options.Select(x=>x.Id).ToHashSet()),Raised,Ink,null,M(0,4,7,0),"Include every available stat filter").AddTo(extras);
        if(a.Item.Rarity=="Rare"&&(a.Item.Open("Prefix")>0||a.Item.Open("Suffix")>0)){
            var slots=a.Item.Open("Prefix")>0&&a.Item.Open("Suffix")>0?"Match open slots":a.Item.Open("Prefix")>0?"Match open prefix":"Match open suffix";
            Btn(slots,()=>Change(()=>choice.OpenSlots=!choice.OpenSlots),choice.OpenSlots?Pine:Raised,choice.OpenSlots?Mint:Ink,
                choice.OpenSlots?"\uE73D":"\uE739",M(0,4,7,0),"Require at least as many free slots on each open side. Check the listing as well.").AddTo(extras);
        }
        extras.AddTo(p);
        if(options.Any(f=>included.Contains(f.Id)&&!f.Min.HasValue&&!f.Max.HasValue))
            Txt("Has stat requires the modifier only. Check both numbers on the listing.",12.5,Dim,false,true,M(0,6)).AddTo(p);
        if(options.Count<a.Item.Explicits.Count())
            Txt("Only verified filters are available. Some modifiers share a stat or have no separate search filter.",12.5,Dim,false,true,M(0,6)).AddTo(p);
        if(link.Filters.Count==0&&link.Properties.Count==0)
            Txt("No affix filters selected. Base and item state only.",13,Gold,false,true,M(0,5)).AddTo(p);
        Line(M(0,13,0,12)).AddTo(p);
        return p;
    }
}
