using System.Globalization;
using FacetLink;

namespace Sidekick.Modules.Items.FacetLink;

internal sealed record Reward(Guid Id, string Name, int Units, int Cost, decimal Total, string Source)
{
    internal decimal Rate => Total * 100m / Cost;
    internal static string Show(decimal n) => n is >0 and <0.005m ? "<0.01" :
        decimal.Round(n, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture);

    // Price inputs are always for the full reward. Only a single eligible
    // Ex amount can be filled from the appraisal. Never parse ranges or Div.
    internal static decimal? Amount(string input)
    {
        if (input.Length is 0 or >20 || input.Any(c => !char.IsAsciiDigit(c) && c != '.')) return null;
        return decimal.TryParse(input, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            && amount is >0 and <=1_000_000_000m ? amount : null;
    }

    internal static (decimal? Ex, string Basis) Estimate(Brief brief, string? ask)
    {
        if (brief.Caution != null || brief.CatalogueNotice != null) return (null, "");
        if (brief.ExchangeEx is >0 and <=1_000_000_000m)
            return (brief.ExchangeEx, "Hourly trades");
        if (ask != null && ask.EndsWith(" Ex", StringComparison.Ordinal)
            && Amount(ask[..^3]) is {} ex) return (ex, "Asking prices");
        return (null, "");
    }

    internal static Reward? Read(Guid id, Brief brief, string? ask, string tribute, string manual)
    {
        if (string.IsNullOrWhiteSpace(brief.Name) ||
            !int.TryParse(tribute, NumberStyles.None, CultureInfo.InvariantCulture, out var cost) ||
            cost is <1 or >99_999_999) return null;
        var (value, source) = manual.Length == 0 ? Estimate(brief, ask) : (Amount(manual), "Manual");
        return value is {} ex ? new(id, brief.Name, brief.Units, cost, ex, source) : null;
    }
}

// Short-lived, process-local scratch list shared across Ctrl+D windows.
// A new copy can be a different reward with the same name and different rolls.
internal sealed class RitualList
{
    internal static readonly RitualList Session = new();
    readonly Dictionary<Guid, (Reward Row, long Saved)> rows = new();
    const int Lifetime = 20 * 60 * 1000;
    internal Reward[] Read(long now, Reward? save = null, Guid? remove = null, bool clear = false)
    {
        lock (rows)
        {
            if (clear) rows.Clear();
            foreach (var id in rows.Where(x => now - x.Value.Saved >= Lifetime).Select(x => x.Key).ToArray())
                rows.Remove(id);
            if (remove is {} key) rows.Remove(key);
            if (save != null && (rows.Count < 12 || rows.ContainsKey(save.Id))) rows[save.Id] = (save, now);
            return rows.Values.Select(x => x.Row).OrderByDescending(x => x.Rate).ThenBy(x => x.Cost).ToArray();
        }
    }
}
