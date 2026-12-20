"""Create a reproducible work copy of the publisher's item module. Preserve the pristine checkout."""
from pathlib import Path
import json,shutil,hashlib,sys
root=Path(__file__).resolve().parents[1]
src=root/'Vendor/Source'
dest=root/'Build/Module'
plugin=root/'Plugin'
sdk=root/'Vendor/sdk'
stock=root/'Vendor/Stock/current'
tag='dec0a3a53fb91aba5a35e99f4fb8b2e4755c6a77'
manifest=json.loads((root.parent/'Research/side-tree.json').read_text('utf-8-sig'))
# Compare the compiled subset, not the revision of unrelated platform files.
inputs=sorted(x['path']+':'+x['sha'] for x in manifest['tree'] if x['type']=='blob'
    and x['path'].startswith(('src/Sidekick.Modules.Items/','src/Sidekick.Localization.Generators/')))
verified=json.loads((root/'Verification/Upstream.json').read_text('utf-8'))
assert verified['sha']==tag and verified['verification'] and verified['reason']=='valid'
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
    extra=dest/'FacetLink'
    extra.mkdir(exist_ok=True)
    for p in plugin.iterdir():
        if p.suffix in ('.cs','.razor'):
            shutil.copyfile(p,extra/p.name)
    shutil.copyfile(root.parent/'Source/LinkWire.cs',extra/'LinkWire.cs')
    shutil.copyfile(root.parent/'Source/EffectiveStats.cs',extra/'EffectiveStats.cs')
    shutil.copyfile(root.parent/'Source/PairControl.cs',extra/'PairControl.cs')
    edit('Keybinds/PriceCheckItemKeybindHandler.cs','await settingsService.GetStringAsync(SettingKeys.KeyOpenPriceCheck)',
         'FacetLink.FacetSession.DesktopKeys?.Full ?? await settingsService.GetStringAsync(SettingKeys.KeyOpenPriceCheck)')
    edit('StartupExtensions.cs','        services.AddSidekickInputHandler<PriceCheckItemKeybindHandler>();',
         '''        services.AddSidekickInputHandler<PriceCheckItemKeybindHandler>();
        if (FacetLink.FacetSession.Connected)
        {
            FacetLink.PairedUpdates.Register(services);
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
    # Pass a stable string, not a mutable Task parameter. Otherwise Blazor may
    # rebuild the native filter list on an unrelated render of the outer tabs.
    edit('ItemOverlay.razor','<FiltersComponent/>','<FiltersComponent FacetText="@(ItemText.DecodeBase64Url())" />')
    # Tie a read-only snapshot of selected stats to the result object. Keep all
    # publisher search and pagination calls intact. A clear invalidates its token.
    svc='Trade/TradeService.cs'
    edit(svc,'    public event Action? Changed;', '''    public event Action? Changed;
    internal FacetLink.AskSearch? FacetSearch { get; private set; }''')
    edit(svc,'        ItemTradeResult = null;', '        FacetSearch = null;\n        ItemTradeResult = null;')
    edit(svc,'        ItemTradeResult = await itemTradeService.Search(item, filters);',
        '''        var owner = TradeItems;
        var submitted = FacetLink.AskSearch.Capture(item, filters);
        ItemTradeResult = await itemTradeService.Search(item, filters);
        if (ReferenceEquals(owner, TradeItems))
            FacetSearch = submitted?.Bind(ItemTradeResult);''')
    filt='Trade/Filters/FiltersComponent.razor'
    edit(filt,'@using Sidekick.Apis.Poe.Trade.Filters','@using Sidekick.Modules.Items.FacetLink\n@using Sidekick.Apis.Poe.Trade.Filters')
    edit(filt,'        <div class="flex items-center text-center px-2 pb-2 pt-1 gap-2">',
        '''        @if (facetReady && FacetReply != null)
        {
            <FacetSelection @key="facetInstance" Reply="FacetReply" Filters="Filters" Item="Item" Edited="FacetEdited"/>
        }
        <div class="flex items-center text-center px-2 pb-2 pt-1 gap-2">''')
    edit(filt,'    private List<TradeFilter> Filters { get; set; } = [];','''    private List<TradeFilter> Filters { get; set; } = [];
    [Parameter] public string? FacetText { get; set; }
    private Task<global::FacetLink.Brief>? FacetReply => FacetSession.Inbox.Find(FacetText)?.Reply;
    private bool facetReady;
    private int facetInstance, facetRevision;
    private void FacetEdited() => facetRevision++;''')
    edit(filt,'        Filters.Clear();','        facetReady = false;\n        Filters.Clear();')
    edit(filt,'        TradeService.Clear();','        TradeService.Clear();\n        facetInstance++;\n        facetReady = true;')
    edit(filt,'$"{Item.Id}_filter_{index}"','$"{Item.Id}_filter_{index}_{facetRevision}"')
    edit(filt,'        StateHasChanged();','        facetInstance++;\n        StateHasChanged();')
    # Produce a fresh set of filters for each copy. Take a single-use ticket
    # before any automatic submission. Editing/resetting never earns a ticket.
    edit(filt,'@if (Item.Definition.SupportsTrade)','@if (Item.Definition.SupportsTrade && facetReady)')
    edit(filt,'Edited="FacetEdited"/>','Edited="FacetEdited" InitialPlan="facetPlan"/>')
    edit(filt,'@code {','@implements IDisposable\n@code {')
    edit(filt,'    private int facetInstance, facetRevision;', '''    private int facetInstance, facetRevision, facetGeneration;
    private StatPlan? facetPlan;
    private Guid? renderedItem;
    private bool facetDisposed;
    public void Dispose(){ facetDisposed = true; facetGeneration++; }''')
    source=(dest/filt).read_text('utf-8')
    start=source.index('        facetReady = false;')
    end=source.index('        await base.OnParametersSetAsync();',start)
    edit(filt,source[start:end],'''        if (facetDisposed || renderedItem == Item.Id) return;
        renderedItem = Item.Id;
        var generation = ++facetGeneration;
        var subject = Item;
        var job = FacetSession.Inbox.Find(FacetText);
        bool Visible() => !facetDisposed && generation == facetGeneration && subject == Item;
        facetReady = false;
        facetPlan = null;
        TradeService.Clear();
        var fields = await SmartSearch.Build(subject, PropertyParser, StatParser, PseudoParser, TradeFilterParser);
        if (!Visible()) return;
        var run = false;
        if (job != null && FacetSession.Inbox.Current(job))
        {
            var brief = await job.Reply;
            if (!Visible()) return;
            try
            {
                if (FacetSession.Inbox.Current(job) && job.Claim() &&
                    SmartSearch.Prepare(subject, fields, brief, out _, out var selection))
                {
                    facetPlan = selection;
                    facetPlan?.Toggle();
                    run = true;
                }
            }
            catch (Exception)
            {
                if (facetPlan?.Applied == true) facetPlan.Toggle();
                facetPlan = null;
            }
        }
        Filters = fields;
        facetInstance++;
        facetReady = true;
        if (run && job != null && Visible() && FacetSession.Inbox.Current(job))
            await TradeService.SearchItems(subject, fields, () => Visible() && FacetSession.Inbox.Current(job));

''')
    edit(filt,'        facetInstance++;\n        StateHasChanged();','        facetPlan = null;\n        TradeService.Clear();\n        facetInstance++;\n        StateHasChanged();')
    # Preserve the public Sidekick entry point. Tie both awaits to the current
    # result list so a late search or fetch cannot affect another item's view.
    edit(svc,'    public void Clear()\n    {','''    public void Clear() => Clear(false);

    private void Clear(bool loading)
    {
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
        var submitted = FacetLink.AskSearch.Capture(item, filters);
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
            ResultError = "Search failed. Check the connection or request limits.";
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
            TradeItems.AddRange(result);''')
    edit(svc,'        catch (SidekickException e)\n        {\n            ResultError = e.Message;\n        }','''        catch (Exception e)
        {
            if (!ReferenceEquals(owner, TradeItems)) return;
            ResultError = e is SidekickException ? e.Message : "Listings could not be loaded.";
        }''')
    edit('Trade/TradeResult.razor','else if (TradeService.ItemTradeResult == null)','''else if (TradeService.ItemTradeResult == null && TradeService.ResultError != null)
{
    <AlertError>@TradeService.ResultError</AlertError>
}
else if (TradeService.ItemTradeResult == null)''')
    edit('Trade/Items/ItemsResult.razor','else if (!FullyLoaded)','else if (!FullyLoaded && TradeService.ResultError == null)')
print('Pinned source ready.',dest)
