using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Sidekick.Apis.Poe.Trade.Clients;
using Sidekick.Game;
using Sidekick.Game.Parser.Filters.Types;
using Sidekick.Game.Parser.Items;
using Sidekick.Game.Parser.Properties.Definitions;
using Sidekick.Game.Parser.Trade.Requests;

namespace Sidekick.Modules.Items.FacetLink;

// Inspect known trade errors before the provider generalises them. No saved
// response text, cookies, automatic retry, or changes to the player's filters.
internal sealed class TradeFailure : IDisposable
{
    static readonly AsyncLocal<TradeFailure?> Pending = new();
    readonly TradeFailure? previous = Pending.Value;
    internal string? UnknownId { get; private set; }
    internal HttpStatusCode? Status { get; private set; }
    internal bool TooComplex { get; private set; }
    internal bool LoginHelps { get; private set; }

    internal TradeFailure() => Pending.Value = this;
    public void Dispose() => Pending.Value = previous;

    internal static void Register(IServiceCollection services) =>
        services.PostConfigure<HttpClientFactoryOptions>(TradeApiHandler.ClientName, options =>
            options.HttpMessageHandlerBuilderActions.Add(builder =>
                builder.AdditionalHandlers.Add(new InspectResponse())));

    internal sealed class InspectResponse : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var scope = Pending.Value;
            var response = await base.SendAsync(request, token).ConfigureAwait(false);
            if (scope == null || request.Method != HttpMethod.Post ||
                request.RequestUri?.AbsolutePath.StartsWith("/api/trade2/search/", StringComparison.Ordinal) != true)
                return response;
            scope.Status = response.StatusCode;
            scope.UnknownId = null;
            scope.TooComplex = scope.LoginHelps = false;
            // Sidekick also buffers and reads this error. Keep it intact for its own handling.
            if (response.StatusCode == HttpStatusCode.BadRequest && response.Content.Headers.ContentLength is not > 8192)
            {
                try
                {
                    var text = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                    if (text.Length <= 8192) scope.UnknownId = Parse(text,scope);
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or ArgumentException)
                {
                    // Fall back to the native exception when the response cannot be read.
                }
            }
            return response;
        }
    }

    internal static string? Parse(string text,TradeFailure? scope=null)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object &&
                error.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
            {
                string reason=message.GetString()!.Trim();
                if(scope!=null&&(reason.StartsWith("Query is too complex.",StringComparison.OrdinalIgnoreCase)||
                    reason.Equals("Query is too complex",StringComparison.OrdinalIgnoreCase))){
                    scope.TooComplex=true;
                    scope.LoginHelps=reason.Contains("Logging in will increase this limit",StringComparison.OrdinalIgnoreCase);
                    return null;
                }
                var match = Regex.Match(reason,
                    @"\AUnknown stat provided:\s*([a-z_]{1,32}\.[a-zA-Z0-9_]{1,80})\s*\z");
                if (match.Success) return match.Groups[1].Value;
            }
        }
        catch (JsonException) { }
        return null;
    }

    private string Reduce(List<TradeFilter>? fields){
        var chosen=fields==null?[]:StatPlan.Flatten(fields).Where(f=>f.Checked).ToArray();
        string hint=chosen.OfType<StatFilter>().Any(f=>f.Stat.Definitions.Any(d=>d.TradeIds?.Any(id=>
            id is "explicit.stat_3484657501" or "explicit.stat_4052037485" or "explicit.stat_53045048")==true))
            ?"Try total defences instead of separate flat rolls."
            :chosen.OfType<ItemLevelFilter>().Any()
            ?"Try clearing Item Level if you only need the rolled stats."
            :chosen.OfType<StatFilter>().Any(s=>s.Stat.Text.Contains("leech",StringComparison.OrdinalIgnoreCase))
            ?"Try one fewer leech filter."
            :"Try fewer stat filters or clear an optional restriction under Miscellaneous.";
        // The server can send the same hint to a signed-in player. The view
        // checks Sidekick's current state separately and follows any changes.
        return "Too many trade filters. "+hint;
    }
    internal string Describe(RejectedFilter? rejected,List<TradeFilter>? fields=null) => rejected != null
        ? $"Trade rejected this filter: {rejected.Label}. Retry without it or edit your filters."
        : Status switch
        {
            HttpStatusCode.BadRequest when TooComplex => Reduce(fields),
            HttpStatusCode.BadRequest when UnknownId != null => $"Trade rejected {UnknownId}. Review the selected modifiers.",
            HttpStatusCode.BadRequest => "Trade rejected this query. Try fewer filters or check the selected ranges.",
            HttpStatusCode.TooManyRequests => "Trade request limit reached. Wait for the limit to reset before searching again.",
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Trade access denied. Check Sidekick sign-in and the trade website.",
            >= HttpStatusCode.InternalServerError => "The trade service returned a server error. Try again later.",
            _ => "Search failed. Check the connection or request limits."
        };
}

// Match against the native query generated by a single selected row. Never
// silently discard a count group, multiple rows or a different item's filters.
internal sealed record RejectedFilter(Guid ItemId, TradeFilter Field, string Id)
{
    internal string Label => string.IsNullOrWhiteSpace(Field.Text) ? Id : Field.Text.Trim();
    internal static RejectedFilter? Match(Item item, List<TradeFilter> fields, string? id)
    {
        if (id == null || item.Game != GameType.Poe2) return null;
        RejectedFilter? result = null;
        try
        {
            foreach (var field in StatPlan.Flatten(fields).Distinct())
            {
                if (!field.Checked || field is not (StatFilter or PseudoFilter)) continue;
                var query = new Query();
                field.PrepareTradeRequest(query, item);
                var terms = query.Stats.SelectMany(group => group.Filters).ToArray();
                if (!terms.Any(t => t.Id == id)) continue;
                if (terms.Length != 1 || result != null) return null;
                result = new(item.Id, field, id);
            }
        }
        catch (Exception) { return null; }
        return result;
    }

    internal bool Remove(Item item, List<TradeFilter> fields)
    {
        if (ItemId != item.Id || Match(item, fields, Id) is not {} now || !ReferenceEquals(Field, now.Field)) return false;
        Field.Checked = false;
        return true;
    }
}
