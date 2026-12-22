using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Sidekick.Common.Platform;

namespace Sidekick.Modules.Items.FacetLink;

// Sidekick 2026.12.7 disposes its server on ShutdownRequested. Avalonia then
// calls BaseWindow.CloseView, which needs the disposed server and cancels closing.
// Answer the session query on this process's own Avalonia message window only.
// All normal close, hide, keyboard and tray messages still go to Avalonia.
internal static class WindowsSession
{
    const uint QueryEndSession=0x11, EndSession=0x16, NcDestroy=0x82;
    const nuint SubclassId=0xFAC1;
    const string Prefix="AvaloniaMessageWindow ";
    static readonly SubclassProc callback=WindowProc;
    static nint attached;
    static int ending;
    static int parentId;

    internal static void Register(int owner)
    {
        if(!OperatingSystem.IsWindows() || Application.Current is not {ApplicationLifetime:IClassicDesktopStyleApplicationLifetime} app) return;
        // The Items module is registered on a worker while the UI waits for it.
        // Never block either thread waiting for the other.
        app.Dispatcher.Post(()=>
        {
            if(!Attach(owner))
                Trace.TraceWarning("Facet could not locate the paired Avalonia session window.");
        }, DispatcherPriority.Send);
    }

    private static IApplicationService? service;
    internal static void Ready(IApplicationService app)=>Volatile.Write(ref service,app);
    static void Exit()
    {
        var current=Volatile.Read(ref service);
        if(current!=null) current.Shutdown();
        else Environment.Exit(0);
    }

    // WPF can finish closing the parent during the query even if another
    // program subsequently cancels shutdown. Do not leave an orphan tray app.
    static async Task CheckParentAfterCancel(int owner)
    {
        try
        {
            using var parent=Process.GetProcessById(owner);
            using var timeout=new CancellationTokenSource(3000);
            await parent.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch(ArgumentException) { } // Already gone.
        catch(Exception ex) when(ex is OperationCanceledException or InvalidOperationException or System.ComponentModel.Win32Exception) { return; }
        Finish();
    }

    static void Finish()
    {
        if(Interlocked.Exchange(ref ending,1)==0) Exit();
    }

    // Called on the paired dispatcher. The platform creates one hidden
    // top-level window with a per-process GUID, distinct from all item windows.
    static bool Attach(int owner)
    {
        if(attached!=0) return true;
        nint found=0;
        var thread=GetCurrentThreadId();
        EnumThreadWindows(thread,(hwnd,state)=>{
            if(GetWindowThreadProcessId(hwnd,out uint pid)!=thread || pid!=Environment.ProcessId) return true;
            var name=new StringBuilder(96);
            if(GetClassNameW(hwnd,name,name.Capacity)==0) return true;
            string value=name.ToString();
            if(!value.StartsWith(Prefix,StringComparison.Ordinal) || !Guid.TryParseExact(value.AsSpan(Prefix.Length),"D",out _)) return true;
            found=hwnd;
            return false;
        },0);
        if(found==0 || !SetWindowSubclass(found,callback,SubclassId,0)) return false;
        parentId=owner;
        attached=found;
        return true;
    }

    static nint WindowProc(nint hwnd,uint msg,nint w,nint l,nuint id,nuint data)
    {
        if(msg==QueryEndSession) return 1;
        if(msg==EndSession)
        {
            if(w!=0) Finish();
            else if(Volatile.Read(ref ending)==0) _=CheckParentAfterCancel(parentId);
            return 0;
        }
        if(msg==NcDestroy)
        {
            RemoveWindowSubclass(hwnd,callback,id);
            attached=0;
        }
        return DefSubclassProc(hwnd,msg,w,l);
    }

    delegate bool WindowEnum(nint hwnd,nint data);
    delegate nint SubclassProc(nint hwnd,uint msg,nint w,nint l,nuint id,nuint data);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint id,WindowEnum action,nint state);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetClassNameW(nint hwnd,StringBuilder name,int length);
    [DllImport("comctl32.dll")] static extern bool SetWindowSubclass(nint hwnd,SubclassProc proc,nuint id,nuint data);
    [DllImport("comctl32.dll")] static extern bool RemoveWindowSubclass(nint hwnd,SubclassProc proc,nuint id);
    [DllImport("comctl32.dll")] static extern nint DefSubclassProc(nint hwnd,uint msg,nint w,nint l);
}
