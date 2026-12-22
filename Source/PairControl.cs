using System.IO;
using System.IO.Pipes;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FacetLink;

internal static class Release
{
    internal const string App="Facet 0.8.0";
    internal const string Partner="Sidekick 2026.12.8";
    internal const string Pair=App+"  ·  "+Partner;
}

// Canonical order mirrors Sidekick's InputProvider (Ctrl, Shift, Alt, key).
internal sealed record PairKeys(string Full="Ctrl+D",string Quick="Ctrl+Alt+D")
{
    internal static readonly PairKeys Default=new();
    internal static string Label(string key)=>string.IsNullOrEmpty(key)?"Unbound":key.Replace("+"," + ");
    internal static bool Accepted(string? key){
        if(key is "Mouse 4" or "Mouse 5")return true;
        if(key is not {Length:>0 and <=22}||
            !Regex.IsMatch(key,@"\A(?:Ctrl\+)?(?:Shift\+)?(?:Alt\+)?(?:F(?:[1-9]|10|11)|[A-Z0-9])\z",RegexOptions.CultureInvariant))return false;
        string last=key.Split('+')[^1];
        if(last.Length>1)return last!="F4"||!key.Contains("Alt+");
        return (key.Contains("Ctrl+")||key.Contains("Alt+"))&&last!="C"&&
            key is not ("Ctrl+V" or "Ctrl+A" or "Ctrl+X" or "Ctrl+Z" or "Ctrl+S" or "Ctrl+W");
    }
    internal bool Valid=>Accepted(Full)&&Accepted(Quick)&&Full!=Quick;
    internal bool Conflict(IEnumerable<string?> used,PairKeys active)=>used.Any(s=>!string.IsNullOrEmpty(s)&&
        s!=active.Full&&s!=active.Quick&&(Full==s||Quick==s));
}
internal enum PairAction { Read, Change, Exit, Mouse4, Mouse5 }
internal sealed record PairCommand(PairAction Action,PairKeys? Keys=null){
    internal bool Valid=>Enum.IsDefined(Action)&&(Action==PairAction.Change?Keys is {Valid:true}:Keys==null);
}
internal enum PairStatus { Ok, Conflict, Unavailable }
internal sealed record PairReply(PairStatus Status,PairKeys? Active=null);
internal static class PairControl
{
    // One process pair, same Windows account, separate from the appraisal pipe.
    internal static string Name(Guid id)=>Wire.Name(id)+".Controls";
    [DllImport("kernel32.dll")]private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint id);
    internal static async Task<PairReply> Send(Guid id,int child, PairCommand command,CancellationToken cancel){
        if(!command.Valid||child<=0||id==Guid.Empty)throw new InvalidDataException();
        using var pipe=new NamedPipeClientStream(".",Name(id),PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly,
            System.Security.Principal.TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(cancel).ConfigureAwait(false);
        if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out var actual)||actual!=child)throw new InvalidDataException();
        await Wire.Put(pipe,command,cancel).ConfigureAwait(false);
        return await Wire.Get<PairReply>(pipe,cancel).ConfigureAwait(false);
    }
    internal static async Task Listen(Guid id,int parent,Func<PairCommand,Task<PairReply>> handle,Action exit,CancellationToken stop){
        if(id==Guid.Empty||parent<=0)return;
        while(!stop.IsCancellationRequested){
            try{
                await using var pipe=new NamedPipeServerStream(Name(id),PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly,4096,4096);
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                if(!Wire.FromChild(pipe,parent))continue;
                using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(stop);
                lifetime.CancelAfter(3000);
                var command=await Wire.Get<PairCommand>(pipe,lifetime.Token).ConfigureAwait(false);
                if(!command.Valid)continue;
                var reply=await handle(command).WaitAsync(lifetime.Token).ConfigureAwait(false);
                await Wire.Put(pipe,reply,lifetime.Token).ConfigureAwait(false);
                if(command.Action==PairAction.Exit&&reply.Status==PairStatus.Ok){
                    // Wait for the acknowledgement to be read before requesting a normal app exit.
                    try{await pipe.ReadAsync(new byte[1],lifetime.Token).ConfigureAwait(false);}catch(IOException){}catch(OperationCanceledException){}
                    exit();
                    return;
                }
            }catch(OperationCanceledException) when(stop.IsCancellationRequested){return;}
            catch(Exception e) when(e is IOException or OperationCanceledException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or InvalidOperationException){
                if(stop.IsCancellationRequested)return;
                await Task.Delay(60).ConfigureAwait(false);
            }
        }
    }
}
