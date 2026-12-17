using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Components;
using Sidekick.Modules.Items;
using Sidekick.Modules.Items.FacetLink;
using Sidekick.Modules.Updater;

internal static partial class Check{
    static void CheckRuntime(string here){
        // No app entrypoint, WebHost, user database or external search is started.
        // Load the installed publisher assemblies in an isolated copy of its self-contained runtime.
        if(File.Exists(Path.Combine(here,"Facet.Link.Tests.runtimeconfig.dev.json"))){
            if(!AppContext.TryGetSwitch("System.Net.DisableIPv6",out var disabled)||!disabled)
                throw new InvalidOperationException("Local IPv4 setting was not applied in QA.");
            Console.WriteLine("Confirmed local IPv4 preference in the isolated runtime.");
        }
        var module=typeof(FacetBrief).Assembly;
        var web=Assembly.Load("Sidekick.Web");
        var tray=Assembly.Load("Sidekick");
        foreach(var assembly in new[]{typeof(string).Assembly,typeof(ComponentBase).Assembly,web,tray,module}){
            Is(Path.GetDirectoryName(assembly.Location)==here,assembly.GetName().Name+" loaded from isolated edition");
            Console.WriteLine("Using local distribution · "+assembly.FullName);
        }
        var expected=web.GetReferencedAssemblies().Single(x=>x.Name==module.GetName().Name);
        Is(expected.FullName==module.FullName,"stock Sidekick.Web item identity matches local module");
        Is(Assembly.Load(expected)==module,"stock item reference resolved");
        Is(module.GetTypes().Any(t=>t==typeof(ItemOverlay))&&module.GetTypes().Any(t=>t==typeof(FacetSelection)),"all item component types loaded");
        Is(web.GetTypes().Any(t=>t.Name=="ServerAppHost"),"publisher WebHost metadata");
        Is(tray.EntryPoint?.DeclaringType?.FullName=="Sidekick.Avalonia.Program","publisher desktop entrypoint");
        Is(!File.Exists(Path.Combine(here,"sq.version"))&&!File.Exists(Path.Combine(here,"Update.exe"))&&Environment.GetCommandLineArgs().Length==1,"unpacked QA mode");
        Velopack.VelopackApp.Build().Run();
        var updates=new AutoUpdater(NullLogger<AutoUpdater>.Instance);
        Is(!updates.IsUpdaterInstalled(),"no update installation attached to local edition");
        Console.WriteLine("Verified native desktop entrypoint, web link, Razor types, runtime and isolated update state.");
    }
}
