using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Sidekick.Common.Exceptions;
using Sidekick.Common.Settings;
using Sidekick.Game;
using Sidekick.Game.ItemDefinitions;
using Sidekick.Game.Ninja;
using Sidekick.Game.Parser;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Providers;
using Sidekick.Game.Providers.Languages;

namespace Sidekick.Modules.Items.FacetLink;

// Only the checked, exact English header is supplemental. Properties, rolls,
// trade filters and the outgoing query still belong to Sidekick.
internal sealed record UniqueKey(string Name,string Base,string Class,string Category,string? DetailsId=null);

public sealed record UniqueHeader(string Name,string Base,string Class);

internal static class PairedItems
{
    private static readonly Lazy<Dictionary<(string Name,string Base),UniqueKey>> Table=new(()=>{
        using var stream=typeof(PairedItems).Assembly.GetManifestResourceStream("Facet.UniqueSupplement.json")
            ??throw new InvalidDataException("Missing unique supplement.");
        var rows=JsonSerializer.Deserialize<UniqueKey[]>(stream)!;
        return rows.ToDictionary(row=>(row.Name,row.Base));
    });
    internal static IReadOnlyCollection<UniqueKey> Entries=>Table.Value.Values;

    internal static bool Exact(Item item,UniqueKey row)=>
        item.Game==GameType.Poe2&&item.Properties.Rarity==Rarity.Unique&&
        item.Name==row.Name&&item.Type==row.Base&&item.ItemClass?.Name==row.Class&&
        item.Definition.SupportsTrade&&item.TradeItem is {Discriminator:null} trade&&
        trade.Name==row.Name&&trade.Type==row.Base&&trade.Category==row.Category;

    private static async Task<UniqueHeader?> Header(IServiceProvider services,string? text){
        if(!FacetSession.Connected||string.IsNullOrEmpty(text)||
           !text.Contains("Rarity: Unique",StringComparison.Ordinal)||
           !services.GetRequiredService<ICurrentGameLanguage>().IsEnglish()||
           await services.GetRequiredService<ISettingsService>().GetGameAsync()!=GameType.Poe2)return null;
        var header=services.GetRequiredService<TextParser>().NormalizeText(text)?.Blocks.FirstOrDefault()?.Lines;
        if(header is not {Count:4}||header[1].Text!="Rarity: Unique"||
           !header[0].Text.StartsWith("Item Class: ",StringComparison.Ordinal)||
           header.Any(line=>string.IsNullOrWhiteSpace(line.Text)||line.Text.Length>128))return null;
        return new(header[2].Text,header[3].Text,header[0].Text[12..]);
    }
    internal static async Task<(Item? Parsed,UniqueHeader? Manual)> Editor(IServiceProvider services,string? text){
        try{return (await Parse(services,text),null);}
        catch(UnparsableException){
            if(await Header(services,text) is {} entry)return (null,entry);
            throw;
        }
    }
    internal static async Task<Item> Parse(IServiceProvider services,string? text){
        var native=services.GetRequiredService<ItemParser>();
        if(await Header(services,text) is not {} header)return native.ParseItem(text);
        var name=header.Name;
        var basis=header.Base;
        if(!Table.Value.TryGetValue((name,basis),out var row)){
            var result=native.ParseItem(text);
            // A future transformed base must not inherit a known ordinary trade row.
            if(result.TradeItem?.Type!=basis&&(Entries.Any(x=>x.Name==name)||
               basis.StartsWith("Runeforged ",StringComparison.Ordinal)||basis.StartsWith("Runemastered ",StringComparison.Ordinal)))
                throw new UnparsableException("Unverified base for this unique.");
            return result;
        }
        if(header.Class!=row.Class)throw new UnparsableException("Unexpected unique item class.");

        // Give a corrected native record priority even if an older table is embedded.
        var stock=services.GetRequiredService<ItemDefinitionProvider>();
        if(stock.Definitions.Any(d=>d.Name==name&&d.TradeItems?.Any(t=>t.Name==name&&t.Type==basis)==true)){
            try{
                var parsed=native.ParseItem(text);
                if(Exact(parsed,row))return parsed;
            }catch(UnparsableException){ /* stale type pattern in the native catalogue */ }
        }

        // Isolate this one definition. Neither the live provider nor its lists
        // are mutated, even if the full editor and a quick check run together.
        var local=ActivatorUtilities.CreateInstance<ItemDefinitionProvider>(services);
        var bases=services.GetRequiredService<BaseItemProvider>().Definitions.Where(b=>b.Name==basis).ToList();
        var prices=services.GetRequiredService<NinjaProvider>().StashItems.Values.SelectMany(x=>x)
            .Where(x=>x.Name==name&&x.BaseType==basis).ToList();
        if(row.DetailsId is {} slug){
            var group=row.Category switch{
                "armour"=>"Armours","weapon"=>"Weapons","accessory"=>"Accessories","jewel"=>"Jewels",
                "flask" when row.Class=="Charms"=>"Charms","flask"=>"Flasks",_=>throw new InvalidDataException()
            };
            // Reuse Sidekick's normal valuation tab. Only a corroborated identity
            // is carried in the table, never a price, URL or sale assumption.
            prices=prices.Where(x=>x.DetailsId==slug&&x.Type=="Unique"+group&&x.Active).ToList();
            if(prices.Count==0)prices.Add(new NinjaStashItem{Active=true,Name=name,BaseType=basis,
                DetailsId=slug,Type="Unique"+group,Url="unique-"+group.ToLowerInvariant(),Corrupted=false});
        }
        local.Definitions.Add(new ItemDefinition{
            Name=name,NamePattern=new Regex(@"\A"+Regex.Escape(name)+@"\z"),
            TypePattern=new Regex(@"\A"+Regex.Escape(basis)+@"\z"),
            BaseItems=bases,BaseItemIds=bases.Select(b=>b.Id).ToList(),
            NinjaStashItems=prices.Count>0?prices:null,
            TradeItems=[new TradeItem{Name=name,Type=basis,Text=name+" "+basis,Category=row.Category,IsUnique=true}]
        });
        var matcher=ActivatorUtilities.CreateInstance<ItemDefinitionParser>(services,local);
        await matcher.Initialize();
        var parser=ActivatorUtilities.CreateInstance<ItemParser>(services,matcher);
        await parser.Initialize();
        var corrected=parser.ParseItem(text);
        if(!Exact(corrected,row))throw new UnparsableException("Cannot confirm the exact unique and base.");
        if(corrected.Properties.Corrupted||corrected.Properties.TwiceCorrupted||corrected.Properties.Unidentified)
            corrected.Definition.NinjaStashItems=null;
        return corrected;
    }
}
