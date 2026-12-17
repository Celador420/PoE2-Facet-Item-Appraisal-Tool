namespace Facet;

// A trade note belongs to one listing. It never sets an item's automatic valuation.
internal sealed record Listing(double Amount,string Currency,double? Ex,string Hint)
{
    static readonly Regex Note=Rx(@"(?im)^[ \t]*Note:[ \t]*(.*?)[ \t]*\r?$");
    static readonly Regex Fixed=Rx(@"^~(?:b/o|price)\s+([0-9]{1,8}(?:\.[0-9]{1,4})?)\s+(exalted|divine|chaos)$",RegexOptions.IgnoreCase);
    public string ExField=>Ex?.ToString("0.####",Inv)??"";
    public static Listing? Read(string text,Market m,long now){
        if(!Parser.LooksLike(text))return null;
        var notes=Note.Matches(text);
        if(notes.Count!=1)return null;
        var match=Fixed.Match(notes[0].Groups[1].Value.Trim());
        if(!match.Success||!double.TryParse(match.Groups[1].Value,NumberStyles.AllowDecimalPoint,Inv,out var v)||v<=0||v>=1e8)return null;
        var curr=match.Groups[2].Value.ToLowerInvariant() switch{"divine"=>"Div","chaos"=>"Chaos",_=>"Ex"};
        string claim=v.ToString("0.####",Inv)+" "+curr;
        if(curr=="Ex")return new(v,curr,v,claim+" in the copied note. Check the listing.");
        var market=m.Look(curr=="Div"?"Divine Orb":"Chaos Orb",now).Where(p=>p.s.Source=="Exchange").ToArray();
        if(market.Length==1&&market[0].row.Pairs?.FirstOrDefault(p=>p.Currency=="Ex") is {Count:>=1000} rate&&
            v*rate.Ex is >=.0001 and <1e8){
            string age=Market.Age(market[0].s.At,now);
            double result=Round(v*rate.Ex,4);
            return new(v,curr,result,$"{claim} ≈ {Quote.Full(result)} Ex · exchange hour {age}. Check the rate.");
        }
        return new(v,curr,null,claim+" in the copied note. Enter the equivalent in Ex.");
    }
}
