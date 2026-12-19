using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Sidekick.Common.Ui.App;

namespace Sidekick.Modules.Items.FacetLink;

// Stock updates can't update our paired module. Skip only the automatic
// AppUpdate banner. Settings, the updater page and other alerts stay intact.
internal sealed class PairedUpdates(IServiceProvider provider) : IComponentActivator
{
    private static readonly object Original = new();
    private readonly IComponentActivator? original = provider.GetKeyedService<IComponentActivator>(Original);

    internal static void Register(IServiceCollection services)
    {
        var prior = services.LastOrDefault(d => !d.IsKeyedService && d.ServiceType == typeof(IComponentActivator));
        if (prior != null)
        {
            if (prior.ImplementationType == typeof(PairedUpdates)) return;
            if (prior.ImplementationType is Type type)
                services.Add(new ServiceDescriptor(prior.ServiceType, Original, type, prior.Lifetime));
            else if (prior.ImplementationFactory is {} factory)
                services.Add(new ServiceDescriptor(prior.ServiceType, Original, (sp, _) => factory(sp), prior.Lifetime));
            else services.AddKeyedSingleton(Original, (IComponentActivator)prior.ImplementationInstance!);
        }
        services.AddScoped<IComponentActivator, PairedUpdates>();
    }

    public IComponent CreateInstance(Type componentType)
    {
        if (componentType == typeof(AppUpdate)) return new EmptyBanner();
        return original?.CreateInstance(componentType)
            ?? (IComponent)ActivatorUtilities.CreateInstance(provider, componentType);
    }

    private sealed class EmptyBanner : ComponentBase { }
}
