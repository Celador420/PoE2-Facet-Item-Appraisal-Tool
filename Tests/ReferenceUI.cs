using Facet;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Facet.UI;
internal static partial class QA{
    static IEnumerable<T> Under<T>(DependencyObject root) where T:DependencyObject{
        for(int j=0;j<VisualTreeHelper.GetChildrenCount(root);j++){
            var element=VisualTreeHelper.GetChild(root,j);if(element is T target)yield return target;
            foreach(var sub in Under<T>(element))yield return sub;
        }
    }
    static void ReferenceUI(){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var m=new Market("",false);var analyst=new Analyst(C,m);
        Directory.CreateDirectory("Verification/Screens");
        foreach(bool pair in new[]{true,false}){
            var d=new Desk(C,m,true,pair);
            var view=(FrameworkElement)d.Content;var label=pair?"Connected":"Standalone";
            void Layout(int w=1058,int h=736){
                view.Measure(new Size(w,h));view.Arrange(new Rect(0,0,w,h));view.UpdateLayout();
            }
            bool See(string text)=>Under<TextBlock>(view).Any(el=>el.Text.Contains(text,StringComparison.OrdinalIgnoreCase));
            void Click(string text){
                Layout();
                var btn=Under<Button>(view).FirstOrDefault(btn=>Under<TextBlock>(btn).Any(t=>t.Text==text));
                Check(btn!=null,"Clickable · "+text);
                btn?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Layout();
            }
            Render(view,"Book-"+label+"-home");
            Click("Catalogue examples");
            Render(view,"Book-"+label+"-examples");
            Render(view,"Book-"+label+"-narrow",870,558);
            Check(C.Reference.Examples.All(e=>See(e.Label)),"All 27 examples available offline");
            Click("Gemini Bow at 81");
            Check(See("170–179")&&See("155–169")&&See("Find a stat"),"Item level reference appears");
            Render(view,"Book-"+label+"-bow");
            var field=Under<TextBox>(view).Single();
            field.Text="attack speed";Layout();
            Check(See("increased Attack Speed")&&!See("No matching ordinary"),"Filter by stat");
            Render(view,"Book-"+label+"-find");
            field.Text="NOTHING TEST";Layout();Check(See("No matching ordinary"),"Filter result empty");
            field.Clear();Layout();Click("Show all 24 families");
            Check(See("Show fewer"),"Unfold all");Click("Show fewer");
            Click("Examples");Click("Catalogue examples");Click("Prism of Belief");
            Check(See("+2 Ice Shot")&&See("Skill and level")&&See("Example · offline"),"Exact skill preview");
            Click("Variant guide");Check(See("exact skill"),"Help for skill-specific variant");
            var add=typeof(Desk).GetMethod("AddCopy",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
            int k=0;
            foreach(var ex in C.Reference.Examples){
                k++;
                var result=(Result)add.Invoke(d,[ex.Text,false])!;
                Layout();
                Check(See(result.Title)&&See(result.Reason)&&!See("Example · offline"),label+" · result on real entry path · "+ex.Label);
                if(k is 1 or 3 or 4 or 13 or 15 or 18 or 21 or 25)Render(view,"Book-"+label+"-"+k);
                if(pair){
                    var quick=Stack(Cards.QuickBar(result,false,()=>{},()=>{},()=>{}),Cards.QuickBody(result,null));
                    quick.Measure(new Size(Cards.QuickWidth,540));int h=(int)Math.Ceiling(quick.DesiredSize.Height);
                    Check(h>=165&&h<=360&&Under<TextBlock>(quick).Any(t=>t.Text==result.Reason),"Quick view · "+ex.Label);
                    Render(quick,"Book-quick-"+k,(int)Cards.QuickWidth,h);
                }
                d.SwitchTab(1);Layout(870,558);
                Check(result.Item.Variant!=null?See("How to compare"):See("Find a stat"),"Item reference · "+ex.Label);
                d.SwitchTab(2);Layout();
                Check(See(Trade.Make(result)!.Caption),"Compare action · "+ex.Label);
                if(k is 3 or 4 or 13 or 15 or 18 or 21 or 25)Render(view,"Book-"+label+"-trade"+k);
                d.SwitchTab(3);Layout(870,558);Check(See("Original item text"),"Text · "+ex.Label);
            }
            d.SettingsView();Layout();Check(See("Built-in catalogue")&&See("Active offline"),"Loaded-status indicator");
            Check(!d.IsVisible,"No visible desktop window");
            d.Close();
        }
        app.Shutdown();
    }
}
