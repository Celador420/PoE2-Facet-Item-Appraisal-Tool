namespace Facet;
internal sealed class Resolver(Catalogue c)
{
    static int[]? MatchLines(Affix a,ModDef m)
    {
        if(a.Lines.Count!=m.Lines.Length)return null;
        int[] order=new int[a.Lines.Count];bool[] used=new bool[order.Length];
        for(int i=0;i<order.Length;i++){
            int index=Array.FindIndex(m.Patterns,x=>x.Fits(a.Lines[i],wholeSteps:ReferenceBook.IntegerSteps.Contains(m.Id)));
            // Old jewellery keeps its original bounds. Only accept those exact printed
            // bounds. A plain copy with no range cannot establish a legacy roll.
            if(index<0&&a.Lines[i].Values.Any(v=>v.Range!=null))
                index=Array.FindIndex(m.LegacyPatterns,x=>x.Fits(a.Lines[i]));
            if(index<0||used[index])return null;
            used[index]=true;order[i]=index;
        }
        return order;
    }
    static string TradeType(Affix a)=>a.Source switch{"unique" or "genesis"=>"explicit",_=>a.Source};
    void AssignId(Affix a,StatLine l,string hash="")
    {
        string type=TradeType(a);
        if(l.Conditional){
            var scoped=l.ScopeTerms.SelectMany(t=>t.Trade.GetValueOrDefault(type)??[]).Distinct().ToArray();
            if(scoped.Length==1)l.TradeId=scoped[0];
            return;
        }
        string direct=type+".stat_"+hash;
        if(hash!=""&&c.TradeIds.Contains(direct)){l.TradeId=direct;return;}
        var options=l.Terms.SelectMany(t=>t.Trade.GetValueOrDefault(type)??[]).Distinct().ToArray();
        if(options.Length==1&&hash=="")l.TradeId=options[0];
    }
    static void FillRange(StatLine l,Pattern p){
        l.Template=p.Raw;
        for(int i=0;i<l.Values.Length;i++)if(l.Values[i].Range==null && p.Limits[i].Variable)
            l.Values[i]=l.Values[i] with{Range=p.Limits[i]};
    }
    // A normal copy can merge two separate ordinary modifiers into one printed value.
    // Gold rings and amulets can have item rarity on both the prefix and suffix side.
    static bool CouldBeCombined(Affix a,Item it,ModPool pool,BaseInfo b){
        if(a.Header!=""||a.Source!="explicit"||a.Lines.Count!=1||a.Lines[0].Values.Length!=1||
           a.Lines[0].Values[0].Range!=null||it.Jewel||it.Rarity is not ("Rare" or "Magic"))return false;
        var line=a.Lines[0];
        var same=pool.ByShape.GetValueOrDefault(line.Shape);
        if(same==null)return false;
        var rows=same.Where(m=>m.Kind=="Item"&&m.Lines.Length==1&&m.Patterns[0].Limits.Length==1&&
            !m.Genesis(b)&&(it.Level==0||m.Level<=it.Level)).ToArray();
        foreach(var x in rows.Where(m=>m.Side=="Prefix")){
            foreach(var y in rows.Where(m=>m.Side=="Suffix")){
                if(x.Group==y.Group||x.Exclusions.Intersect(y.Exclusions).Any())continue;
                var first=x.Patterns[0].Limits[0];var second=y.Patterns[0].Limits[0];
                if(line.Values[0].Value>=first.Lo+second.Lo&&line.Values[0].Value<=first.Hi+second.Hi)return true;
            }
        }
        return false;
    }
    public void Resolve(Item it)
    {
        if(it.Variant!=null||it.MapBase)return;
        var b=it.BaseInfo;
        ModPool? pool=b!=null?c.Pool(b):null;
        Pattern[] natural=(it.UniqueInfo?.ImplicitLines is {Length:>0} implicitLines?implicitLines:b?.OrdinaryImplicits??[])
            .Distinct().Select(x=>new Pattern(x)).ToArray();
        Pattern[] patterns=it.UniqueInfo?.Lines.Select(x=>new Pattern(x)).ToArray()??[];
        Pattern[] checkOnly=it.UniqueInfo?.CheckOnly?.Select(x=>new Pattern(x)).ToArray()??[];
        foreach(var a in it.Mods){
            if(a.Lines.Any(l=>l.OutOfRange)){
                a.Conflict=true;a.Issue="Roll outside the copied range";it.Warn("At least one roll falls outside its copied range.",true);
            }
            if(!a.Explicit){
                foreach(var line in a.Lines){
                    AssignId(a,line);
                    if(a.Source=="implicit"&&!it.Locked&&!it.SpecialBase&&!it.Augmented){
                        var options=natural.Where(p=>p.Fits(line)).ToArray();
                        if(options.Length==1)FillRange(line,options[0]);
                    }
                    if(a.Source=="unique"&&!it.Locked){
                        var possible=patterns.Where(p=>p.Fits(line)).ToArray();
                        if(it.Name=="Doryani's Prototype"&&line.Shape=="#% to lightning resistance")line.Direction=-1;
                        if(it.Name=="Hateforge"&&line.Shape=="# to maximum rage")line.Direction=0;
                        if(possible.Length==0&&checkOnly.Any(t=>t.Shape==line.Shape)){
                            a.Issue="Check version";
                            it.Warn("A property may belong to another version. Compare the exact item. No range is inferred for that property.",true);
                        }else if(possible.Length==1&&it.UniqueInfo?.Variable==false&&!it.Augmented)FillRange(line,possible[0]);
                        else if(possible.Length==0&&patterns.Length>0&&line.Values.Length>0&&!line.Conditional){
                            a.Issue="Check variant";it.Warn("Some unique properties differ from the current template. Compare the exact variant.");
                        }
                    }
                }
                continue;
            }
            if(pool==null||b==null){a.Unknown=true;a.Issue="Unknown base";continue;}
            var first=a.Lines[0];
            if(CouldBeCombined(a,it,pool,b)){
                a.Unknown=true;a.Issue="Possible combined prefix and suffix";
                it.Warn("One value could be the total of two modifiers. Use Ctrl + Alt + C to check the split.");
                continue;
            }
            var candidates=(pool.ByShape.GetValueOrDefault(first.Shape)??[])
              .Where(m=>a.Side==""||a.Side==m.Side)
              .Where(m=>m.Kind!="Veiled"||a.Source=="desecrated")
              .Select(m=>(m,order:MatchLines(a,m))).Where(x=>x.order!=null).ToArray();
            if(it.Kind=="Relic"&&!it.Russian&&it.Rarity=="Magic"&&it.RawBase!=it.Base){
                // Plain magic relic names can separate tiers whose numeric endpoints overlap.
                var named=candidates.Where(x=>ReferenceBook.MagicNameFits(it,x.m)).ToArray();
                if(named.Length>0)candidates=named;
                else if(candidates.Length>0){a.Conflict=true;a.Issue="Magic name disagrees with relic roll";}
            }
            if(a.Name.Length>0&&!it.Russian){
                var named=candidates.Where(x=>x.m.Name.Is(a.Name)).ToArray();
                if(named.Length>0)candidates=named;
                else if(a.Source=="explicit"&&candidates.Length>0){
                    a.Conflict=true;a.Issue="Name differs from the base pool";
                }
            }
            if(candidates.Length>1&&a.Source=="desecrated"&&candidates.Any(x=>x.m.Kind=="Veiled"))
                candidates=candidates.Where(x=>x.m.Kind=="Veiled").ToArray();
            if(candidates.Length==0&&a.Source is "crafted" or "fractured" or "desecrated"&&a.Name!=""&&a.Side!=""){
                var specials=(c.Extras.ByShape.GetValueOrDefault(first.Shape)??[])
                   .Where(m=>m.Side==a.Side&&(m.Name.Is(a.Name)||it.Russian))
                   .Select(m=>(m,order:MatchLines(a,m))).Where(x=>x.order!=null).ToArray();
                if(specials.Length==1){
                    var def=specials[0].m;
                    string? src=def.Essences.FirstOrDefault(e=>e.StartsWith(b.Type+"|",StringComparison.Ordinal));
                    a.Special=true;
                    if(src!=null)a.Issue=src.Split('|')[1];
                    else{a.Issue="Special roll · source unchecked";a.Unknown=true;}
                    a.Def=def;
                    for(int i=0;i<a.Lines.Count;i++){
                        int j=specials[0].order![i];
                        FillRange(a.Lines[i],def.Patterns[j]);AssignId(a,a.Lines[i],def.Hashes[j]);
                    }
                    continue;
                }
            }
            if(candidates.Length!=1){
                a.Unknown=true;
                a.Issue=candidates.Length>1?"More than one possible affix":
                    a.Source is "desecrated" or "crafted" or "fractured"?"Special pool unverified":"Unmatched in this base pool";
                foreach(var l in a.Lines)AssignId(a,l);
                continue;
            }
            var (d,order)=candidates[0];
            a.Def=d;a.Side=d.Side;
            if(a.Name=="")a.Name=d.Name;
            bool conditional=d.Genesis(b);
            if(conditional&&a.Source=="explicit")a.Source="genesis";
            a.Special=conditional||a.Source is "crafted" or "desecrated" or "fractured";
            for(int j=0;j<a.Lines.Count;j++){
                var l=a.Lines[j];int index=order![j];
                if(index<d.LegacyPatterns.Length&&l.Values.Any(v=>v.Range!=null)&&
                   !d.Patterns[index].Fits(l)&&d.LegacyPatterns[index].Fits(l)){
                    a.Legacy=true;
                    it.Warn("Legacy modifier. Roll quality uses the printed range. Current crafting limits can differ.");
                }
                FillRange(l,a.Legacy&&index<d.LegacyPatterns.Length?d.LegacyPatterns[index]:d.Patterns[index]);
                if(d.Kind=="Relic")ReferenceBook.ResolveRelic(l,d);
                else AssignId(a,l,d.Hashes[index]);
                if(l.Direction==0&&l.Values.Any(v=>v.Range!=null)&&d.Kind is "Item" or "Jewel"&&
                   !l.Shape.Has("cost")&&!l.Shape.Has("duration")&&!l.Shape.Has("reduced")&&!l.Shape.Has("lose")&&!l.Shape.Has("less")&&!l.Shape.Has("damage taken")&&!l.Shape.Has("slower")){
                    // A normal pool affix with an ascending beneficial magnitude.
                    if(l.Shape.Has("increased")||l.Shape.Has("gain")||l.Shape.Has("penetrates")||l.Shape.Has("to level")||l.Shape.Has("resistance")||l.Shape.StartsWith("# to "))l.Direction=1;
                }
            }
            var tiers=pool.ByGroup[d.Group].Where(t=>t.Kind==d.Kind&&t.Side==d.Side&&t.Genesis(b)==conditional)
                .Select(m=>m.Level).Distinct().OrderDescending().ToArray();
            if(d.Kind!="Veiled"&&tiers.Length>1){
                a.TierCount=tiers.Length;a.Tier=Array.IndexOf(tiers,d.Level)+1;
                a.Inferred=a.PrintedTier==null;
                if(it.Level>0&&tiers.Any(x=>x<=it.Level))a.BestAllowed=Array.FindIndex(tiers,x=>x<=it.Level)+1;
                if(a.PrintedTier!=null&&a.PrintedTier!=a.Tier){
                    a.Conflict=true;a.Issue=$"Copied T{a.PrintedTier} differs from pool T{a.Tier}";
                }
            }else if(d.Kind!="Veiled"){
                a.TierCount=1;
                if(a.PrintedTier is >1&&it.Reference!=null){a.Conflict=true;a.Issue="Only one normal range on this base";}
            }
            if(d.Level>it.Level&&it.Level>0&&!a.Special){
                a.Conflict=true;a.Issue="Below normal item level "+d.Level;
            }
            // Normal copies often add together hybrid and standalone stats.
            if(a.Header.Length==0 && !it.Jewel && a.Lines.Count==1 && pool.ByShape[first.Shape].Any(m=>m.Lines.Length>1&&m.Kind!="Veiled"
                    &&m.Patterns.Any(p=>p.Shape==first.Shape&&p.Limits.Length==first.Values.Length&&p.Limits.Select((r,i)=>first.Values[i].Value>=r.Lo).All(x=>x)))){
                a.Unknown=true;a.Issue="Could include a hybrid stat";a.Tier=a.TierCount=a.BestAllowed=null;
                for(int k=0;k<first.Values.Length;k++)first.Values[k]=first.Values[k] with{Range=null};
                first.Template="";
            }
        }
        if(it.Kind=="Relic"&&!it.Unique&&!it.Unidentified)ReferenceBook.CheckRelic(it);
        if(it.Unique&&!it.Locked&&!it.Unidentified&&it.UniqueInfo is {Variable:false}){
            var lines=it.Mods.Where(a=>a.Source=="unique").SelectMany(a=>a.Lines).ToList();
            // The absence of a positive, variable property is meaningful. A zero roll may be omitted in game.
            it.IncompleteUnique=patterns.Any(p=>p.Limits.Any(v=>v.Variable&&!v.Fits(0))&&!lines.Any(x=>p.Shape==x.Shape));
            if(it.IncompleteUnique)it.Warn("A variable property in the current template is missing. Check the original copy and version before pricing.");
        }
        var matched=it.Explicits.Where(a=>a.Def!=null).ToArray();
        foreach(var repeated in matched.GroupBy(x=>x.Id).Where(g=>g.Count()>1)){
            foreach(var a in repeated){a.Conflict=true;a.Issue="Repeated modifier family";}
        }
        foreach(var group in matched.SelectMany(a=>a.Def!.Exclusions.Select(g=>(a,g))).GroupBy(x=>x.g).Where(g=>g.Select(x=>x.a).Distinct().Count()>1)){
            foreach(var pair in group){
                pair.a.Conflict=true;
                pair.a.Issue="Shares a restricted modifier group";
            }
            it.Warn("Two properties share an exclusion group. They cannot normally roll together.",true);
        }
        if(it.Capacity>0&&(it.Explicits.Count(m=>m.Side=="Prefix")>it.Capacity||it.Explicits.Count(m=>m.Side=="Suffix")>it.Capacity||it.Explicits.Count()>it.Capacity*2))
            it.Warn("Modifier count exceeds the normal capacity. Check the original item.",true);
        if(it.Explicits.Any(m=>m.Conflict))it.Warn("Clipboard and reference data disagree. Copied tiers take precedence. Review flagged lines.");
        if(it.Explicits.Any(m=>m.Unknown))it.Warn("Some lines cannot be verified together. A special mod or hybrid may be involved.");
        if(it.Mods.Any(x=>x.Source=="genesis"))it.Warn("Genesis Tree stats need special crafting. They are excluded from normal crafting targets.");
        if(it.Explicits.Any(x=>x.Source is "crafted" or "desecrated"))it.Warn("Special crafting sources can have different restrictions.");
        if(it.Fractured&&!it.Mods.Any(a=>a.Source=="fractured"))it.Warn("The fractured line is not marked. Check the lock manually.",true);
        if(it.BaseInfo?.Sub=="Radius"){
            it.Warn("Each bonus needs its matching allocated passives in range. Check radius and passive type on the actual tree.");
            if(it.Explicits.SelectMany(m=>m.Lines).Any(l=>l.Conditional&&l.ScopeTerms.Count==0))
                it.Warn("Could not verify the passive type for every bonus. Compare the original lines.",true);
        }else if(!it.Unique&&it.Explicits.SelectMany(m=>m.Lines).Any(l=>l.Conditional)){
            it.Warn("Unexpected radius bonus on this base. Check the original.",true);
        }
        if(it.Augmented)it.Warn("Catalyst or special quality can change displayed rolls. Check raw ranges before comparing.");
        if(it.Gear&&it.Rarity=="Normal"&&it.Explicits.Any())it.Warn("A normal base contains unexpected explicit lines.",true);
    }
    // Candidate families are illustrative, never a crafting guarantee.
    public (ModDef? now,ModDef? next) Target(Item it,string group){
        if(it.BaseInfo is not {} b||it.Locked||it.SpecialBase||it.Unidentified||it.Unique||it.Partial||it.Level<=0||it.Jewel)return (null,null);
        var available=c.Pool(b).ByGroup.GetValueOrDefault(group)??[];
        var added=it.Explicits.Where(a=>a.Def!=null).SelectMany(a=>a.Def!.Tags).ToHashSet();
        if(it.Explicits.Any(x=>x.Def?.Group==group))return (null,null);
        var occupied=it.Explicits.Where(a=>a.Def!=null).SelectMany(a=>a.Def!.Exclusions).ToHashSet();
        var valid=available.Where(m=>m.Kind=="Item"&&!m.Genesis(b)&&!m.Blocked.Any(added.Contains)&&!m.Exclusions.Any(occupied.Contains)
            &&(it.Rarity=="Normal"||it.Open(m.Side)>0)).ToArray();
        return(valid.FirstOrDefault(m=>m.Level<=it.Level),valid.LastOrDefault(m=>m.Level>it.Level));
    }
}
