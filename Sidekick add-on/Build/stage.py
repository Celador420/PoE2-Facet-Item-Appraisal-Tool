"""Create a reproducible work copy of the publisher's item module. Preserve the pristine checkout."""
from pathlib import Path
import json,shutil,hashlib,sys
root=Path(__file__).resolve().parents[1]
src=root/'Vendor/Source'
dest=root/'Build/Module'
plugin=root/'Plugin'
sdk=root/'Vendor/sdk'
stock=root/'Vendor/Stock/current'
tag='43687217a31059adf127b0364c849af61951a457'
manifest=json.loads((root.parent/'Research/side-tree.json').read_text('utf-8-sig'))
# Compare the compiled subset, not the revision of unrelated platform files.
inputs=sorted(x['path']+':'+x['sha'] for x in manifest['tree'] if x['type']=='blob'
    and x['path'].startswith(('src/Sidekick.Modules.Items/','src/Sidekick.Localization.Generators/')))
verified=json.loads((root/'Verification/Upstream.json').read_text('utf-8'))
sys.path.insert(0,str(root.parent/'Build/Partner'))
from partner_trust import trusted
if verified['sha']!=tag or not trusted(verified,json.loads((root/'Verification/Publisher.json').read_text('utf-8'))):
    raise RuntimeError('Unverified Sidekick source')
assert inputs and hashlib.sha256('\n'.join(inputs).encode()).hexdigest()==verified['inputs']
for item in manifest['tree']:
    if item['type']!='blob' or not item['path'].startswith(('src/Sidekick.Modules.Items/','src/Sidekick.Localization.Generators/')):continue
    data=(src/item['path']).read_bytes()
    assert hashlib.sha1(f'blob {len(data)}\0'.encode()+data).hexdigest()==item['sha']
    if item['path'].startswith('src/Sidekick.Modules.Items/') and not item['path'].endswith('.csproj'):
        target=dest/Path(item['path']).relative_to('src/Sidekick.Modules.Items')
        target.parent.mkdir(exist_ok=True,parents=True)
        if not target.exists() or target.read_bytes()!=data:target.write_bytes(data)
shutil.copyfile(root/'Build/Module.csproj.template',dest/'Sidekick.Modules.Items.csproj')
def edit(file,old,new):
    p=dest/file
    s=p.read_text('utf-8-sig')
    assert s.count(old)==1,(file,old)
    p.write_text(s.replace(old,new),encoding='utf-8')
if '--baseline' not in sys.argv:
    # Keep Sidekick's authentication service and storage. Replace just the
    # status component lifecycle with SessionStatus.cs after reviewing its source.
    login='Authentication/AuthenticationStatus.razor'
    original=(dest/login).read_text('utf-8-sig')
    body=original[original.index('@code {'):]
    assert hashlib.sha256(body.encode()).hexdigest()=='999d499869e3e7822f6582c751786c8fd68cece2aa845539e1f9cafc2d145a98','Review authentication status'
    edit(login,body,'')
    edit('Authentication/AuthenticationResources.resx','Click to log in with your Path of Exile account.',
        'Optional. Sign in with Path of Exile to use more filters per search. Updates keep this Windows profile. Sign in again when the session expires.')
    edit(login,'Class="text-neutral-400! text-sm!">','Class="text-teal-300! text-sm!">')
    edit(login,'@UiResources.Unauthenticated','@(UiResources.Unauthenticated.ToString() == "Unauthenticated" ? (expired ? "Session expired · Sign in" : "Sign in for more filters") : UiResources.Unauthenticated.ToString())')
    edit(login,'bg-neutral-500','bg-teal-400')
    edit(login,'<div class="flex flex-nowrap items-center gap-2">','<div class="flex flex-nowrap items-center gap-2" title="@ExpiryHint">')
    edit(login,'@UiResources.Authenticated (@TokenRemainingString)','@UiResources.Authenticated@TokenRemainingString')
    for colour,indent in (('green-600',20),('teal-300',24)):
        style='Class="text-'+colour+'! text-sm!">'
        edit(login,'OnClick="() => AuthenticationService.Authenticate(true)"\n'+' '*indent+style,'OnClick="SignIn" '+style)
    edit(login,'<ButtonLink OnClick="() => AuthenticationService.Authenticate(true)"\n                    Class="text-blue-600! text-sm!">\n            @UiResources.Authenticating\n        </ButtonLink>',
        '<span class="text-blue-600 text-sm">@UiResources.Authenticating</span>')
    edit('Trade/Filters/Types/StatFilterComponent.razor',
        '<div class="flex flex-col items-end justify-between gap-0.5">',
        '<div class="flex flex-col items-end justify-between gap-0.5" title="@FacetLink.TradeRows.RangeHint(Filter)">')
    # The first number is from the item. The second is Sidekick's projection.
    for kind in ('Int','Double'):
        display='' if kind=='Int' else '.ToString("0.00", CultureInfo.InvariantCulture)'
        more='Filter.Value != Filter.OriginalValue' if kind=='Int' else 'Math.Abs(Filter.Value - Filter.OriginalValue) > 0.001'
        value='{Filter.ValuePrefix}{Filter.Value'+display+'}{Filter.ValueSuffix}'
        current=value.replace('Filter.Value'+display+'}', 'Filter.OriginalValue'+display+'}')
        edit(f'Trade/Filters/Types/{kind}PropertyFilterComponent.razor',
            'Value="@($"'+value+'")"\n',
            'Value="@('+more+' && Filter.OriginalValue > 0 ? $"'+current+' → '+value+' (20%)" : $"'+value+'")"\n')
    damage='Trade/Filters/Types/WeaponDamagePropertyFilterComponent.razor'
    edit(damage,'Value="@Item.Properties.PhysicalDamageWithQuality.ToDisplayString()"\n',
        'Value="@(Item.Properties.PhysicalDamageWithQuality.ToDisplayString() != Item.Properties.PhysicalDamage.ToDisplayString() && Filter.OriginalValue > 0 ? $"{Item.Properties.PhysicalDamage.ToDisplayString()} → {Item.Properties.PhysicalDamageWithQuality.ToDisplayString()} (20%)" : Item.Properties.PhysicalDamageWithQuality.ToDisplayString())"\n')
    # Replace only the reviewed lifecycle methods. Require a review if an
    # upstream release changes the fetch or its initialization semantics.
    def source_view(file,digest,name,body):
        src_text=(dest/file).read_text('utf-8-sig')
        before=src_text[src_text.index('    protected override async Task On'):src_text.rindex('\n}')]
        assert hashlib.sha256(before.encode()).hexdigest()==digest,('Review price reader',file)
        edit(file,'@code {','@inject IServiceProvider PriceServices\n@code {')
        edit(file,'\n    else if (','\n    else if (Unavailable)\n    {\n        <AlertInfo Flat="true">'+name+' temporarily unavailable. Check the item again later.</AlertInfo>\n    }\n    else if (')
        edit(file,before,'''    private FacetLink.PriceReads? prices;
    private bool Unavailable;
    protected override async Task OnParametersSetAsync()
    {
        var captured=Item;
        var league=FacetLink.PriceReads.League(PriceServices);
        var view=FacetLink.PriceReads.For(captured,league);
        if(ReferenceEquals(prices,view))return;
        prices=view;
        bool Current()=>ReferenceEquals(prices,view)&&view.Current&&ReferenceEquals(Item,captured)&&
            FacetLink.PriceReads.League(PriceServices)==league;
        Loading=true;
        Unavailable=false;
        try
        {
'''+body+'''
        }
        finally
        {
            if(ReferenceEquals(prices,view)){Loading=false;if(!Current())Unavailable=true;}
        }
    }''')
    ninja='PoeNinja/PoeNinjaResults.razor'
    source_view(ninja,'d50894846285aa27f7668a03cc81d31ba6792d1cc3b0bb47fd3b1e687be16b5e','poe.ninja','''            Currencies=[];
            Stashes=[];
            if(captured.InvariantDefinition?.NinjaExchangeItems is { Count: > 0 })
            {
                var found=await view.Exchange(()=>NinjaExchangeProvider.GetInfo(captured));
                if(!Current())return;
                Unavailable=found==null;
                Currencies=found??[];
            }
            else if(captured.InvariantDefinition?.NinjaStashItems is { Count: > 0 })
            {
                var found=await view.Stash(()=>NinjaStashProvider.GetInfo(captured));
                if(!Current())return;
                Unavailable=found==null;
                Stashes=found??[];
            }''')
    scout='Poe2Scout/Poe2ScoutResult.razor'
    source_view(scout,'4db3b872a6b412bc4dcb005840045015b87c7a74c84ccbeee80e3ea102d1b9d1','Poe2Scout','''            Results=null;
            var found=await view.Scout(()=>ScoutHistoryProvider.GetHistories(captured));
            if(!Current())return;
            Unavailable=found==null;
            Results=found;''')
    for file,component,field in ((ninja,'PoeNinjaCurrencyPanel','currency'),(ninja,'PoeNinjaStashPanel','stash'),
                                  (scout,'Poe2ScoutCurrencyPanel','result'),(scout,'Poe2ScoutStashPanel','result')):
        edit(file,'<'+component+' ','<'+component+' @key="'+field+'" ')
    # History is returned in ascending order. Select one observation per
    # market for the value AND quantity. Use the same instant for the label.
    panel='Poe2Scout/Poe2ScoutCurrencyPanel.razor'
    for unit in ('Exalted','Chaos','Divine'):
        edit(panel,'@if ('+unit+'Value != null)','@if ('+unit+'Value is > 0)')
        for field in ('Price','Quantity'):
            edit(panel,f'History.{unit}?.FirstOrDefault()?.{field}',f'FacetLink.ExchangeFeed.Latest(History.{unit})?.{field}')
    edit(panel,'''        LastLog = Logs?.LastOrDefault();

        Logs = History.Divine;
        Logs ??= History.Chaos;
        Logs ??= History.Exalted;''','''        Logs = new[] {History.Exalted, History.Chaos, History.Divine}.FirstOrDefault(x=>x is {Count:>0});
        LastLog = FacetLink.ExchangeFeed.Latest(Logs);''')
    for unit in ('Exalted','Chaos','Divine'):
        edit('Poe2Scout/Poe2ScoutWebsite.razor',f'History?.{unit}?.LastOrDefault()',f'FacetLink.ExchangeFeed.Latest(History?.{unit})')
    edit('PoeNinja/PoeNinjaCurrencyPanel.razor','var trade in Currency.Trades)','var trade in Currency.Trades.Where(x=>x.Value>0))')
    for tag in ('Heading2','Heading3'):
        edit('Components/PriceDisplay.razor','<'+tag+'>@Value.ToString("0.##")','<'+tag+'>@(Value is >0 and <0.005m ? "<0.01" : Value.ToString("0.##"))')
    extra=dest/'FacetLink'
    extra.mkdir(exist_ok=True)
    for p in plugin.iterdir():
        if p.suffix in ('.cs','.razor'):
            shutil.copyfile(p,extra/p.name)
    shutil.copyfile(root.parent/'Source/LinkWire.cs',extra/'LinkWire.cs')
    shutil.copyfile(root.parent/'Source/MapRolls.cs',extra/'MapRolls.cs')
    shutil.copyfile(root.parent/'Source/MapAsks.cs',extra/'MapAsks.cs')
    # Trade rows and advanced copies must use the same checked affix pools.
    folder=root.parent/'Catalogues/Data'
    raw=(folder/'crafting.json').read_bytes()
    if hashlib.sha256(raw).hexdigest()!=json.loads((folder/'manifest.json').read_text('utf-8-sig'))['catalogues']['crafting.json']:
        raise ValueError('Map catalogue hash mismatch')
    book=json.loads(raw)
    pools={base:[dict(book['mods'][k],id=k) for k in book['pools'][b['pool']]]
           for base,b in book['bases'].items()
           if b['slot']=='Tablet' or base in ('Waystone (Tier 15)','Waystone (Tier 16)')}
    (dest/'MapPools.json').write_text(json.dumps(pools,separators=(',',':'),sort_keys=True),encoding='utf-8')
    shutil.copyfile(root.parent/'Source/TradeFamily.cs',extra/'TradeFamily.cs')
    shutil.copyfile(root.parent/'Source/Reduction.cs',extra/'Reduction.cs')
    # Both modules use the same verified English trade dictionary. Emit
    # only checked identifiers and simple, independently matched English labels.
    import re
    def reduction_table():
        en=stock/'_data/poe2/en'
        terms=json.loads((en/'trade-stats.json').read_text('utf-8-sig'))
        definitions=json.loads((en/'stats.json').read_text('utf-8-sig'))
        keys={v for d in definitions if ' reduced ' in d['text'].lower() for v in (d.get('tradeIds') or [])}
        signs={}
        labels={}
        for term in terms:
            tid=term['id']
            if tid not in keys:continue
            if not re.fullmatch(r'(?:[a-z]+\.stat_[0-9]+|pseudo\.pseudo_[a-z_]+)',tid):
                raise ValueError('Review new reduction filter syntax')
            label=term['text'].lower()
            labels.setdefault(tid,set()).add(label)
            signs.setdefault(tid,set()).update(sign for word,sign in [(' reduced ',1),(' increased ',-1)] if word in label)
        if any(len(s)>1 for s in signs.values()) or len(signs)<1000 or signs.keys()!=keys:
            raise ValueError('Conflicting or incomplete trade filter direction data')
        result='// Generated from the pinned Sidekick PoE 2 trade inputs.\nnamespace FacetLink;\ninternal static partial class Reduction {\n'
        for name,value in [('Direct',1),('Inverse',-1)]:
            entries=sorted(k for k in signs if value in signs[k])
            result+='    private static readonly System.Collections.Generic.HashSet<string> '+name+' = [\n'
            result+=''.join('        "'+k+'",\n' for k in entries)+'    ];\n'
        # Some fuzzy matches are exact except for case and the sign. Bind both
        # the wording and every candidate ID. The same ID can otherwise turn a
        # player's ailment duration into a filter for their beasts or vice versa.
        pairs=set()
        for d in definitions:
            text=d['text'].lower()
            ids=d.get('tradeIds') or []
            if not d.get('matchedFuzzily') or not ids or not re.fullmatch(r'#% reduced [a-z ]+',text):continue
            if all(labels.get(i) in ({text},{text.replace(' reduced ',' increased ')}) for i in ids):
                pairs.update(i+'|'+text for i in ids)
        result+='    private static readonly System.Collections.Generic.HashSet<string> ExactWording = [\n'
        result+=''.join('        "'+k+'",\n' for k in sorted(pairs))+'    ];\n'
        return result+'}\n'
    rules=reduction_table()
    for path in (root.parent/'Source',extra):
        (path/'ReductionTable.g.cs').write_text(rules,encoding='utf-8',newline='\n')
    shutil.copyfile(root.parent/'Source/EffectiveStats.cs',extra/'EffectiveStats.cs')
    shutil.copyfile(root.parent/'Source/PairControl.cs',extra/'PairControl.cs')
    edit('Keybinds/PriceCheckItemKeybindHandler.cs','await settingsService.GetStringAsync(SettingKeys.KeyOpenPriceCheck)',
         'FacetLink.FacetSession.DesktopKeys?.Full ?? await settingsService.GetStringAsync(SettingKeys.KeyOpenPriceCheck)')
    edit('StartupExtensions.cs','        services.AddSidekickInputHandler<PriceCheckItemKeybindHandler>();',
         '''        services.AddSidekickInputHandler<PriceCheckItemKeybindHandler>();
        if (FacetLink.FacetSession.Connected)
        {
            FacetLink.PairedUpdates.Register(services);
            FacetLink.TradeFailure.Register(services);
            services.AddSidekickInputHandler<FacetLink.QuickCheckKeybindHandler>();
        }''')
    edit('Keybinds/PriceCheckItemKeybindHandler.cs','    private int isFocusingGame;',
         '''    private int isFocusingGame;
    internal Func<nint> GameWindow { get; init; } = FacetLink.FacetSession.Game;''')
    edit('Keybinds/PriceCheckItemKeybindHandler.cs','        var text = await clipboardProvider.Copy();',
         '''        var facetWindow = GameWindow();
        if (facetWindow == 0 && keybind is "Mouse 4" or "Mouse 5") return;
        // One detailed copy for the paired PoE 2 check. Preserve stock behavior elsewhere.
        var text = facetWindow != 0 ? await clipboardProvider.Copy(withAlt: true) : await clipboardProvider.Copy();
        if (facetWindow != 0 && (GameWindow() != facetWindow || !processProvider.IsPathOfExileInFocus))
        {
            FacetLink.FacetSession.Offer(facetWindow, null);
            return;
        }
        FacetLink.FacetSession.Offer(facetWindow, text);
        if (facetWindow != 0 && string.IsNullOrEmpty(text)) return;''')
    edit('ItemOverlay.razor','                    </div>\n\n                    @switch (TabList?.SelectedTab)',
         '''                    </div>
                    @if (FacetLink.FacetSession.Inbox.Find(ItemText.DecodeBase64Url()) is { } appraisal)
                    {
                        <FacetBrief @key="appraisal" Reply="appraisal.Reply" Subject="Item" Offers="TradeService" />
                    }

                    @switch (TabList?.SelectedTab)''')
    edit('ItemOverlay.razor','@using Sidekick.Apis.Poe.Trade.Clients','@using Sidekick.Apis.Poe.Trade.Clients\n@using Sidekick.Modules.Items.FacetLink')
    # Forward the local read for the optional button only. Filter state is keyed
    # on the parsed item, so completion and rerenders cannot replace user edits.
    edit('ItemOverlay.razor','@inject ItemParser ItemParser','@inject IServiceProvider FacetProvider')
    edit('ItemOverlay.razor','        Item = ItemParser.ParseItem(itemText);','''        var requested = ItemText;
        var view = await PairedItems.Editor(FacetProvider, itemText);
        if (requested != ItemText) return;
        ManualIdentity = view.Manual;
        Item = view.Parsed;''')
    edit('ItemOverlay.razor','    private Item? Item { get; set; }','''    private Item? Item { get; set; }
    private UniqueHeader? ManualIdentity { get; set; }''')
    edit('ItemOverlay.razor','    <ChildContent>\n        @if (Item != null)','''    <ChildContent>
        @if (ManualIdentity is { } identity)
        {
            <ManualUnique Identity="identity" />
        }
        else if (Item != null)''')
    edit('ItemOverlay.razor','<FiltersComponent/>','<FiltersComponent FacetReply="@(FacetSession.Inbox.Find(ItemText.DecodeBase64Url())?.Reply)" />')
    # Tie a read-only snapshot of selected stats to the result object. Keep all
    # publisher search and pagination calls intact. A clear invalidates its token.
    svc='Trade/TradeService.cs'
    edit(svc,'    IItemTradeService itemTradeService\n)', '    IItemTradeService itemTradeService,\n    IServiceProvider? facetProvider = null\n)')
    edit(svc,'    public event Action? Changed;', '''    public event Action? Changed;
    internal FacetLink.AskSearch? FacetSearch { get; private set; }
    internal FacetLink.RejectedFilter? Rejected { get; private set; }''')
    edit(svc,'        ItemTradeResult = null;', '        Rejected = null;\n        FacetSearch = null;\n        ItemTradeResult = null;')
    filt='Trade/Filters/FiltersComponent.razor'
    edit(filt,'@using Sidekick.Apis.Poe.Trade.Filters','@using Sidekick.Modules.Items.FacetLink\n@using Sidekick.Apis.Poe.Trade.Filters')
    edit(filt,'        <div class="flex items-center text-center px-2 pb-2 pt-1 gap-2">',
        '''        @if (TradeService.Rejected is { } rejected && rejected.ItemId == Item.Id && rejected.Field.Checked)
        {
            <button type="button" class="mx-2 mb-1 px-2 py-1" style="border:1px solid #d6aa66;border-radius:5px;color:#ffda99"
                    title="@rejected.Label" disabled="@TradeService.IsLoading"
                    @onclick="() => RetryWithout(rejected)">Retry without rejected filter</button>
        }
        @if (FacetReply != null)
        {
            <FacetSelection @key="(facetInstance, FacetReply)" Reply="FacetReply" Filters="Filters" Item="Item" Edited="FacetEdited"/>
        }
        <div class="flex items-center text-center px-2 pb-2 pt-1 gap-2">''')
    # Only manual Search or explicit retry submits the editor. Do not wait for a Facet
    # appraisal or use it to initialise checkboxes. Keep manual edits on rerender.
    edit(filt,'@if (Item.Definition.SupportsTrade)','@if (Item.Definition.SupportsTrade && facetReady)')
    edit(filt,'$"{Item.Id}_filter_{index}"','$"{Item.Id}_filter_{index}_{facetRevision}"')
    edit(filt,'@code {','@implements IDisposable\n@code {')
    edit(filt,'    private List<TradeFilter> Filters { get; set; } = [];','''    private List<TradeFilter> Filters { get; set; } = [];
    [Parameter] public Task<global::FacetLink.Brief>? FacetReply { get; set; }
    private bool facetReady, facetDisposed;
    private int facetInstance, facetRevision, facetGeneration;
    private Guid? renderedItem;
    private void FacetEdited() => facetRevision++;
    private async Task RetryWithout(RejectedFilter rejected)
    {
        if (facetDisposed || !facetReady || TradeService.IsLoading ||
            !ReferenceEquals(TradeService.Rejected, rejected) || !rejected.Remove(Item, Filters)) return;
        facetRevision++;
        await TradeService.SearchItems(Item, Filters);
    }
    public void Dispose(){ facetDisposed = true; facetGeneration++; }''')
    source=(dest/filt).read_text('utf-8')
    start=source.index('        Filters.Clear();')
    end=source.index('        await base.OnParametersSetAsync();',start)
    edit(filt,source[start:end],'''        if (facetDisposed || renderedItem == Item.Id) return;
        renderedItem = Item.Id;
        var generation = ++facetGeneration;
        var subject = Item;
        facetReady = false;
        TradeService.Clear();
        var fields = await SmartSearch.Build(subject, PropertyParser, StatParser, PseudoParser, TradeFilterParser, SettingsService);
        if (facetDisposed || generation != facetGeneration || subject != Item) return;
        StatPlan.OpenEditor(subject, fields);
        Filters = fields;
        facetInstance++;
        facetReady = true;

''')
    edit(filt,'        foreach (var filter in Filters)','''        var generation = facetGeneration;
        var subject = Item;
        foreach (var filter in Filters)''')
    edit(filt,'            await filter.Initialize(Item, SettingsService);','''            await filter.Initialize(subject, SettingsService);
            if (facetDisposed || generation != facetGeneration || subject != Item) return;''')
    edit(filt,'        StateHasChanged();','''        StatPlan.OpenEditor(subject, Filters);
        await TradeRows.InitializeReductions(subject, Filters, SettingsService);
        if (facetDisposed || generation != facetGeneration || subject != Item) return;
        TradeService.Clear();
        facetInstance++;
        facetRevision++;
        StateHasChanged();''')
    # Preserve the public Sidekick entry point. Tie both awaits to the current
    # result list so a late search or fetch cannot affect another item's view.
    edit(svc,'    public void Clear()\n    {','''    internal bool LimitMentionsLogin { get; private set; }
    public void Clear() => Clear(false);

    private void Clear(bool loading)
    {
        LimitMentionsLogin = false;
        IsLoading = loading;''')
    source=(dest/svc).read_text('utf-8')
    start=source.index('    public async Task SearchItems(')
    end=source.index('    public async Task LoadMoreItems(',start)
    edit(svc,source[start:end],'''    public Task SearchItems(Item item, List<TradeFilter> filters)
        => SearchItems(item, filters, null);

    internal async Task SearchItems(Item item, List<TradeFilter> filters, Func<bool>? current)
    {
        if (current?.Invoke() == false) return;
        Clear(true);
        var owner = TradeItems;
        var submitted = FacetLink.AskSearch.Capture(item, filters, current == null ? facetProvider : null);
        using var failure = new FacetLink.TradeFailure();
        try
        {
            var response = await itemTradeService.Search(item, filters);
            if (!ReferenceEquals(owner, TradeItems)) return;
            if (current?.Invoke() == false) { Clear(); return; }
            if (response?.Result == null || string.IsNullOrWhiteSpace(response.Id))
            {
                ResultError = "No response from trade. Check the connection or request limits.";
            }
            else
            {
                ItemTradeResult = response;
                FacetSearch = submitted?.Bind(response);
                IsLoading = false;
                await LoadMoreItems(item.Game);
            }
        }
        catch (Exception)
        {
            if (!ReferenceEquals(owner, TradeItems)) return;
            if (current == null)
                Rejected = FacetLink.RejectedFilter.Match(item, filters, failure.UnknownId);
            LimitMentionsLogin = failure.TooComplex && failure.LoginHelps;
            ResultError = failure.Describe(Rejected, filters);
        }
        if (!ReferenceEquals(owner, TradeItems)) return;
        if (current?.Invoke() == false) { Clear(); return; }
        IsLoading = false;
        Changed?.Invoke();
    }

''')
    edit(svc,'        var ids = ItemTradeResult.Result.Skip(TradeItems.Count).Take(10).ToList();','''        var owner = TradeItems;
        var ids = ItemTradeResult.Result.Skip(TradeItems.Count).Take(10).ToList();''')
    edit(svc,'            TradeItems.AddRange(result);','''            if (!ReferenceEquals(owner, TradeItems)) return;
            if (result.Count == 0) ResultError = "Listings could not be loaded. Search again later.";
            else FacetLink.MapBook.RecordPage(facetProvider, FacetSearch, ItemTradeResult, ids, result);
            TradeItems.AddRange(result);''')
    edit(svc,'        catch (SidekickException e)\n        {\n            ResultError = e.Message;\n        }','''        catch (Exception e)
        {
            if (!ReferenceEquals(owner, TradeItems)) return;
            ResultError = e is SidekickException ? e.Message : "Listings could not be loaded.";
        }''')
    edit('Trade/TradeResult.razor','else if (TradeService.ItemTradeResult == null)','''else if (TradeService.ItemTradeResult == null && TradeService.ResultError != null)
{
    <AlertError>@TradeService.ResultError@if (TradeService.LimitMentionsLogin)
        {
            <Sidekick.Modules.Items.FacetLink.FilterLoginHint />
        }
    </AlertError>
}
else if (TradeService.ItemTradeResult == null)''')
    edit('Trade/Items/ItemsResult.razor','else if (!FullyLoaded)','else if (!FullyLoaded && TradeService.ResultError == null)')
print('Pinned source ready.',dest)
