using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Sidekick.Apis.Poe.Trade;
using Sidekick.Apis.Poe.Trade.Filters;
using Sidekick.Common.Exceptions;
using Sidekick.Game.Parser;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Properties;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Game.Providers;
using Sidekick.Game.Providers.Languages;
using Sidekick.Modules.Items.FacetLink;

internal static partial class Check
{
    // The stock scan is deliberately a separate process from the final paired check.
    // Neither mode is permitted to send a trade request.
    static async Task Catalogue(IServiceProvider services,string[] args){
        await InitializeParser(services);
        bool stock=args[0]=="--stock-uniques";
        var rows=args.Length==1?PairedItems.Entries.ToArray():
            JsonSerializer.Deserialize<UniqueKey[]>(File.ReadAllText(args[1]))!;
        var parser=services.GetRequiredService<ItemParser>();
        var definitions=services.GetRequiredService<ItemDefinitionProvider>().Definitions;
        var original=definitions.ToArray();
        var leagues=services.GetRequiredService<LeagueProvider>();
        typeof(LeagueProvider).GetProperty("Current")!.SetValue(leagues,
            new Sidekick.Game.Leagues.League{Id="Offline",Text="Offline",Game=Sidekick.Game.GameType.Poe2});
        using var capture=new CaptureTradeRequest();
        var api=new ItemTradeService(NullLogger<ItemTradeService>.Instance,
            services.GetRequiredService<ICurrentGameLanguage>(),capture,leagues);
        var missing=new List<int>();
        int unreadable=0,incorrect=0;
        static string Header(UniqueKey row)=>$"Item Class: {row.Class}\r\nRarity: Unique\r\n{row.Name}\r\n{row.Base}\r\n--------\r\nItem Level: 82";
        async Task<bool> CorrectRequest(Item item,UniqueKey row){
            var fields=await SmartSearch.Build(item,services.GetRequiredService<PropertyParser>(),
                services.GetRequiredService<StatParser>(),services.GetRequiredService<PseudoParser>(),services.GetRequiredService<TradeFilterParser>(),
                services.GetRequiredService<Sidekick.Common.Settings.ISettingsService>());
            capture.Body=null;
            await api.Search(item,fields);
            using var message=JsonDocument.Parse(capture.Body??throw new InvalidDataException("No native request"));
            var query=message.RootElement.GetProperty("query");
            return query.TryGetProperty("name",out var name)&&name.ValueKind==JsonValueKind.String&&name.GetString()==row.Name&&
                   query.TryGetProperty("type",out var type)&&type.ValueKind==JsonValueKind.String&&type.GetString()==row.Base;
        }
        var supplements=stock?null:PairedItems.Entries.ToDictionary(x=>(x.Name,x.Base));
        for(int i=0;i<rows.Length;i++){
            var row=rows[i];
            Item item;
            try{item=stock?parser.ParseItem(Header(row)):await PairedItems.Parse(services,Header(row));}
            catch(UnparsableException)when(stock){unreadable++;missing.Add(i);continue;}
            if(supplements!=null&&supplements.TryGetValue((row.Name,row.Base),out var entry)&&entry.DetailsId is {} slug&&
                (item.InvariantDefinition?.NinjaStashItems is not [var price]||price.Name!=row.Name||price.BaseType!=row.Base||
                 price.DetailsId!=slug||!price.Active))throw new InvalidDataException($"Wrong price lookup for {row.Name} {row.Base}.");
            if(!PairedItems.Exact(item,row)||!await CorrectRequest(item,row)){
                if(!stock)throw new InvalidDataException($"Unique comparison mismatch: {row.Name} / {row.Base} / {item.TradeItem?.Type} / {item.TradeItem?.Category} / {item.ItemClass?.Name}");
                incorrect++;missing.Add(i);
            }
        }
        if(stock){
            using var output=new FileStream(args[1]+".scan",FileMode.CreateNew,FileAccess.Write);
            JsonSerializer.Serialize(output,new{unreadable,incorrect,missing});
            Console.WriteLine($"Native unique scan: {rows.Length} checked, {unreadable} unreadable, {incorrect} incorrect.");
            return;
        }

        var gate=new UniqueKey("Gatecrasher","Sturdy Crossbow","Crossbows","weapon");
        // Reconstructed from visible rolls, using the client's English stat spellings.
        const string copy="""
            Item Class: Crossbows
            Rarity: Unique
            Gatecrasher
            Sturdy Crossbow
            --------
            Physical Damage: 12-66 (augmented)
            Critical Hit Chance: 5.00%
            Attacks per Second: 1.45
            Reload Time: 0.70 (augmented)
            --------
            Requires: Level 10, 13 Str, 13 Dex
            --------
            Grants Skill: Level 19 Kinetic Overload
            --------
            Adds 1 to 41 Physical Damage
            7% increased Reload speed
            Loads 2 additional bolts
            +25% to Block chance
            Physical Damage from Hits also Contributes to Shock Chance
            """;
        var observed=await PairedItems.Parse(services,copy.ReplaceLineEndings("\r\n"));
        if(!PairedItems.Exact(observed,gate)||observed.Stats.Count<5||!await CorrectRequest(observed,gate))
            throw new InvalidDataException($"Gatecrasher lost its identity or properties ({string.Join(" | ",observed.Stats.Select(s=>s.Text))}).");
        foreach(var row in new[]{gate with{Class="Rings"},gate with{Name="Gatecrashers"},gate with{Base="Makeshift Crossbow"}}){
            try{
                var other=await PairedItems.Parse(services,Header(row));
                if(supplements!.ContainsKey((gate.Name,gate.Base))&&other.TradeItem?.Name==gate.Name)
                    throw new InvalidDataException("Incorrect unique header accepted.");
            }catch(UnparsableException){}
        }
        if(ManualUnique.SearchPage("Conquerors of Wraeclast").AbsoluteUri!="https://pathofexile2.com/trade/search/poe2/Conquerors%20of%20Wraeclast"||
           ManualUnique.SearchPage("HC A&B?").AbsoluteUri!="https://pathofexile2.com/trade/search/poe2/HC%20A%26B%3F"||
           ManualUnique.SearchPage(null).AbsoluteUri!="https://pathofexile2.com/trade"||
           ManualUnique.SearchPage("../bad").AbsoluteUri!="https://pathofexile2.com/trade")
            throw new InvalidDataException("Incorrect league or manual search destination.");
        var manual=await PairedItems.Editor(services,Header(gate with{Name="Unknown Crossbow QA"}));
        if(manual is not (null,{Name:"Unknown Crossbow QA",Base:"Sturdy Crossbow"}))
            throw new InvalidDataException("Missing item identity fallback.");
        var opened=new List<Uri>();
        var registry=new ServiceCollection();
        registry.AddLogging().AddSingleton(leagues);
        registry.AddSingleton(Fake.For<Sidekick.Common.Platform.IBrowserProvider>((method,parameters)=>{
            if(method!="OpenUri"||parameters is not [Uri destination])throw new Exception("Invalid browser operation.");
            opened.Add(destination);
            return null;
        }));
        await using(var isolated=registry.BuildServiceProvider())
        await using(var renderer=new ClickRenderer(isolated)){
            await renderer.Dispatcher.InvokeAsync(async ()=>{
                await renderer.OpenUnknown(manual.Manual);
                if(opened.Count>0||!renderer.Caption.Contains(gate.Base))throw new InvalidDataException("Unsafe manual route.");
                await renderer.Click();
                if(opened.Count!=1||opened[0].AbsoluteUri!="https://pathofexile2.com/trade/search/poe2/Offline")
                    throw new InvalidDataException("Manual search did not use the selected league.");
            });
        }
        var currency=await PairedItems.Parse(services,"Item Class: Stackable Currency\r\nRarity: Currency\r\nLegacy of Gatecrasher\r\n--------\r\nStack Size: 1/10");
        if(currency.Definition.Name!="Legacy of Gatecrasher"||currency.TradeItem?.Name=="Gatecrasher")
            throw new InvalidDataException("Confused a currency with its unique.");
        var corrupt=await PairedItems.Parse(services,Header(gate)+"\r\n--------\r\nCorrupted");
        if(supplements!.ContainsKey((gate.Name,gate.Base))&&corrupt.Definition.NinjaStashItems?.Count>0)
            throw new InvalidDataException("Uncorrupted reference reused on corrupted item.");
        var rare=await PairedItems.Parse(services,Header(gate).Replace("Rarity: Unique","Rarity: Rare"));
        if(rare.TradeItem?.IsUnique==true)throw new InvalidDataException("Rare promoted to unique.");
        if(!definitions.SequenceEqual(original))throw new InvalidDataException("Modified the publisher's global definitions.");
        Console.WriteLine($"Verified {rows.Length} exact unique trade requests offline, including native checks for Gatecrasher and negative controls.");
    }
}
