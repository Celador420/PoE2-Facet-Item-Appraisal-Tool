using FacetLink;
using System.IO.Pipes;
using System.Diagnostics;
using System.Windows.Threading;

namespace Facet;

// Each launch has one random, current-user-only pipe. The server accepts only its own Sidekick child.
// No listener exists in standalone mode. A quick check can also receive one matching price update.
internal sealed class BriefServer(Guid id, int child, Func<Request,Task<Brief>> evaluate)
{
    internal async Task Listen(CancellationToken stop) {
        long last=0;
        while(!stop.IsCancellationRequested){
            try{
                await using var pipe=new NamedPipeServerStream(Wire.Name(id),PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly,8192,8192);
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                if(!Wire.FromChild(pipe,child))continue;
                using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(stop);
                lifetime.CancelAfter(2200);
                var r=await Wire.Get<Request>(pipe,lifetime.Token).ConfigureAwait(false);
                if(!Wire.Valid(r)||r.Number<=last)continue;
                last=r.Number;
                var reply=await evaluate(r).WaitAsync(lifetime.Token).ConfigureAwait(false);
                await Wire.Put(pipe,reply,lifetime.Token).ConfigureAwait(false);
            }catch(OperationCanceledException) when(stop.IsCancellationRequested){break;}
            catch(Exception e) when(e is IOException or OperationCanceledException or UnauthorizedAccessException or JsonException or InvalidDataException or ObjectDisposedException){
                if(stop.IsCancellationRequested)break;
                await Task.Delay(20).ConfigureAwait(false);
            }
        }
    }
}
internal sealed class SidekickHost:IDisposable
{
    internal static string Edition=>Path.GetFullPath(Path.Combine(Settings.Home,"..","Sidekick add-on","Edition"));
    internal static string Executable=>Path.Combine(Edition,"Sidekick.exe");
    private readonly CancellationTokenSource stop=new();
    private Process? sidekick;
    private readonly Guid id=Guid.NewGuid();
    private Task? listener;
    internal bool Running=>sidekick!=null&&!sidekick.HasExited;
    internal static bool AlreadyOpen(){
        int session=Process.GetCurrentProcess().SessionId;
        foreach(var p in Process.GetProcessesByName("Sidekick")){
            using(p)try{if(!p.HasExited&&p.SessionId==session)return true;}catch(InvalidOperationException){}
        }
        return false;
    }
    internal static string? CheckInstall(){
        if(!File.Exists(Executable)||!File.Exists(Path.Combine(Edition,"Sidekick.Modules.Items.dll"))||
           !File.Exists(Path.Combine(Edition,"Facet.local.txt")))return "The Sidekick add-on is missing. Use the regular Facet shortcut for standalone appraisal.";
        try{
            var expected=File.ReadAllLines(Path.Combine(Edition,"Facet.local.txt"));
            foreach(string item in new[]{"Sidekick.exe","Sidekick.dll","Sidekick.Modules.Items.dll"}){
                using var stream=File.OpenRead(Path.Combine(Edition,item));
                var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
                if(!expected.Contains(hash+"  "+item,StringComparer.OrdinalIgnoreCase))return "The local Sidekick edition differs from the verified build. Use the original Sidekick shortcut until the add-on is rebuilt.";
            }
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException){return "Cannot read the Sidekick add-on. Use the original Sidekick shortcut.";}
        return null;
    }
    internal void Start(Desk owner){
        var info=new ProcessStartInfo(Executable){WorkingDirectory=Edition,UseShellExecute=false};
        info.Environment[Wire.Variable]=Wire.Session(id);
        sidekick=Process.Start(info)??throw new InvalidOperationException("Sidekick did not start.");
        listener=new BriefServer(id,sidekick.Id,
            r=>owner.Dispatcher.InvokeAsync(()=>owner.OnBrief(r),DispatcherPriority.Normal,stop.Token).Task).Listen(stop.Token);
        _=Observe(owner,sidekick);
    }
    internal async Task<PairReply?> Control(PairCommand command,int milliseconds){
        try{
            if(!Running)return null;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            timeout.CancelAfter(milliseconds);
            return await PairControl.Send(id,sidekick!.Id,command,timeout.Token).ConfigureAwait(false);
        }catch(Exception e) when(e is InvalidOperationException or IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException or JsonException or InvalidDataException){return null;}
    }
    internal async Task<bool> WaitForStop(){
        var child=sidekick;
        if(child==null||stop.IsCancellationRequested)return true;
        try{
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            timeout.CancelAfter(4800);
            await child.WaitForExitAsync(timeout.Token).ConfigureAwait(false);return true;
        }catch(Exception e) when(e is InvalidOperationException or OperationCanceledException){return stop.IsCancellationRequested;}
    }
    private async Task Observe(Desk owner,Process child){
        try{
            await child.WaitForExitAsync(stop.Token).ConfigureAwait(false);
            if(stop.IsCancellationRequested||owner.Dispatcher.HasShutdownStarted)return;
            // Closing the parent can dispose the child before a queued callback runs.
            int code=child.ExitCode;
            await owner.Dispatcher.InvokeAsync(()=>owner.SidekickExited(code),DispatcherPriority.Normal,stop.Token);
        }catch(Exception e) when(e is OperationCanceledException or ObjectDisposedException or InvalidOperationException){}
    }
    public void Dispose(){
        stop.Cancel();
        sidekick?.Dispose();
        sidekick=null;
    }
}
internal sealed partial class Desk
{
    private readonly SidekickHost? host;
    private bool linked;
    internal void StartMode(){
        if(host==null){gesture.Enable(prefs);return;}
        try{host.Start(this);}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception){
            linked=false;SetIdentity();ShowInTaskbar=true;WindowState=WindowState.Normal;gesture.Enable(prefs);Home();
            Error("Sidekick did not start. Standalone mode is active.");
        }
    }
    internal void SidekickExited(int code){
        if(!linked||closed||exiting||sessionEnding)return;
        linked=false;SetMouseBinding(bindings);
        SetIdentity();
        popup?.Dismiss();
        if(code==0||askingExit){CloseProcess();return;}
        Reveal();
        gesture.Enable(prefs);
        WindowState=WindowState.Normal;
        if(selected==null&&!inspecting)Home();
        else if(inspecting)SettingsView();
        Error(code==0?"Sidekick closed · standalone mode":"Sidekick stopped · standalone mode");
    }
    internal Brief OnBrief(Request request){
        try{
            var handle=new IntPtr(request.Target);
            if(request.Action==CardAction.Price){
                if(request.Update is {Valid:true} result)popup?.UpdateAsk(handle,result);
                return Brief.Error("","");
            }
            if(request.Action==CardAction.Clear){popup?.Dismiss();return Brief.Error("No new item","");}
            bool quick=request.Action!=CardAction.Sidekick;
            if(quick&&!preview&&!Popup.TargetCurrent(handle))return Brief.Error("Focus changed","Check the item again in PoE 2.");
            popup?.Dismiss();
            var a=request.Action!=CardAction.Missing?AddCopy(request.Item,true):null;
            if(a==null){
                string tip="Hover an item in PoE 2 and press "+PairKeys.Label(bindings.Quick)+" again.";
                if(quick&&!preview&&Popup.TargetCurrent(handle))popup?.Present(Cards.ErrorToast(tip),handle,prefs,temporary:true);
                return Brief.Error("No new item","Facet could not read this copy. No previous appraisal was reused.");
            }
            string? caution=prefs.Market&&market.VersionChanged(catalogue.Build)?"Game data changed · verify tiers and ranges":null;
            var summary=Cards.Paired(a,caution);
            if(quick&&!preview&&Popup.TargetCurrent(handle))popup?.Appraise(a,handle,prefs,caution,waitFor:summary.CanCompare||summary is {Map:not null,Caution:null}?request.Number:0);
            if(prefs.Pinned||IsActive)Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(UpdateIfVisible));
            return summary;
        }catch(Exception){return Brief.Error("Check manually","The item copy could not be assessed.");}
    }
}
