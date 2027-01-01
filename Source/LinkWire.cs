// Shared by Facet and the paired Sidekick module. One key starts one item check.
// Both clients must run in the same Windows account. No URL, file path or command is accepted.
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace FacetLink;
internal enum CardAction { Sidekick=1, Quick=2, Missing=3, Clear=4, Price=5 }
internal enum AskState { Waiting, Suggested, Few, Spread, NoMatches, Manual, Failed, Busy, TimedOut, Insufficient, MapAsks }
// No listing text, seller identity, currency conversions or arbitrary messages cross the pipe.
// Observed asks have a separate type. They never qualify as a suggested price.
internal enum AskKind { None, Similar, Filtered }
internal enum AskReason { None, Filters, Properties, Stats, Few, Old, Mixed, Wide, Empty, Different, NoPrice, CheckItem, Equipment }
internal sealed record AskUpdate(long For,AskState State,string Amount="",string Grade="",
    AskKind Kind=AskKind.None,int Sellers=0,AskReason Reason=AskReason.None,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] MapQuote? Map=null){
    private static bool Price(string? text,bool range){
        if(text is not {Length:>0 and <=42}||
            !System.Text.RegularExpressions.Regex.IsMatch(text,@"\A[0-9]{1,10}(?:\.[0-9]{1,4})?(?:–[0-9]{1,10}(?:\.[0-9]{1,4})?)? (Ex|Chaos|Div|Regal|Alch|Vaal|Chance|Annul|Mirror|Transmute|Aug|Artificer)\z"))return false;
        var values=text.Split(' ')[0].Split('–');
        if(!range&&values.Length!=1)return false;
        decimal prev=0;
        foreach(var value in values){
            if(!decimal.TryParse(value,System.Globalization.NumberStyles.AllowDecimalPoint,System.Globalization.CultureInfo.InvariantCulture,out var number)
                ||number<=prev||number>1_000_000_000)return false;
            prev=number;
        }
        return true;
    }
    internal bool Valid {
        get{
            if(For<=0||State==AskState.Waiting||!Enum.IsDefined(State)||!Enum.IsDefined(Reason)||!Enum.IsDefined(Kind))return false;
            if(State==AskState.MapAsks)return Map is {Valid:true}&&Kind==AskKind.None&&Sellers==0&&
                Reason==AskReason.None&&Amount==""&&Grade=="";
            if(Map!=null)return false;
            if(Kind!=AskKind.None)return State is AskState.Manual or AskState.Spread or AskState.Few&&
                Sellers is >=1 and <=10&&Reason!=AskReason.None&&Grade==""&&Price(Amount,true);
            if(Sellers!=0)return false;
            if(State==AskState.Suggested)return Reason==AskReason.None&&Grade is "Low" or "Medium"&&Price(Amount,false);
            return Amount==""&&Grade==""&&(Reason==AskReason.None||State==AskState.Manual);
        }
    }
}
internal sealed record Request(long Number,CardAction Action,long Target,string Item,AskUpdate? Update=null);
public sealed record Reading(string Label,string Value,string Hint,bool Strong=false);
public sealed record RollInfo(string Text,string Tier,string Role,string Band,string Strength);
public sealed record FitAdvice(string Combination,string Tip,bool AcrossGloves=false);
public sealed record GearInfo(string Slots,string Guide,RollInfo[] Rolls,FitAdvice? Advice=null);
public sealed record Comparison(string Label,string Threshold,string StatId,double? Minimum,double? Maximum,double? Total=null,bool Combined=false);
// Listing analysis stays in Sidekick. A quick check returns a bounded aggregate or a status.
public sealed record GearMinimum(string Property,int Minimum);
public sealed record CopiedState(bool Corrupted,bool Fractured,bool Desecrated,int Ward,bool HasRunes);
public sealed record ListingBasis(string Base,string Rarity,int Lines,bool Jewel,bool Catalyst,string? Limit,string[] NativeStats,CopiedState? State=null);
public sealed record ExchangeRate(string Currency,int Traded,double Native,double Ex);
public sealed record ExchangeInfo(string League,long Hour,ExchangeRate[] Rates,bool Conflict,bool Lineage,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] decimal? ForgeUnit=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool ForgeConflict=false);
// Exact ordinary affixes are independent of which comparisons the player might choose.
public sealed record ResolvedRoll(string Label,string StatId,double Value);
// A row match can be safe even when the item has no automatic pricing recipe.
public sealed record RollIdentity(string Base,string Kind,string Rarity,int Level,bool Corrupted,bool Fractured,
    bool Desecrated,bool Runes,int Ward,string? CatalystLine=null);
public sealed record Brief(string Name,string Meta,string Title,string Reason,string Tone,string Stats,
    Reading[] Metrics,Comparison[] Focus,string? Caution,string[]? Properties=null,ListingBasis? Basis=null,GearMinimum[]? Totals=null,string? CatalogueNotice=null,GearInfo? Gear=null,decimal? ExchangeEx=null,int Units=1,ExchangeInfo? Market=null,ResolvedRoll[]? Resolved=null,RollIdentity? Identity=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] MapTarget? Map=null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool CanCompare=>Caution==null&&Metrics.Length==4&&Basis is {Limit:null,Base.Length:>0} basis&&
        (basis.Rarity switch{
            "Rare" or "Magic"=>Focus.Length is >=1 and <=4||basis is {Catalyst:true,NativeStats.Length:>=2},
            "Unique"=>!string.IsNullOrWhiteSpace(Name),
            "Normal"=>true,
            _=>false
        });
    internal static Brief Error(string title,string detail)=>new("","",title,detail,"gold","",[],[],null);
}
internal static class Wire
{
    internal const int Limit=160*1024;
    internal const int TextLimit=24000;
    internal const string Variable="FACET_SIDEKICK_SESSION";
    internal static string Name(Guid id)=>"Facet.PoE2."+id.ToString("N");
    internal static string Session(Guid id)=>Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)+"."+id.ToString("N");
    internal static bool Parse(string? session,out int pid,out Guid id){
        pid=0;id=default;
        return session?.Split('.') is [string a,string b] && int.TryParse(a,out pid)&&pid>0&&Guid.TryParseExact(b,"N",out id)&&id!=Guid.Empty;
    }
    internal static bool Valid(Request r)=>r.Number>0&&r.Target!=0&&r.Item is {Length:<=TextLimit}&&
        (r.Action==CardAction.Price?r.Item.Length==0&&r.Update is {Valid:true} u&&u.For<r.Number:
        r.Update==null&&(r.Action is CardAction.Missing or CardAction.Clear?r.Item.Length==0:r.Action is CardAction.Quick or CardAction.Sidekick&&IsItem(r.Item)));
    internal static bool IsItem(string? s){
        if(s is not {Length:>=14 and <=TextLimit}||s.Contains('\0'))return false;
        string t=s.TrimStart(' ','\ufeff','\n','\r','\t');
        return t.StartsWith("Item Class:",StringComparison.Ordinal)||t.StartsWith("Rarity:",StringComparison.Ordinal)||
               t.StartsWith("Класс предмета:",StringComparison.Ordinal)||t.StartsWith("Редкость:",StringComparison.Ordinal);
    }
    internal static async Task Put<T>(Stream stream,T value,CancellationToken cancel){
        byte[] body=JsonSerializer.SerializeToUtf8Bytes(value);
        if(body.Length is <2 or >Limit)throw new InvalidDataException();
        byte[] header=new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header,body.Length);
        await stream.WriteAsync(header,cancel).ConfigureAwait(false);
        await stream.WriteAsync(body,cancel).ConfigureAwait(false);
        await stream.FlushAsync(cancel).ConfigureAwait(false);
    }
    internal static async Task<T> Get<T>(Stream stream,CancellationToken cancel) where T:class{
        byte[] header=new byte[4];
        await stream.ReadExactlyAsync(header,cancel).ConfigureAwait(false);
        var length=BinaryPrimitives.ReadInt32LittleEndian(header);
        if(length is <2 or >Limit)throw new InvalidDataException();
        byte[] body=new byte[length];
        await stream.ReadExactlyAsync(body,cancel).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(body)??throw new InvalidDataException();
    }
    [DllImport("kernel32.dll")]private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint id);
    [DllImport("kernel32.dll")]private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint id);
    internal static bool FromChild(NamedPipeServerStream client,int expected)=>
        expected>0&&GetNamedPipeClientProcessId(client.SafePipeHandle,out uint pid)&&pid==expected;
    internal static async Task<Brief> Exchange(int parent,Guid id,Request request,CancellationToken cancel){
        if(!Valid(request))throw new InvalidDataException();
        using var pipe=new NamedPipeClientStream(".",Name(id),PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly,
            System.Security.Principal.TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(1100,cancel).ConfigureAwait(false);
        if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out var actual)||actual!=parent)throw new InvalidDataException();
        await Put(pipe,request,cancel).ConfigureAwait(false);
        return await Get<Brief>(pipe,cancel).ConfigureAwait(false);
    }
}
