namespace Facet;
internal sealed class Quote
{
    internal string Value="Unknown",Confidence="None",Basis="No price evidence",Evidence="";
    internal double? Ex;
    internal string? Unit;
    internal bool Thin,Disputed;
    internal long Hour,ForgeAt;
    internal double? ForgeConflictEx;
    internal PairPrice[] Rates=[];
    internal bool Reference,Alert;
    internal List<string> Lines=new();
    internal static string Amount(double ex)=>ex switch{
        <.01=>"<0.01",<10=>ex.ToString("0.##",Inv),<100=>ex.ToString("0.#",Inv),
        >=10000=>(ex/1000).ToString("0.#",Inv)+"k",_=>ex.ToString("0",Inv)};
    internal static string Full(double ex)=>ex<.01?ex.ToString("0.#####",Inv):ex.ToString("#,##0.##",Inv);
}
internal static class Pricing
{
    // A cross-rate is only as good as both legs. Recheck the settlement leg
    // in the same snapshot, including on an older cache loaded from disk.
    private static bool Supported(PairPrice pair, Snapshot hour){
        if(pair.Currency=="Ex")return pair.Native==pair.Ex;
        string key=pair.Currency=="Chaos"?"Chaos Orb":"Divine Orb";
        var rates=hour.Rows.Where(r=>r.Key==key).Take(2).ToArray();
        if(rates.Length!=1||rates[0].Pairs==null)return false;
        var direct=rates[0].Pairs!.Where(p=>p.Currency=="Ex").ToArray();
        return direct.Length==1&&direct[0].Count>=1000&&direct[0].Ex==direct[0].Native&&
            Abs(pair.Native*direct[0].Ex-pair.Ex)<=pair.Ex*1e-6;
    }
    private static bool Corroborated(Snapshot hour,List<PairPrice> usable,int stack){
        var main=usable[0];
        var deep=usable.Where(p=>p.Count>=Max(100L,10L*stack)).ToArray();
        if(deep.Length==0||!Supported(main,hour))return false;
        // A single liquid direct Ex market still qualifies. For a conversion
        // require another well-traded currency, not two copies of one pair.
        if(deep.Max(p=>p.Ex)>1.20*deep.Min(p=>p.Ex))return false;
        return main.Currency=="Ex"||deep.Skip(1).Any(p=>p.Currency!=main.Currency&&Supported(p,hour));
    }
    public static Quote Price(Item i,Market m,long now){
        var q=new Quote();
        if(i.Unidentified){
            q.Basis="Unidentified";q.Evidence="The drop tier does not reveal the individual rolls. Identify this item before comparing modifiers.";return q;
        }
        if(i.Variant is {} variant){
            q.Basis="Exact variant needed";
            q.Evidence="Name-only listings mix different jewels. "+variant.Definition.Goal+".";
            return q;
        }
        if(i.MapBase){
            q.Basis="Base only";q.Evidence="Compare the actual map effects manually. The base alone cannot establish a price.";return q;
        }
        if(i.Family=="Augment"||i.Family=="Currency"){
            var reference=Market.ForgeQuote(i,m,now);
            var entries=m.Look(i.Base,now).Where(p=>p.s.Source=="Exchange").ToArray();
            if(entries.Length!=1){
                if(reference!=null)return reference;
                q.Evidence="No recent qualifying pair. Check the in-game Currency Exchange for this exact item.";
                return q;
            }
            var (r,s)=entries[0];
            string hour=DateTimeOffset.FromUnixTimeSeconds(s.At).ToLocalTime().ToString("dd MMM HH:mm",Inv);
            var pairs=r.Pairs??[new PairPrice("Ex",r.Count,r.Ex,r.Ex)];
            q.Hour=s.At;
            q.Rates=pairs.OrderByDescending(p=>p.Count).Take(3).ToArray();
            q.Lines.Add($"PoE2Scout · hour starting {hour} local time. Each row is a separate market.");
            foreach(var p in pairs){
                string equiv=p.Currency=="Ex"?"":$"  ·  ≈{Quote.Full(p.Ex)} Ex at {Quote.Full(p.Ex/p.Native)} Ex/{p.Currency}";
                q.Lines.Add($"{p.Count:N0} units traded at {Quote.Full(p.Native)} {p.Currency} each"+equiv);
            }
            q.Lines.Add("Historical volumes only. Current orders, gold costs and a buyer for the full stack are unknown.");
            var usable=pairs.Where(p=>p.Count>=Max(10,i.Stack)).OrderByDescending(p=>p.Count).ToList();
            q.Alert=pairs.Any(p=>p.Ex>=10);
            q.Basis="Exchange data";
            if(usable.Count==0){
                q.Thin=true;q.Evidence="Too few units were exchanged to price this stack reliably. A few trades can distort these rates.";return q;
            }
            var main=usable[0];
            var other=usable.Skip(1).Where(p=>Max(p.Ex,main.Ex)/Min(p.Ex,main.Ex)>1.45).ToArray();
            q.Disputed=other.Length>0;
            if(q.Disputed){
                // Keep a small dissenting market visible too. A single
                // recommendation could otherwise leak into Ritual or a stack.
                var next=other[0];
                q.Rates=[main,next,..q.Rates.Where(x=>x!=main&&x!=next)];
                q.Evidence=$"Different markets in the same hour ({hour} local). Check live orders before selling.";
                q.Basis="Rates disagree";
                q.Value="Compare";
                return q;
            }
            if(reference?.Ex is {} estimate&&Max(estimate,main.Ex*i.Stack)>1.45*Min(estimate,main.Ex*i.Stack)){
                q.Disputed=true;q.ForgeConflictEx=estimate/i.Stack;q.Basis="Sources disagree";q.Value="Compare";
                q.Rates=[main,..q.Rates.Where(p=>p!=main)];
                q.Evidence=$"Scout trades averaged {Quote.Full(main.Ex)} Ex each. The poe.ninja estimate is {Quote.Full(estimate/i.Stack)} Ex. Check live orders.";
                q.Lines.AddRange(reference.Lines);
                return q;
            }
            q.Ex=main.Ex*i.Stack;q.Alert=q.Ex>=10;
            q.Unit=Quote.Amount(main.Native)+" "+main.Currency;
            q.Value="≈"+Quote.Amount(q.Ex.Value)+" Ex";q.Basis=i.Stack>1?$"Stack of {i.Stack}":"One unit";
            q.Confidence=now-s.At<=9000&&Corroborated(s,usable,i.Stack)?"Medium":"Low";
            string qualifier=main.Currency!="Ex"
                ?q.Confidence=="Medium"?" Same-hour conversion. Markets agree within 20%.":" Same-hour conversion."
                :"";
            q.Evidence=$"{main.Count:N0} units traded at {Quote.Full(main.Native)} {main.Currency} each. About {Quote.Full(q.Ex.Value)} Ex for {i.Stack} before gold."+qualifier;
            return q;
        }
        if(i.Unidentified){q.Evidence="Identify the item before comparing rolls.";return q;}
        if(!i.Unique){
            q.Evidence=i.Jewel?"The combination and its roll ranges set the price. Use the matched jewel search.":i.Rarity=="Normal"?
                "Compare plain bases at this item level. A possible unique outcome does not establish a base price.":"Modifier quality can flag a useful item. A currency estimate needs comparable listings.";
            return q;
        }
        if(i.Locked||i.Name==""||i.UniqueInfo==null||i.Uncertain){
            q.Evidence="Check this exact version manually. Normal, corrupted, sanctified and unidentified examples are not interchangeable.";
            return q;
        }
        if(i.IncompleteUnique||i.UniqueInfo.Lines.Length==0){
            q.Evidence="The complete set of variable properties could not be verified. Match the exact version and copy all modifiers.";return q;
        }
        var observations=m.Look(i.Name+"|"+i.Base,now).Where(x=>x.s.Source!="Exchange").ToList();
        bool variable=i.UniqueInfo.Variable||i.Jewel||i.Name is "Indigon" or "Scold's Bridle" or "Pledge of Absolution" or "Ventor's Gamble" or "Ingenuity" or "The Adorned" or "Against the Darkness" or "From Nothing" or "Kalandra's Touch" or "Megalomaniac" or "Temporalis" or "Widowhail";
        double[] rolls=i.Mods.Where(a=>a.Source=="unique").SelectMany(a=>a.Quality).ToArray();
        bool exceptional=rolls.Any(x=>x>=.95)||rolls.Any(x=>x<=.05)||i.Quality>20||i.SpecialBase;
        foreach(var (r,s) in observations){
            string source=s.Source.StartsWith("Ninja-")?"poe.ninja":"PoE2Scout";
            string when=r.ObservedAt>0?"6h period began "+Market.Age(r.ObservedAt,now):"fetched "+Market.Age(s.At,now);
            q.Lines.Add($"{source} · {Quote.Full(r.Ex)} Ex · {r.Count:N0} listings · {when}");
        }
        if(observations.Count>0)q.Basis="Listing data";
        var obs=observations.Where(x=>x.row.Count>=8).ToList();
        if(obs.Count==0){
            q.Evidence=observations.Count==0?"Public estimate unavailable. Compare the rolls on this exact unique.":"Fewer than eight listings per public source. Check this item individually.";
            q.Alert=observations.Any(x=>x.row.Ex>=10);return q;
        }
        var sorted=obs.Select(x=>x.row.Ex).Order().ToArray();
        double lower=sorted.First(),upper=sorted.Last();
        q.Alert=lower>=10||upper>=30;
        if(upper/lower>1.65){q.Disputed=true;q.Basis="Sources disagree";q.Evidence="The sources disagree substantially. Check rolls and the cheapest credible listings.";return q;}
        if(i.Name is "The Taming" or "The Watcher in the Dark"){
            q.Evidence="The observed listings include extra or modified properties. Compare the exact item and quality before pricing.";return q;
        }
        var properties=obs.Select(x=>x.row.Properties).FirstOrDefault(x=>x is {Length:>0});
        if(properties!=null&&!variable){
            var expected=properties.Where(x=>x.Length is >0 and <700).SelectMany(x=>x.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)).Select(p=>new Pattern(p)).Where(p=>p.Limits.Any(v=>v.Variable)).ToArray();
            var given=i.Mods.Where(a=>a.Source=="unique").SelectMany(a=>a.Lines).ToArray();
            if(expected.Length>0&&expected.Any(p=>!given.Any(p.ObservedFits))){
                q.Evidence="The variable properties in the listing data do not match this copy. Check the exact variant or changed ranges.";
                return q;
            }
        }
        if(variable||i.Mods.Any(x=>x.Issue.Length>0)||i.Augmented||i.SpecialBase){
            q.Evidence="Variants or roll-dependent effects matter here. The general listing averages below cannot price this copy.";return q;
        }
        q.Reference=true;
        q.Basis="Name + base only";
        q.Ex=sorted.Average();
        q.Confidence=obs.Count>=2&&obs.All(x=>x.row.Count>=30&&(x.row.ObservedAt==0||now-x.row.ObservedAt<43200))&&upper/lower<=1.2&&!exceptional&&rolls.Length==0&&i.UniqueInfo.Lines.Length>0&&i.Advanced?"Medium":"Low";
        q.Value=(upper/lower<1.08?"≈"+Quote.Amount(q.Ex.Value):Quote.Amount(lower)+"–"+Quote.Amount(upper))+" Ex";
        q.Evidence=exceptional?
            "This roll or version stands out. Use the reference only as context and search for similar rolls.":
            "General asking prices for this name and base. Feeds can share listings. Individual rolls, sellers and sales are unverified.";
        return q;
    }
}
// Optional manually checked comparables. No direct or background requests to the trade site.
internal static class Manual
{
    internal sealed record Entry(string Seller,double Ex);
    internal static bool Compatible(Item x,Item y,out string why)
    {
        why="";
        if(x.Variant!=null||y.Variant!=null||x.MapBase||y.MapBase){why="Compare this version manually";return false;}
        if(!x.Gear||!y.Gear||x.Rarity!=y.Rarity||x.Base!=y.Base||x.Unique&&x.Name!=y.Name||x.Family!=y.Family){why="Different base, rarity or version";return false;}
        if(x.Unidentified||y.Unidentified||x.Partial||y.Partial||x.Locked||y.Locked||x.SpecialBase||y.SpecialBase||x.Fractured!=y.Fractured||x.Radius!=y.Radius){
            why="Restricted, incomplete or different state";return false;}
        if(x.Unique&&(x.UniqueInfo==null||x.UniqueInfo.Lines.Length==0||x.IncompleteUnique||y.IncompleteUnique||x.UniqueInfo.Variable||x.Jewel||x.Mods.Any(m=>m.Issue!="")||y.Mods.Any(m=>m.Issue!=""))){why="Variable or unrecognised unique";return false;}
        if(x.Quality>20||y.Quality>20||x.Quality!=y.Quality&&x.Rarity=="Normal"||x.Sockets!=y.Sockets||x.CharmSlots!=y.CharmSlots||x.Augmented||y.Augmented||x.Rarity=="Normal"&&x.Level!=y.Level||x.Rarity is "Magic" or "Rare"&&!x.Jewel&&(x.Open("Prefix")>0||x.Open("Suffix")>0)&&x.Level!=y.Level){
            why="Quality, sockets or item level differ";return false;}
        if(x.Open("Prefix")!=y.Open("Prefix")||x.Open("Suffix")!=y.Open("Suffix")){why="Different open slots";return false;}
        if(x.Mods.Count!=y.Mods.Count||x.Mods.Count==0&&x.Rarity!="Normal"){why="Different modifier count";return false;}
        var left=new List<Affix>(y.Mods);
        foreach(var a in x.Mods){
            var b=left.FirstOrDefault(b=>b.Source==a.Source&&b.Id==a.Id&&b.Side==a.Side&&b.EffectiveTier==a.EffectiveTier);
            if(b==null||b.Lines.Count!=a.Lines.Count){why="Different modifier families or tiers";return false;}
            left.Remove(b);
            foreach(var l in a.Lines){
                var r=b.Lines.FirstOrDefault(l2=>l2.Shape==l.Shape&&l2.RadiusGroup==l.RadiusGroup&&l2.Conditional==l.Conditional);
                if(r==null||l.Values.Length!=r.Values.Length){why="Different stat";return false;}
                for(int j=0;j<l.Values.Length;j++){
                    var v=l.Values[j];var u=r.Values[j];var span=v.Range;
                    if(v.Range!=u.Range||Abs(v.Value-u.Value)>(span is {} p?(p.Hi-p.Lo)*.15:0)+.0001||
                       span is {} t&&((v.Value==t.Hi)!=(u.Value==t.Hi)||(v.Value==t.Lo)!=(u.Value==t.Lo))){why="Roll or breakpoint differs";return false;}
                }
            }
        }
        if(x.Pdps>0&&Abs(x.Pdps-y.Pdps)/x.Pdps>.08||x.Edps>0&&Abs(x.Edps-y.Edps)/x.Edps>.08||
           x.Armour>0&&Abs(x.Armour-y.Armour)>.1*x.Armour||x.Es>0&&Abs(x.Es-y.Es)>.1*x.Es||x.Evasion>0&&Abs(x.Evasion-y.Evasion)>.1*x.Evasion)
        {why="Different weapon or defence result";return false;}
        return true;
    }
    public static Quote Evaluate(IEnumerable<Entry> entries){
        var prices=entries.Where(x=>x.Ex>0&&x.Ex<1e8&&double.IsFinite(x.Ex)&&x.Seller.Trim().Length>0)
             .GroupBy(x=>x.Seller.Trim(),StringComparer.OrdinalIgnoreCase).Select(g=>g.Min(x=>x.Ex)).Order().ToList();
        var q=new Quote{Basis="Manual prices"};
        if(prices.Count<5){q.Evidence="Need at least five distinct sellers of close matches.";return q;}
        double Median(List<double> vs)=>vs.Count%2==1?vs[vs.Count/2]:(vs[vs.Count/2]+vs[vs.Count/2-1])/2;
        double med=Median(prices);var kept=prices.Where(x=>x>=med/2&&x<=med*2).ToList();
        if(kept.Count<5||kept.Count<.75*prices.Count||kept[^1]/kept[0]>2.5||Median(kept.Skip(1).ToList())/med>1.22){
            q.Evidence="Too much variation, too few close prices, or the result changes when the cheapest seller is removed.";return q;}
        double lo=kept[(kept.Count-1)/4],hi=kept[(int)Ceiling(.75*(kept.Count-1))];
        q.Value=(lo==hi?"≈"+Quote.Amount(lo):Quote.Amount(lo)+"–"+Quote.Amount(hi))+" Ex";q.Ex=Median(kept);q.Alert=q.Ex>=10;
        q.Confidence=kept.Count>=9&&hi/lo<=1.3?"Medium":"Low";
        q.Evidence=$"Middle half of {kept.Count} seller prices from the current comparison. {prices.Count-kept.Count} outlier(s) removed. Asking prices can go unfilled.";
        return q;
    }
}
