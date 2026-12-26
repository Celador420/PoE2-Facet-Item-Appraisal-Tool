// QA only. Exercise the real compiled Razor event handler with local rows, no UI automation.
#pragma warning disable BL0006
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using FacetLink;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Modules.Items.FacetLink;
using Sidekick.Modules.Items.Trade;

internal sealed class ClickRenderer(IServiceProvider services): Renderer(services,services.GetRequiredService<ILoggerFactory>()){
    public override Dispatcher Dispatcher{get;}=Dispatcher.CreateDefault();
    protected override Task UpdateDisplayAsync(in RenderBatch batch)=>Task.CompletedTask;
    protected override void HandleException(Exception error)=>throw new InvalidOperationException("Razor test error",error);
    private int id;
    public Task OpenUnknown(UniqueHeader header){
        id=AssignRootComponentId(InstantiateComponent(typeof(ManualUnique)));
        return RenderRootComponentAsync(id,ParameterView.FromDictionary(new Dictionary<string,object?>{{"Identity",header}}));
    }
    public Task OpenRitual(Brief brief){
        id=AssignRootComponentId(InstantiateComponent(typeof(RitualPanel)));
        return RenderRootComponentAsync(id,ParameterView.FromDictionary(new Dictionary<string,object?>{{"ItemBrief",brief}}));
    }
    public Task Field(int index,string value){
        var input=Frames().Where(f=>f.FrameType==RenderTreeFrameType.Attribute && f.AttributeName=="oninput").ElementAt(index);
        return DispatchEventAsync(input.AttributeEventHandlerId,null,new ChangeEventArgs{Value=value});
    }
    public Task Attach(ParameterView parameters){
        id=AssignRootComponentId(InstantiateComponent(typeof(FacetSelection)));
        return RenderRootComponentAsync(id,parameters);
    }
    private IEnumerable<RenderTreeFrame> Frames(){
        var view=GetCurrentRenderTreeFrames(id);
        return view.Array.Take(view.Count);
    }
    public string Caption=>string.Join(" ",Frames().Where(f=>f.FrameType==RenderTreeFrameType.Text).Select(f=>f.TextContent));
    public Task Click(){
        var handler=Frames().Single(f=>f.FrameType==RenderTreeFrameType.Attribute && f.AttributeName=="onclick");
        return DispatchEventAsync(handler.AttributeEventHandlerId,null,new MouseEventArgs());
    }
}

internal static partial class Check{
    static async Task TestClicks(IServiceProvider services,Item item,List<TradeFilter> filters,Brief brief,StatFilter[] rows){
        var service=services.GetRequiredService<TradeService>();
        using var renderer=new ClickRenderer(services);
        var loaded=new TaskCompletionSource<Brief>(TaskCreationOptions.RunContinuationsAsynchronously);
        int notifications=0,refreshes=0;
        void Observe()=>refreshes++;
        service.Changed+=Observe;
        try{
            await renderer.Dispatcher.InvokeAsync(async ()=>{
                var parameters=ParameterView.FromDictionary(new Dictionary<string,object?>{
                    {"Reply",loaded.Task},{"Item",item},{"Filters",filters},
                    {"Edited",EventCallback.Factory.Create(new object(),(Action)(()=>notifications++))}
                });
                var waiting=renderer.Attach(parameters);
                Is(!waiting.IsCompleted && renderer.Caption.Length==0,"button hidden while the assessment is pending");
                loaded.SetResult(brief);
                await waiting;
                Is(renderer.Caption.Contains("Use 2 Facet stats"),"real selectable Razor control");
                await renderer.Click();
                Is(renderer.Caption.Contains("Undo Facet stats")&&notifications==1&&refreshes==1,"first actual click redraws once");
                Is(rows.Count(f=>f.Checked)==2 && rows.Any(f=>f.Min==4&&f.Checked) && rows.Any(f=>f.Min==10&&f.Checked),"on-click applies correct ranges");
                Is(!rows.Any(f=>f.Stat.Text.Contains("Shades")&&f.Checked),"on-click skips leftover stat");
                await renderer.Click();
                Is(renderer.Caption.Contains("Use 2 Facet stats")&&notifications==2&&refreshes==2,"second click restores earlier state");
                Is(rows.All(f=>f.Checked&&f.Min==1&&f.Max==200),"on-click undo restores every bound value");
            });
        }finally{service.Changed-=Observe;}
    }
    static async Task CheckOtherComparisons(IServiceProvider services,string key,string text){
        if(key is not ("bow-jewel" or "split-jewel" or "low-jewel" or "campaign" or "high-bow" or "armour" or "radius"))return;
        // Simulate ordinary item text by omitting the advanced headers and numeric roll intervals.
        var lines=new List<string>();
        bool implicitStat=false;
        foreach(var row in text.Split('\n')){
            if(row.StartsWith('{')){implicitStat=row.Contains("Implicit Modifier");continue;}
            lines.Add(row.TrimEnd()+(implicitStat?" (implicit)":""));
            implicitStat=false;
        }
        string normal=System.Text.RegularExpressions.Regex.Replace(string.Join("\r\n",lines),@"\(\d+(?:\.\d+)?-\d+(?:\.\d+)?\)","");
        FacetSession.Offer(1644,normal);
        var brief=await FacetSession.Inbox.Find(normal)!.Reply;
        Is(brief.Name.Length>0&&brief.Metrics.Length==4,"normal appraisal "+key);
        var parsed=services.GetRequiredService<Sidekick.Game.Parser.ItemParser>().ParseItem(normal);
        var filters=await services.GetRequiredService<Sidekick.Game.Parser.StatParser>().GetFilters(parsed);
        var plan=StatPlan.Create(parsed,filters,brief);
        Console.WriteLine($"Also checked {key} | {brief.Focus.Length} cues, {plan?.Count??0} selected by optional button");
        if(plan==null){
            Is(key is "armour" or "high-bow","expected authentic controls for "+key);
            Is(brief.Properties is {Length:>0} && brief.Caution?.Contains("set filters manually")==true,
                "ambiguous basic copy should give total and manual hint "+key);
            var html=await Html(services,brief);
            Is(html.Contains("Check manually")&&html.Contains("original tooltip"),"manual properties cue");
            File.WriteAllText("Verification/Rendered/plain-"+key+".html",html);
            return;
        }
        var original=filters.OfType<ExpandableFilter>().SelectMany(g=>g.Filters).OfType<StatFilter>()
            .Select(f=>(f,f.Checked,f.Min,f.Max)).ToList();
        Is(plan.Count==brief.Focus.Length,"no incomplete matches "+key);
        plan.Toggle();
        var query=new Sidekick.Game.Parser.Trade.Requests.Query();
        foreach(var f in filters)f.PrepareTradeRequest(query,parsed);
        var actual=query.Stats.SelectMany(g=>g.Filters).ToList();
        Is(brief.Focus.All(c=>actual.Any(a=>a.Id==c.StatId&&a.Value?.Min==c.Minimum&&a.Value?.Max==c.Maximum)),"selected stat IDs and bounds "+key);
        Is(original.Count(f=>f.f.Checked)==plan.Count,"no extra rows "+key);
        plan.Toggle();
        Is(original.All(x=>x.f.Checked==x.Checked&&x.f.Min==x.Min&&x.f.Max==x.Max),"restore non-example rolls "+key);
    }
}
