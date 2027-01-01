// Real Sidekick parser, compiled filters, and WPF IPC. All price calls stop at the in-memory service.
#pragma warning disable BL0006
using FacetLink;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sidekick.Apis.Poe.Trade;
using Sidekick.Apis.Poe.Trade.Filters;
using Sidekick.Apis.Poe.Trade.Models;
using Sidekick.Apis.Poe.Trade.Results;
using Sidekick.Game.Parser;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Properties;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Modules.Items.FacetLink;
using Sidekick.Modules.Items.Trade;
using Sidekick.Modules.Items.Trade.Filters;
using ResultRow = Sidekick.Apis.Poe.Trade.Results.TradeResult;
using TradeFilter = Sidekick.Game.Parser.Filters.Types.TradeFilter;

internal sealed class OfflineUi : Microsoft.JSInterop.IJSRuntime{
    public ValueTask<T> InvokeAsync<T>(string function,object?[]? args)=>ValueTask.FromResult(default(T)!);
    public ValueTask<T> InvokeAsync<T>(string function,CancellationToken cancel,object?[]? args)=>InvokeAsync<T>(function,args);
}
internal sealed class FilterHost : ComponentBase {
    [Parameter] public required Item Subject {get;set;}
    [Parameter] public Task<Brief>? Reply {get;set;}
    protected override void BuildRenderTree(RenderTreeBuilder b){
        b.OpenComponent<CascadingValue<Item>>(0);
        b.AddAttribute(1,"Value",Subject);
        b.AddAttribute(2,"IsFixed",true);
        b.AddAttribute(3,"ChildContent",(RenderFragment)(child=>{
            child.OpenComponent<FiltersComponent>(0);
            child.AddAttribute(1,"FacetReply",Reply);
            child.CloseComponent();
        }));
        b.CloseComponent();
    }
}
internal sealed class FilterRenderer(IServiceProvider services): Renderer(services,services.GetRequiredService<ILoggerFactory>()){
    public override Dispatcher Dispatcher{get;}=Dispatcher.CreateDefault();
    protected override Task UpdateDisplayAsync(in RenderBatch batch)=>Task.CompletedTask;
    protected override void HandleException(Exception error)=>throw new InvalidOperationException("Filters failed",error);
    private int id=-1;
    public Task Attach(Item item,Task<Brief>? reply){
        if(id==-1)id=AssignRootComponentId(InstantiateComponent(typeof(FilterHost)));
        return RenderRootComponentAsync(id,ParameterView.FromDictionary(new Dictionary<string,object?>{{"Subject",item},{"Reply",reply}}));
    }
    IEnumerable<RenderTreeFrame> Nodes(int current){
        var pages=GetCurrentRenderTreeFrames(current);
        return pages.Array.Take(pages.Count);
    }
    IEnumerable<RenderTreeFrame> Find(int root){
        foreach(var entry in Nodes(root).Where(x=>x.FrameType==RenderTreeFrameType.Component)){
            if(entry.Component is FacetSelection)return Nodes(entry.ComponentId);
            if(entry.Component is FilterHost or CascadingValue<Item> or FiltersComponent){
                var nested=Find(entry.ComponentId);
                if(nested.Any())return nested;
            }
        }
        return [];
    }
    public string Caption=>string.Join(" ",Find(id).Where(f=>f.FrameType==RenderTreeFrameType.Text).Select(f=>f.TextContent));
    IEnumerable<RenderTreeFrame> Children(int owner){
        foreach(var f in Nodes(owner).Where(x=>x.FrameType==RenderTreeFrameType.Component)){
            yield return f;
            foreach(var inner in Children(f.ComponentId))yield return inner;
        }
    }
    public IEnumerable<TradeFilter> Fields=>StatPlan.Flatten(Children(id).Select(x=>x.Component)
        .OfType<Sidekick.Modules.Items.Trade.Filters.Types.FilterComponent>().Select(x=>x.Filter)).Distinct();
    internal bool Shown(string value)=>Children(id).SelectMany(node=>Nodes(node.ComponentId))
        .Any(f=>f.FrameType==RenderTreeFrameType.Attribute&&f.AttributeName=="Value"&&Equals(f.AttributeValue,value));
    public Task Retry(){
        var editor=Children(id).Single(x=>x.Component is FiltersComponent);
        var button=Nodes(editor.ComponentId).Single(f=>f.FrameType==RenderTreeFrameType.Attribute &&
            f.AttributeName=="onclick" && f.AttributeEventHandlerId!=0);
        return DispatchEventAsync(button.AttributeEventHandlerId,null,new MouseEventArgs());
    }
    public Task Press(string kind){
        var host=Children(id).Single(x=>x.Component is FiltersComponent);
        var target=Nodes(host.ComponentId).Single(x=>x.FrameType==RenderTreeFrameType.Component&&x.Component.GetType().Name==kind);
        var button=Children(target.ComponentId).Prepend(target).SelectMany(f=>Nodes(f.ComponentId))
            .Single(f=>f.FrameType==RenderTreeFrameType.Attribute && f.AttributeName=="onclick" && f.AttributeEventHandlerId!=0);
        return DispatchEventAsync(button.AttributeEventHandlerId,null,new MouseEventArgs());
    }
    public Task Click(){
        var handler=Find(id).Single(f=>f.FrameType==RenderTreeFrameType.Attribute && f.AttributeName=="onclick");
        return DispatchEventAsync(handler.AttributeEventHandlerId,null,new MouseEventArgs());
    }
}

internal static partial class Check {
    static async Task FailureModes(IServiceProvider services,string text,Brief brief,
        Func<string,object?[]?,object?> sell,List<ResultRow> rows){
        var factory=services.GetRequiredService<IServiceScopeFactory>();
        var deliveries=new List<Request>();
        var inbox=new FacetInbox(message=>{
            if(message.Action==CardAction.Price)deliveries.Add(message);
            return Task.FromResult(brief);
        });
        var quick=new QuickPricing(factory,inbox);
        FacetInbox.Pending NewJob()=>inbox.Submit(CardAction.Quick,71,text)!;
        async Task CheckState(AskState state,Func<string,object?[]?,object?> api){
            var calls=0;
            qaTrade=(op,args)=>{calls++;return api(op,args);};
            var job=NewJob();
            int before=deliveries.Count;
            await quick.Run(job);await quick.Run(job);
            await inbox.Complete(job,new(job.Copy.Number,AskState.Manual));
            Is(deliveries.Count==before+1&&deliveries.Last().Update is {} update&&
               update.Valid&&update.State==state&&update.For==job.Copy.Number&&update.Grade==""&&
               (state is AskState.Few or AskState.Spread?
                update is {Kind:AskKind.Similar,Sellers:>0,Amount.Length:>0}&&update.Reason==(state==AskState.Few?AskReason.Few:AskReason.Wide):
                update.Amount==""&&update.Kind==AskKind.None),
               "One unpriced reply for "+state+" got "+deliveries.LastOrDefault()?.Update);
            Is(calls>=1&&calls<=2,"no automatic fallback on "+state);
        }
        await CheckState(AskState.Failed,(_,_)=>throw new IOException("offline"));
        await CheckState(AskState.Failed,(op,p)=>op=="Search"?sell(op,p):throw new IOException("offline results"));
        await CheckState(AskState.NoMatches,(op,_)=>op=="Search"?Task.FromResult(new TradeSearchResult{Id="none",Result=[]}):throw new Exception("extra page"));
        await CheckState(AskState.Few,(op,p)=>op=="Search"?sell(op,p):Task.FromResult(rows.Take(3).ToList()));
        foreach(var row in rows)row.Item.ExplicitMods[1].Description="3% increased Attack Speed";
        qaTrade=sell;
        var filtered=NewJob();
        await quick.Run(filtered);
        if(deliveries.Last().Update is not {State:AskState.Manual,Valid:true,Kind:AskKind.Filtered,Amount.Length:>0,
            Grade:"",Sellers:>0,Reason:AskReason.Properties})throw new Exception("Weak matches lost their asking range");
        foreach(var row in rows)row.Item.ExplicitMods[1].Description="4% increased Attack Speed";
        Console.WriteLine("PASS weak rolls deliver contextual listing prices, never a suggested price.");
        var old=rows.Select(x=>x.Listing.Price!.Amount).ToArray();
        for(int i=0;i<rows.Count;i++)rows[i].Listing.Price!.Amount=(decimal)(1<<i);
        await CheckState(AskState.Spread,sell);
        for(int i=0;i<rows.Count;i++)rows[i].Listing.Price!.Amount=old[i];

        var stop=new TaskCompletionSource<TradeSearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int reads=0;
        qaTrade=(op,args)=>{Interlocked.Increment(ref reads);started.TrySetResult(true);return stop.Task;};
        int prev=deliveries.Count;
        var slow=quick.Run(NewJob());
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var replacement=NewJob();
        await quick.Run(replacement);
        stop.SetResult(new(){Id="too-late",Result=["except"]});
        await slow;
        Is(reads==1&&deliveries.Count==prev+1&&deliveries.Last().Update==new AskUpdate(replacement.Copy.Number,AskState.Busy),
            "old item cannot trigger a page, replace the new card or queue another request");
        started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        stop=new(TaskCreationOptions.RunContinuationsAsynchronously);
        var shortLimit=new QuickPricing(factory,inbox){Timeout=TimeSpan.FromMilliseconds(180)};
        var overdue=NewJob();
        var wait=shortLimit.Run(overdue);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await wait.WaitAsync(TimeSpan.FromSeconds(2));
        Is(deliveries.Last().Update==new AskUpdate(overdue.Copy.Number,AskState.TimedOut),"slow source is not an empty market");
        stop.SetResult(new(){Id="expired",Result=["late"]});
        await Task.Delay(35);
        Is(reads==2&&deliveries.Count==prev+2,"timed out reply discarded without secondary requests");
        var wrong=new FacetInbox(_=>Task.FromResult(brief with {Caution="unverified"}));
        var limited=new QuickPricing(factory,wrong);
        await limited.Run(wrong.Submit(CardAction.Quick,73,text)!);
        Is(reads==2,"no search on unverified data");
        qaTrade=sell;
        var another=NewJob();
        await quick.Run(another);
        Is(deliveries.Last().Update==new AskUpdate(another.Copy.Number,AskState.Suggested,"16 Ex","Low"),"next healthy request recovers");
        Console.WriteLine("PASS failure handling · offline, unavailable, no matches, thin, wide, duplicate, busy, timeout and recovery.");
    }
    static Func<string,object?[]?,object?>? qaTrade;
    static async Task CheckSmart(IServiceProvider services,string plain,string advanced,Brief pair,
        Func<Task> normal,Func<Task> quick){
        var parser=services.GetRequiredService<ItemParser>();
        var callbacks=new List<string>();
        var requests=new List<Query>();
        var prices=new decimal[]{14,15,16,18,18,18};
        var rows=prices.Select((p,index)=>new ResultRow{
            Id="t"+index,Listing=new(){Account=new(){Name="offline-"+index},
                Price=new(){Amount=p,Currency="exalted",Type="~b/o"},Indexed=DateTimeOffset.UtcNow-TimeSpan.FromMinutes(8)},
            Item=new(){Id="t"+index,Name="Sample",Identified=true,Rarity=Rarity.Rare,BaseType="Emerald",TypeLine="Emerald",ItemLevel=55,
                ExplicitMods=[new(){Description="11% increased Attack Damage"},new(){Description="4% increased Attack Speed"},
                    new(){Description="8% increased Projectile Damage"}]}}).ToList();
        var ids=rows.Select(x=>x.Id).Concat(Enumerable.Range(6,7).Select(x=>"t"+x)).ToList();
        var response=new TradeSearchResult{Id="test-only",Result=ids,Total=279};
        object? Sell(string op,object?[]? args){
            callbacks.Add(op);
            if(op=="Search"){
                var item=(Item)args![0]!;
                var filters=(List<TradeFilter>)args[1]!;
                var query=new Query();
                foreach(var f in filters)f.PrepareTradeRequest(query,item);
                requests.Add(query);
                return Task.FromResult(response);
            }
            if(op=="GetResults"){
                if(!((List<string>)args![2]!).SequenceEqual(ids.Take(10)))throw new Exception("extra page");
                return Task.FromResult(rows);
            }
            throw new Exception("Unexpected API "+op);
        }
        qaTrade=Sell;
        try{
            await normal();
            var subject=parser.ParseItem(plain);
            var view=services.GetRequiredService<TradeService>();
            using(var renderer=new FilterRenderer(services)){
                await renderer.Dispatcher.InvokeAsync(async ()=>{
                    var reply=FacetSession.Inbox.Find(plain)!.Reply;
                    await renderer.Attach(subject,reply);
                    Is(callbacks.Count==0 && !renderer.Fields.Any(x=>x is StatFilter or PseudoFilter && x.Checked),"manual editor starts blank");
                    Is(renderer.Caption.Contains("Use 2 Facet stats"),"suggestions are optional");
                    await renderer.Click();
                    Is(renderer.Caption.Contains("Undo Facet stats")&&callbacks.Count==0,"explicit opt-in only changes the editor");
                    await renderer.Press("ButtonPrimary");
                    Is(callbacks.SequenceEqual(new[]{"Search","GetResults"}),"Search submits once "+string.Join(",",callbacks));
                    var quote=AskEvidence.Read(subject,pair,view,DateTimeOffset.UtcNow);
                    Is(quote is {Suggested:true,Price.Value:"16 Ex"},"visible suggestion "+quote);
                    await renderer.Attach(subject,reply);
                    Is(callbacks.Count==2,"rerender cannot resubmit");
                    await renderer.Click();
                    Is(renderer.Caption.Contains("Use 2 Facet stats")&&view.ItemTradeResult==null&&callbacks.Count==2,"undo restores original and only clears");
                    await renderer.Click();
                    Is(renderer.Caption.Contains("Click Search")&&callbacks.Count==2,"reenabling manually needs Search");
                });
            }
            await quick();
            Is(callbacks.SequenceEqual(new[]{"Search","GetResults","Search","GetResults"}),"both actions submitted once "+string.Join(",",callbacks));
            Is(requests.Count==2&&view.ItemTradeResult==null,"quick and visible scopes independent");
            foreach(var q in requests){
                var terms=q.Stats.SelectMany(g=>g.Filters).ToList();
                // A verified jewel roll must never bring along the weapon-local alternative.
                Is(q.Stats.Count==1&&terms.Count==2&&q.Stats[0].Type==Sidekick.Game.Parser.Trade.Requests.Filters.StatType.And&&
                    terms.Any(t=>t.Value?.Min==4&&t.Id=="explicit.stat_681332047")&&pair.Focus.All(c=>terms.Any(f=>f.Id==c.StatId&&f.Value?.Min==c.Minimum&&f.Value?.Max==c.Maximum)),
                    "only attack damage and attack speed, no Shades");
            }
            await ManualEditor(services,subject,pair,"linked");
            qaTrade=Sell;
            var p=services.GetRequiredService<PropertyParser>();
            var s=services.GetRequiredService<StatParser>();
            var ps=services.GetRequiredService<PseudoParser>();
            var t=services.GetRequiredService<TradeFilterParser>();
            var prefs=services.GetRequiredService<Sidekick.Common.Settings.ISettingsService>();
            var f=await SmartSearch.Build(subject,p,s,ps,t,prefs);
            Is(!SmartSearch.Prepare(subject,f,pair with {Caution="new data"},out _,out _),"caution never triggers automatic query");
            Is(!SmartSearch.Prepare(subject,f,pair with {Focus=[pair.Focus[0],pair.Focus[1] with {StatId="explicit.stat_123"}]},out _,out _),"all or nothing");
            Is(!SmartSearch.Prepare(subject,f,pair with {Basis=pair.Basis! with {Base="Sapphire"}},out _,out _),"wrong base");
            var fixtures=JsonSerializer.Deserialize<Dictionary<string,RingCase>>(File.ReadAllText("Verification/Bridge-offers.json"))!;
            fixtures["ring"]=JsonSerializer.Deserialize<RingCase>(File.ReadAllText("Verification/Bridge-ring.json"))!;
            fixtures["advanced"]=new(advanced,pair);
            foreach(var (key,fixture) in fixtures){
                var item=parser.ParseItem(fixture.Text.ReplaceLineEndings("\r\n"));
                bool ready=SmartSearch.Prepare(item,await SmartSearch.Build(item,p,s,ps,t,prefs),fixture.Summary,out var used,out var plan);
                Console.WriteLine($"Smart filter · {key}: {ready}, {used.Focus.Length}, {plan?.Count??0} controls, base {item.Type}, trade {item.TradeItem?.Type}");
                Is(ready==(key is "advanced" or "campaign" or "unique" or "base82" or "ring"),"safe automatic mapping "+key);
            }
            var replay=JsonSerializer.Deserialize<Dictionary<string,RingCase>>(File.ReadAllText("Verification/Bridge-detailed.json"))!;
            foreach(var (label,x) in replay){
                try{
                    var item=parser.ParseItem(x.Text.ReplaceLineEndings("\r\n"));
                    var fields=await SmartSearch.Build(item,p,s,ps,t,prefs);
                    bool ok=SmartSearch.Prepare(item,fields,x.Summary,out var chosen,out var picks);
                    if(label is "high-bow" or "armour" or "fulgent" or "campaign" or "unique" or "base82" or "bow-jewel" or "split-jewel")
                        Is(ok,"detailed copy maps "+label);
                    if(label is "rune" or "radius")Is(!ok,"special cases retain native or manual view "+label);
                    if(label is "high-bow" or "armour"){
                        string SerializeFilters(){
                            var probe=new Query();
                            foreach(var field in fields)field.PrepareTradeRequest(probe,item);
                            return JsonSerializer.Serialize(probe,new JsonSerializerOptions{DefaultIgnoreCondition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull});
                        }
                        var before=SerializeFilters();
                        picks!.Toggle();
                        var model=SerializeFilters();
                        Is(picks.TotalCount==1&&model.Contains(label=="high-bow"?"\"pdps\":{\"Min\":438":"\"ar\":{\"Min\":2452"),"native minimum present "+label);
                        picks.Toggle();
                        Is(before==SerializeFilters(),"Undo exactly restores native criteria including totals "+label);
                        Is(!SmartSearch.Prepare(item,fields,x.Summary with {Totals=[new("ar",99000)]},out _,out _),"total in incompatible units blocked");
                    }
                    var selected=string.Join(" + ",chosen.Focus.Select(c=>c.Label));
                    Console.WriteLine($"Replay filter {label} · {chosen.Name} ({item.Type}) · {(ok?"AUTO":"manual")} / {chosen.CanCompare} · {chosen.Basis?.Limit} · {selected}");
                }catch(Exception e) when(label.StartsWith("Observed-")||label.StartsWith("Plain-")){
                    Console.WriteLine("Replay filter "+label+" skipped "+e.GetType().Name);
                }
            }
            await FailureModes(services,advanced,pair,Sell,rows);
            Console.WriteLine("PASS manual editor · Ctrl+D stayed local until Search. Manual opt-in and quick pricing agreed at 16 Ex.");
        }finally{qaTrade=null;}
    }
}
