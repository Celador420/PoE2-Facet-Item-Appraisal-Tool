using FacetLink;
using Microsoft.Extensions.DependencyInjection;
using Sidekick.Apis.Poe.Trade.Filters;
using Sidekick.Game;
using Sidekick.Game.Enums;
using Sidekick.Common.Settings;
using Sidekick.Game.Parser.Properties.Definitions;
using Sidekick.Game.Parser;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Properties;
using Sidekick.Modules.Items.Trade;
using TradeFilter=Sidekick.Game.Parser.Filters.Types.TradeFilter;

namespace Sidekick.Modules.Items.FacetLink;

// Both paths build native filters. Only the quick path prepares a query on copy.
internal static class SmartSearch
{
    internal static async Task<List<TradeFilter>> Build(Item item, PropertyParser properties,
        StatParser stats, PseudoParser pseudo, TradeFilterParser trade, ISettingsService preferences){
        var filters=new List<TradeFilter>();
        void Append(IEnumerable<TradeFilter> source){
            if(filters.Count>0)filters.Add(new SeparatorFilter());
            foreach(var field in source){
                if(field is SeparatorFilter&&(filters.Count==0||filters[^1] is SeparatorFilter))continue;
                filters.Add(field);
            }
            if(filters.Count>0&&filters[^1] is SeparatorFilter)filters.RemoveAt(filters.Count-1);
        }
        var props=await properties.GetFilters(item);
        // 2026.12.9 tests "not Rare OR not Magic", so it never supplies
        // this PoE 2 control. Leave native versions that do supply it alone.
        if(FacetSession.Connected&&item.Game==GameType.Poe2&&item.Properties.Rarity is Rarity.Magic or Rarity.Rare&&
           !StatPlan.Flatten(props).OfType<DesecratedFilter>().Any()&&
           props.OfType<ExpandableFilter>().FirstOrDefault(g=>g.Filters.Any(f=>f is FracturedFilter)) is {} misc){
            var field=new DesecratedFilter{
                Text=properties.GetDefinition<DesecratedProperty>().Label,
                AutoSelectSettingKey=$"Trade_Filter_{nameof(DesecratedProperty)}_{item.Game.GetValueAttribute()}"
            };
            await field.Initialize(item,preferences);
            misc.Filters.Add(field);
        }
        Append(props);
        Append(await stats.GetFilters(item));
        Append(await pseudo.GetFilters(item));
        Append(await trade.GetFilters(item));
        StatPlan.ComparisonDefaults(item,filters);
        StatPlan.ResolveClassStats(item,filters);
        await TradeRows.InitializeReductions(item,filters,preferences);
        return filters;
    }
    private static bool Same(string? x,string? y)=>!string.IsNullOrWhiteSpace(x)&&
        string.Equals(x.Trim(),y?.Trim(),StringComparison.OrdinalIgnoreCase);
    // Resolve every requested stat, including its direction and roll. A partial mapping
    // must not silently turn a comparison into a generic base search.
    internal static bool Prepare(Item item,List<TradeFilter> filters,Brief raw,out Brief adjusted,out StatPlan? plan){
        adjusted=raw;plan=null;
        if(!raw.CanCompare||raw.Basis is not {} basis||item.Game!=GameType.Poe2||
            !item.Definition.SupportsTrade||item.Properties.Unidentified||
            !Same(item.Properties.Rarity.ToString(),basis.Rarity)||!Same(item.TradeItem?.Type,basis.Base)||
            basis.Rarity!="Magic"&&!Same(item.Type,basis.Base))return false;
        if(basis.State is {} state&&(state.Corrupted!=item.Properties.Corrupted||state.Fractured!=item.Properties.Fractured||
            state.Desecrated!=item.Properties.Desecrated||item.Properties.TwiceCorrupted||item.Properties.Mirrored||
            state.Ward!=item.Properties.RunicWard||state.HasRunes!=item.Stats.Any(s=>s.Category==global::Sidekick.Game.Parser.Stats.StatCategory.Rune)))return false;
        if(basis.Rarity=="Unique"){
            if(!Same(item.Name,raw.Name)||!Same(item.Name,item.TradeItem?.Name))return false;
            if(!Spirit.Applies(item))return true;
            adjusted=Spirit.Identify(item,raw);
            plan=StatPlan.Create(item,filters,adjusted,editor:false);
            return plan is {Count:1};
        }
        if(basis.Rarity=="Normal")return Same(basis.Base,item.TradeItem?.Type)&&item.Properties.ItemLevel>0;
        StatPlan.ResolveRolls(item,filters,raw);
        adjusted=StatPlan.ForItem(item,raw);
        plan=StatPlan.Create(item,filters,adjusted,editor:false);
        return plan is {Count:>0}&&plan.IncludeTotals(filters,adjusted);
    }
}

// A short-lived DI scope isolates the quick result from the on-screen tab. No view,
// extra item copy, simulated input, follow-up queries or automatic retries.
internal sealed class QuickPricing(IServiceScopeFactory scopes,FacetInbox inbox)
{
    internal TimeSpan Timeout {get;init;}=TimeSpan.FromSeconds(7);
    private int occupied;
    internal async Task Run(FacetInbox.Pending job){
        var request=job.Copy;
        if(request.Action!=CardAction.Quick||!job.Claim())return;
        try{
            var raw=await job.Reply.ConfigureAwait(false);
            if(!inbox.Current(job))return;
            if(raw is {Map:{} target,Caution:null}){
                // Local history only. No stat planning, search or provider refresh.
                await using var scope=scopes.CreateAsyncScope();
                string league=PriceReads.League(scope.ServiceProvider);
                var quote=MapBook.Session.Lookup(target,league);
                if(inbox.Current(job))await inbox.Complete(job,new(request.Number,AskState.MapAsks,Map:quote)).ConfigureAwait(false);
                return;
            }
            if(!raw.CanCompare)return;
            if(Interlocked.CompareExchange(ref occupied,1,0)!=0){
                await inbox.Complete(job,new(request.Number,AskState.Busy)).ConfigureAwait(false);
                return;
            }
            using var timeout=new CancellationTokenSource(Timeout);
            var token=timeout.Token;
            var work=Lookup(job,raw,token);
            AskUpdate answer;
            try{answer=await work.WaitAsync(token).ConfigureAwait(false);}
            catch(OperationCanceledException){answer=new(request.Number,AskState.TimedOut);}
            if(!answer.Valid)answer=new(request.Number,AskState.Manual);
            await inbox.Complete(job,answer).ConfigureAwait(false);
        }catch(Exception){
            await inbox.Complete(job,new(request.Number,AskState.Failed)).ConfigureAwait(false);
        }
    }
    private async Task<AskUpdate> Lookup(FacetInbox.Pending job,Brief raw,CancellationToken cancel){
        long id=job.Copy.Number;
        bool Current()=>!cancel.IsCancellationRequested&&inbox.Current(job);
        try{
            await Task.Yield();
            if(!Current())return new(id,AskState.Manual);
            await using var lifetime=scopes.CreateAsyncScope();
            var provider=lifetime.ServiceProvider;
            var item=await PairedItems.Parse(provider,job.Item.ReplaceLineEndings("\r\n")).ConfigureAwait(false);
            if(item==null||!Current())return new(id,AskState.Manual,Reason:AskReason.CheckItem);
            var filters=await SmartSearch.Build(item,provider.GetRequiredService<PropertyParser>(),
                provider.GetRequiredService<StatParser>(),provider.GetRequiredService<PseudoParser>(),
                provider.GetRequiredService<TradeFilterParser>(),provider.GetRequiredService<ISettingsService>()).ConfigureAwait(false);
            if(!Current()||!SmartSearch.Prepare(item,filters,raw,out var adjusted,out var plan))return new(id,AskState.Manual,Reason:AskReason.Stats);
            var props=item.Properties;
            // Do not spend a request on a comparison that cannot possibly support
            // an ask. The full window can still show these weaker browsing results.
            if(plan is {Count:1}&&!Spirit.Applies(item)&&!(props.TotalDpsWithQuality>0||props.Armour>0||props.EvasionRating>0||props.EnergyShield>0))
                return new(id,AskState.Insufficient);
            plan?.Toggle();
            var offers=provider.GetRequiredService<TradeService>();
            if(!Current())return new(id,AskState.Manual);
            await offers.SearchItems(item,filters,Current).ConfigureAwait(false);
            if(!Current())return new(id,AskState.TimedOut);
            if(offers.ResultError!=null||offers.ItemTradeResult?.Result==null)return new(id,AskState.Failed);
            if(offers.TradeItems.Count==0)return new(id,offers.ItemTradeResult.Result.Count==0?AskState.NoMatches:AskState.Failed);
            var card=AskEvidence.Read(item,adjusted,offers,DateTimeOffset.UtcNow);
            if(card==null)return new(id,AskState.Manual);
            return card.Quick(id);
        }catch(global::Sidekick.Common.Exceptions.UnparsableException){return new(id,AskState.Manual,Reason:AskReason.CheckItem);}
        catch(Exception){return new(id,AskState.Failed);}
        finally{Volatile.Write(ref occupied,0);}
    }
}
