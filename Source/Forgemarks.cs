namespace Facet;

// Volume in the exchange overview is denominated in the primary currency.
// It cannot be used as an item count or added to the hourly Scout pairs.
internal sealed record ForgeRate(string Id,string Currency,double Unit,double ExRate);
internal sealed partial class Market
{
    internal const string ForgeSource="Ninja-Forgemarks";
    internal const string ForgeUrl="https://poe.ninja/poe2/api/economy/exchange/current/overview?league=Conquerors%20of%20Wraeclast&type=Forgemarks";
    internal const int ForgeLifetime=10800;
    // The displayed names are those of the English client. Three trade IDs
    // still use the former Crimson names. Never join by a substring.
    internal static readonly IReadOnlyDictionary<string,string> ForgeNames=new Dictionary<string,string>(StringComparer.Ordinal){
        ["auric-gold"]="Auric Gold",["vermilion-gold"]="Vermilion Gold",["eternal-gold"]="Eternal Gold",
        ["scarlet-hide"]="Scarlet Hide",["incurable-hide"]="Incurable Hide",["undying-hide"]="Undying Hide",
        ["crimson-iron"]="Crimson Iron",["sanguine-iron"]="Sanguine Iron",["sovereign-iron"]="Sovereign Iron",
        ["crimson-copper"]="Sanguar Resin",["crimson-leather"]="Sanguar Thread",["crimson-silver"]="Sanguar Oil",
        ["raw-bloodstone"]="Raw Bloodstone",["bloodvial-of-eldra"]="Bloodvial of Eldra",
        ["bloodvial-of-komaki"]="Bloodvial of Komaki",["bloodvial-of-rithva"]="Bloodvial of Rithva",
        ["bloodvial-of-sevira"]="Bloodvial of Sevira"
    };
    static bool ValidForge(Observation r)=>r.Forge is {Unit:>0 and <1e9,ExRate:>0 and <100000} f&&
        f.Id!=null&&ForgeNames.TryGetValue(f.Id,out var exact)&&r.Key==exact&&
        (f.Currency is "Div" or "Chaos"||f.Currency=="Ex"&&f.ExRate==1)&&
        r.Count==0&&r.Pairs==null&&r.ObservedAt==0&&r.Chanceable==null&&r.Properties==null&&r.Ex is >0 and <=1e9&&Abs(r.Ex-f.Unit*f.ExRate)<=r.Ex*1e-8;
    internal static List<Observation> ReadForgemarks(JsonElement root){
        var core=root.GetProperty("core");
        var currency=Str(core,"primary") switch{"divine"=>"Div","exalted"=>"Ex","chaos"=>"Chaos",_=>""};
        double rate=currency=="Ex"?1:NumProp(core.GetProperty("rates"),"exalted");
        if(currency==""||rate is <=0 or >=100000)throw new InvalidDataException("Unexpected Forgemarks reference currency");
        var items=root.GetProperty("items").EnumerateArray().ToArray();
        var lines=root.GetProperty("lines").EnumerateArray().ToLookup(x=>Str(x,"id"),StringComparer.Ordinal);
        var result=new List<Observation>();
        foreach(var (id,name) in ForgeNames){
            var matches=items.Where(x=>Str(x,"id")==id||Str(x,"name")==name).Take(2).ToArray();
            if(matches.Length!=1||Str(matches[0],"id")!=id||Str(matches[0],"name")!=name||
               Str(matches[0],"category")!="Forgemarks"||lines[id].Count()!=1)continue;
            var line=lines[id].Single();
            var unit=NumProp(line,"primaryValue");
            if(NumProp(line,"volumePrimaryValue")<=0)continue;
            var row=new Observation(name,unit*rate,0,Forge:new(id,currency,unit,rate));
            if(ValidForge(row))result.Add(row);
        }
        return result;
    }
    static async Task<Snapshot> Forgemarks(CancellationToken cancel){
        using var doc=await Get(ForgeUrl,cancel);
        var rows=ReadForgemarks(doc.RootElement);
        if(rows.Count==0)throw new InvalidDataException("No matched Forgemarks in this overview");
        return new(Settings.League,ForgeSource,Now,rows);
    }
    internal static Quote? ForgeQuote(Item item,Market market,long now){
        if(item.Family!="Currency"||item.Rarity!="Currency"||item.Stack<1||item.Class is not ("Currency" or "Stackable Currency"))return null;
        var matches=market.Look(item.Base,now).Where(x=>x.s.Source==ForgeSource&&ValidForge(x.row)).ToArray();
        if(matches.Length!=1)return null;
        var (row,snap)=matches[0];
        var f=row.Forge!;
        var total=row.Ex*item.Stack;
        if(total is <=0 or >1e9)return null;
        string unit=f.Unit<.0001?"<0.0001":f.Unit.ToString("0.####",Inv);
        string count=item.Stack==1?"1 unit":item.Stack+" units";
        string age=Age(snap.At,now);
        string value=item.Stack>1&&f.Currency=="Div"&&f.Unit*item.Stack>=1?
            Quote.Full(f.Unit*item.Stack)+" Div":Quote.Amount(total)+" Ex";
        var q=new Quote{ForgeAt=snap.At,Ex=total,Confidence="Low",Unit=unit+" "+f.Currency,
            Value="≈"+value,Basis="poe.ninja estimate",Alert=total>=10,
            Evidence=$"poe.ninja estimate · fetched {age} · {unit} {f.Currency} each. About {Quote.Full(total)} Ex for {count} before gold. Check current orders."};
        q.Lines.Add($"Forgemarks · {item.Base} · fetched {age}. {Quote.Full(f.Unit)} {f.Currency} per unit.");
        if(f.Currency!="Ex")q.Lines.Add($"Same overview · {Quote.Full(f.ExRate)} Ex per {f.Currency}.");
        q.Lines.Add("Historical reference only. Check the Currency Exchange for stock, price and gold cost.");
        return q;
    }
}
