using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using FacetLink;
using Microsoft.Extensions.DependencyInjection;
using Sidekick.Common.Platform;
using Sidekick.Modules.Items;
using Sidekick.Modules.Items.FacetLink;

internal static partial class Check
{
    // Use the packaged Win32 platform in a disposable QA process. No application
    // windows are shown. Never send a broadcast or target another process.
    private sealed class TestDesktop : Application { }
    private sealed class HiddenWindow : global::Sidekick.Avalonia.Controls.BaseWindow
    {
        public HiddenWindow():base(200,100) { }
    }

    // Reproduce both reported stacks using the actual shipped BaseWindow.
    // Only the isolated test process sets up these states. Its dummy server
    // never starts or listens. No Sidekick database or account is opened.
    static void CheckOriginalWindow()
    {
        using var host=new global::Sidekick.Web.ServerAppHost(global::Sidekick.Common.SidekickApplicationType.Avalonia);
        var current=typeof(global::Sidekick.Avalonia.App).GetProperty("ServerAppHost")!;
        var field=host.GetType().GetField("app", BindingFlags.Instance|BindingFlags.NonPublic)!;
        var builder=WebApplication.CreateSlimBuilder(Array.Empty<string>());
        builder.Logging.ClearProviders();
        var stopped=builder.Build();
        stopped.DisposeAsync().AsTask().GetAwaiter().GetResult();
        current.SetValue(null,host);
        try{
            foreach(bool disposed in new[]{false,true}){
                field.SetValue(host,disposed?stopped:null);
                var window=new HiddenWindow();
                try{window.Close();throw new Exception("Review the upstream shutdown path.");}
                catch(InvalidOperationException failure) when(failure.StackTrace?.Contains("BaseWindow.CloseView()")==true){
                    Is(disposed?failure is ObjectDisposedException {ObjectName:"IServiceProvider"}:
                        failure.Message.Contains("Server application has not been started"),"expected original close failure");
                }
            }
        }finally{
            field.SetValue(host,null);
            current.SetValue(null,null);
        }
        Console.WriteLine("PASS reproduced both original BaseWindow.CloseView failures in unshown windows.");
    }
    delegate bool EnumWindow(nint hwnd,nint data);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint id,EnumWindow action,nint state);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetClassNameW(nint hwnd,StringBuilder name,int length);
    [DllImport("user32.dll",ExactSpelling=true)] static extern nint SendMessageW(nint hwnd,uint msg,nint w,nint l);

    [SupportedOSPlatform("windows")]
    static void TestSession(bool tray)
    {
        Exception? error=null;
        var ui=new Thread(()=>{
            try{ExerciseSession(tray);}
            catch(Exception e){error=e;}
        }){IsBackground=true};
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        if(!ui.Join(12000))throw new TimeoutException("Session test UI did not respond.");
        if(error!=null)throw new Exception("Session test failed.",error);
    }

    [SupportedOSPlatform("windows")]
    static void ExerciseSession(bool tray)
    {
        using var lifetime=new ClassicDesktopStyleApplicationLifetime{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var app=AppBuilder.Configure<TestDesktop>().UseWin32().UseSkia().UseHarfBuzz().SetupWithLifetime(lifetime).Instance!;
        int queries=0,stops=0;
        lifetime.ShutdownRequested+=(_,args)=>{queries++;args.Cancel=true;};
        nint target=0;
        uint thread=GetCurrentThreadId();
        EnumThreadWindows(thread,(window,data)=>{
            var name=new StringBuilder(128);
            if(GetClassNameW(window,name,name.Capacity)>0 && name.ToString().StartsWith("AvaloniaMessageWindow ",StringComparison.Ordinal))
                target=window;
            return true;
        },0);
        nint Own(uint message,nint w=0,nint l=0)
        {
            if(target==0 || GetWindowThreadProcessId(target,out uint id)!=thread || id!=Environment.ProcessId)
                throw new InvalidOperationException("No local Avalonia message window.");
            return SendMessageW(target,message,w,l);
        }
        // Demonstrate that this is precisely the platform message that normally
        // raises shutdown and can veto a Windows shutdown.
        Is(Own(0x11)==0&&queries==1,"unmodified platform control");
        if(!tray)CheckOriginalWindow();
        Environment.SetEnvironmentVariable(Wire.Variable,Wire.Session(Guid.NewGuid()));
        Task.Run(()=>new ServiceCollection().AddSidekickItems()).GetAwaiter().GetResult();
        var frame=new DispatcherFrame();
        app.Dispatcher.Post(()=>frame.Continue=false,DispatcherPriority.Background);
        app.Dispatcher.PushFrame(frame);
        Is(FacetSession.Connected,"session attached in paired mode");
        if(tray)WindowsSession.Ready(new global::Sidekick.Avalonia.Services.AvaloniaApplicationService());
        else
            WindowsSession.Ready(Fake.For<IApplicationService>((op,_)=>{
                if(op!="Shutdown")throw new InvalidOperationException(op);
                Interlocked.Increment(ref stops);
                return null;
            }));
        foreach(long flags in new long[]{0,0x80000000,1,0x40000000,0xC0000001})
        {
            Is(Own(0x11,0,(nint)flags)==1 && queries==1,"session query acknowledged");
            Is(Own(0x16,0,(nint)flags)==0 && stops==0,"cancelled session stays usable");
            Is(Own(0)==0,"normal message");
        }
        Is(Own(0x11)==1&&queries==1&&stops==0,"repeat query before commit");
        Console.WriteLine("PASS paired Windows query, logoff, restart manager, cancel and retry on the packaged Avalonia dispatcher.");
        if(tray)Console.WriteLine("Testing normal Sidekick exit in this QA process only.");
        Console.Out.Flush();
        Own(0x16,1);
        if(tray)throw new Exception("Expected a regular exit.");
        Own(0x16,1);
        Is(queries==1&&stops==1,"normal tray exit exactly once");
        Console.WriteLine("PASS confirmed shutdown requested the tray exit once and bypassed early service disposal.");
    }
}
