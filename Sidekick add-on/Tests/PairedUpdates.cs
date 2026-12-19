using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sidekick.Common.Ui.App;
using Sidekick.Modules.Items.FacetLink;

internal static partial class Check
{
    private sealed class Probe : ComponentBase { }
    private sealed class OriginalActivator : IComponentActivator
    {
        internal int Calls;
        public IComponent CreateInstance(Type type) { Calls++; return new Probe(); }
    }

    private static async Task TestPairedUpdates()
    {
        foreach (bool useExisting in new[]{ false, true })
        {
            var services = new ServiceCollection();
            services.AddLogging();
            var original = new OriginalActivator();
            if (useExisting) services.AddSingleton<IComponentActivator>(original);
            PairedUpdates.Register(services);
            PairedUpdates.Register(services);
            await using var root = services.BuildServiceProvider(true);
            await using var scope = root.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            var activator = sp.GetRequiredService<IComponentActivator>();
            Is(activator.CreateInstance(typeof(Probe)) is Probe, "normal component");
            await using var renderer = new HtmlRenderer(sp, sp.GetRequiredService<ILoggerFactory>());
            await renderer.Dispatcher.InvokeAsync(async () => {
                var banner = await renderer.RenderComponentAsync<AppUpdate>();
                Is(banner.ToHtmlString() == "", "no stock update banner or GitHub dependency");
            });
            Is(original.Calls == (useExisting ? 1 : 0), "delegate only ordinary components");
        }
    }
}
