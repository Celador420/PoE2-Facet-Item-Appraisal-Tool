using FacetLink;
using Microsoft.Extensions.DependencyInjection;
using Sidekick.Apis.Poe.Trade.Results;
using Sidekick.Game.Parser;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Modules.Items.Trade;
using System.Text.Json;

internal static partial class Check
{
    // Render the actual compiled editor, including the stock Reset and Search buttons.
    // Accept a single explicit submission. Any other call is counted even when
    // Sidekick catches the error and displays a normal failure message.
    static async Task<object> ManualEditor(IServiceProvider services,Item item,Brief brief,string id){
        if(!item.Definition.SupportsTrade){
            using var exchange=new FilterRenderer(services);
            await exchange.Dispatcher.InvokeAsync(async ()=>{
                await exchange.Attach(item,Task.FromResult(brief));
                Is(!exchange.Fields.Any(),id+" item without trade filters");
            });
            return new{automatic=0,manual=0,selected=false};
        }
        var calls=new List<string>();
        Item? submitted=null;
        string? submittedTerms=null;
        string Terms(IEnumerable<TradeFilter> fields){
            var query=new Query();
            foreach(var field in fields)field.PrepareTradeRequest(query,item);
            return JsonSerializer.Serialize(query.Stats);
        }
        var previous=qaTrade;
        qaTrade=(op,args)=>{
            calls.Add(op);
            if(op!="Search")throw new Exception("Unexpected API "+op);
            submitted=(Item)args![0]!;
            submittedTerms=Terms((List<TradeFilter>)args[1]!);
            return Task.FromResult(new TradeSearchResult{Id="offline-editor",Result=[],Total=0});
        };
        bool selected=false;
        try{
            using(var renderer=new FilterRenderer(services)){
                await renderer.Dispatcher.InvokeAsync(async ()=>{
                    IEnumerable<TradeFilter> Stats()=>renderer.Fields.Where(x=>x is StatFilter or PseudoFilter);
                    var reply=Task.FromResult(brief);
                    await renderer.Attach(item,reply);
                    Is(calls.Count==0&&!Stats().Any(x=>x.Checked),id+" open with no modifier selection or requests");
                    await renderer.Press("ButtonIcon");
                    Is(calls.Count==0&&!Stats().Any(x=>x.Checked),id+" reset without a request");
                    // Choose one resolvable row, ignoring its position in Facet's suggestions.
                    string blank=Terms([]);
                    TradeFilter? chosen=null;
                    foreach(var field in Stats().Reverse()){
                        field.Checked=true;
                        if(Terms([field])!=blank){chosen=field;break;}
                        field.Checked=false;
                    }
                    selected=chosen!=null;
                    var expected=Terms(Stats());
                    // A late local answer is allowed to update the optional hint, never a field.
                    var absent=Task.FromResult(brief with {Focus=[new("Missing","", "explicit.stat_00000000",1,null)],Basis=null});
                    await renderer.Attach(item,absent);
                    Is(!renderer.Caption.Contains("Facet stats")&&calls.Count==0&&Terms(Stats())==expected,
                       id+" missing suggestion leaves manual choices intact");
                    await renderer.Press("ButtonPrimary");
                    Is(calls.SequenceEqual(["Search"])&&ReferenceEquals(item,submitted)&&submittedTerms==expected,
                        id+" Search submits the current selection exactly once");
                    // A distinct parsed item, including identical re-copies, clears the previous result.
                    var copies=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText("../Tests/cases.json"))!;
                    var other=services.GetRequiredService<ItemParser>().ParseItem(copies["plain-fulgent"].ReplaceLineEndings("\r\n"));
                    await renderer.Attach(other,absent);
                    Is(calls.Count==1&&!Stats().Any(x=>x.Checked)&&services.GetRequiredService<TradeService>().ItemTradeResult==null,
                        id+" switching items without a plan cannot trigger a base-only query");
                });
            }
            Is(calls.Count==1,id+" close sends nothing");
            Console.WriteLine($"PASS editor replay {id} · selected {selected}, 0 automatic, 1 manual request.");
            return new{automatic=0,manual=calls.Count,selected};
        }finally{qaTrade=previous;}
    }
}
