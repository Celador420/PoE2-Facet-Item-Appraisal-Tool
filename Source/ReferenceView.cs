namespace Facet;

internal sealed partial class Desk
{
    internal void ReferenceExample(string label){
        var ex=catalogue.Reference.Examples.First(s=>s.Label==label);
        Select(new Entry(new Analyst(catalogue,offline).Read(ex.Text).Item,true));
        if(ex.Group=="Base thresholds")SwitchTab(1);
    }
    internal void ReferenceExamples(){
        lastError=null;selected=null;view=null;inspecting=false;RenderHistory();RefreshStatus();
        var p=Stack();
        Cols((-1,Txt("Catalogue examples",24,Ink,true)),(0,Btn("All examples",Home,Raised,Ink,"\uE72B"))).AddTo(p);
        Txt("These use the same automatic checks as your drops. Pick a sample to see the result. No prices or trade requests are used.",14,Muted,false,true,M(0,7,0,9)).AddTo(p);
        foreach(var group in new[]{"Trial relics","Base thresholds","Special jewels","Useful combinations"}){
            var header=group switch{"Trial relics"=>"Trial relics · shape and compatible rolls","Base thresholds"=>"Base levels · available now and at higher levels",
                "Special jewels"=>"Special jewels · compare the exact variant",_=>"Useful pairs · modifiers for the same build"};
            Small(header,Sky,M(1,12,0,9)).AddTo(p);
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};
            grid.SizeChanged+=(_,e)=>{if(e.WidthChanged)grid.Columns=e.NewSize.Width<610?2:3;};
            foreach(var item in catalogue.Reference.Examples.Where(s=>s.Group==group)){
                var button=ButtonOf(Txt(item.Label,13,Ink,true,true),()=>ReferenceExample(item.Label),Card,M(12,7,12,8),M(0,0,7,7),item.Label+" · offline example");
                button.AddTo(grid);
            }
            grid.AddTo(p);
        }
        center.Content=Scroll(Box(p,Bg,0,M(23,16,14,12)));
    }
    static void JewelInfo(Panel p,JewelReport report){
        if(report.Keys.Count==0)return;
        var body=Stack(Small("Match when pricing",Sky),Txt(report.Definition.Goal,14,Ink,true,true,M(0,4)));
        foreach(var key in report.Keys.Where(k=>k.Hint!="")){
            string hint=report.Kind=="notables"?key.Display+"  ·  "+key.Hint:key.Hint;
            Txt(hint,13,Muted,false,true,M(0,4)).AddTo(body);
        }
        Box(body,Blue,8,M(13,10,13,12),M(0,0,0,9)).AddTo(p);
    }
    static void PairInfo(Panel p,Result a){
        var pick=a.Indexed[0];
        var tone=pick.Strong?Mint:pick.Useful?Sky:Muted;
        var block=Stack(Cols((-1,Txt(pick.Rule.Title,14,tone,true,true)),(0,Txt(pick.Grade,12,tone,true))));
        Txt(pick.Rule.Why,13.3,Ink,false,true,M(0,5)).AddTo(block);
        if(pick.Rule.Title!="Attack jewel"||a.Item.Mods.Any(x=>x.Lines.Any(t=>t.Shape.Contains("shades"))))
            Txt(pick.Rule.Watch,12.7,Muted,false,true,M(0,4)).AddTo(block);
        if(a.Indexed.Length>1)
            Txt("Also matches · "+string.Join("  /  ",a.Indexed.Skip(1).Select(z=>z.Rule.Title)),12.5,Sky,false,true,M(0,6)).AddTo(block);
        Box(block,Tint(tone),8,M(13,10,13,11),M(0,3,0,10)).AddTo(p);
    }
    static void BasePanel(Panel p,Result result){
        var i=result.Item;var all=result.Levels;
        Small("Base levels  ·  "+i.Base,Sky,M(0,10,0,5)).AddTo(p);
        AddLine(p,"These are independent ranges on a fresh copy. A higher item level requires another base. Occupied slots and special crafting can limit this item.");
        var box=new TextBox{FontFamily=Face,FontSize=14,Padding=M(8,5,8,6),Foreground=Paint(Ink),Background=Paint(Rail),
            BorderBrush=Paint(Stroke),CaretBrush=Paint(Mint),BorderThickness=new(1),MaxLength=100,
            ToolTip="Search by stat, affix name, prefix or suffix"};
        System.Windows.Automation.AutomationProperties.SetName(box,"Filter ordinary modifier families");
        var counter=Txt("",12.5,Muted,true,false,M(10));
        Cols((0,Txt("Find a stat",13,Ink,true,false,M(0,0,12,0))),(-1,box),(0,counter)).WithMargin(M(0,1,0,10)).AddTo(p);
        var rows=Stack();rows.AddTo(p);
        bool showAll=false;
        void ListRows(){
            rows.Children.Clear();
            var words=Clean(box.Text).Split(' ',StringSplitOptions.RemoveEmptyEntries);
            var filtered=all.Where(r=>{
                if(words.Length==0)return true;
                var text=Join(r.Top.SideName,r.Top.Display,r.Top.Name,r.Here?.Name,r.Current,r.Next?.Name,r.Hint);
                return words.All(s=>text.Has(s));
            }).ToArray();
            int shown=showAll?filtered.Length:Min(5,filtered.Length);
            counter.Text=$"{filtered.Length} of {all.Length} families";
            if(filtered.Length==0){AddLine(rows,"No matching ordinary roll on this base. Try a shorter stat name.");return;}
            for(int n=0;n<shown;n++){
                var r=filtered[n];var current=r.Here;
                var title=Join(r.Top.SideName,current!=null?current.Name:r.Next!.Name);
                bool onCopy=i.Explicits.Any(m=>m.Clear&&m.Id==r.Group&&m.Side==r.Top.SideName);
                var tag=current==null?"Higher level only":onCopy?"On item":r.Count==1?"One range":"iLvl "+current.Level+"+";
                var color=current==null?Gold:onCopy?Mint:Sky;
                var stack=Stack(Cols((-1,Txt(title,12.5,Muted,true)),(0,Txt(tag,12,color,true))));
                if(current!=null)Txt(current.Display,14.2,Ink,true,true,M(0,4)).AddTo(stack);
                Txt(r.Hint,13,r.Next!=null?Gold:Dim,false,true,M(0,3)).AddTo(stack);
                Box(stack,Card,7,M(13,9,13,10),M(0,0,0,7)).AddTo(rows);
            }
            if(filtered.Length>5){
                var label=showAll?"Show fewer":$"Show all {filtered.Length} families";
                Btn(label,()=>{showAll=!showAll;ListRows();},Raised,Sky,null,M(0,0,0,10)).AddTo(rows);
            }
        }
        box.TextChanged+=(_,_)=>{showAll=false;ListRows();};
        ListRows();
    }
}
