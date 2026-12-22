using Microsoft.Extensions.DependencyInjection;
using Sidekick.Game.Parser;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Trade.Requests;
using Sidekick.Modules.Items.FacetLink;

internal static partial class Check
{
    // Isolated Sidekick language check. No Facet price or English roll inference.
    static async Task Coin(IServiceProvider services)
    {
        await InitializeParser(services);
        const string copy = """
            Класс предмета: Монеты
            Редкость: Волшебный
            Монета Просперо - Herald of the Dreamer
            --------
            Уровень предмета: 45
            --------
            { Префикс "" (Уровень: 2) — Скорость }
            4(4-5)% повышение скорости передвижения в состоянии скрытности
            { Суффикс "- Herald of the Dreamer" (Уровень: 1) — Урон }
            Умения Вестников наносят увеличенный на 47(40-60)% урон
            """;
        var item = services.GetRequiredService<ItemParser>().ParseItem(copy.ReplaceLineEndings("\r\n"));
        var fields = await services.GetRequiredService<StatParser>().GetFilters(item);
        var query = new Query();
        foreach (var row in StatPlan.Flatten(fields).OfType<StatFilter>())
        {
            row.Checked = true;
            row.PrepareTradeRequest(query, item);
        }
        Console.WriteLine($"Coin: {item.Type}, trade: {item.TradeItem?.Type}, {item.Stats.Count} stats, {query.Stats.SelectMany(g=>g.Filters).Count()} terms");
        Is(item.TradeItem?.Type == "Монета Просперо" && item.Definition.SupportsTrade, "Russian Prospero trade identity");
        Is(query.Stats.SelectMany(g=>g.Filters).Any(x=>x.Id=="explicit.stat_21071013"), "Herald damage");
    }
}
