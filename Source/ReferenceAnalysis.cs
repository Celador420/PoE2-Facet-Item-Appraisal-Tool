namespace Facet;

internal sealed record IndexedPair(ReferenceRule Rule,Affix First,Affix Second,bool Strong,bool Useful)
{
    internal Combination AsCombination=>new(First,Second,Rule.Title,Rule.Why,Strong,Useful);
    internal bool Same(Combination? p)=>p!=null&&p.Contains(First)&&p.Contains(Second);
    internal string Grade=>Strong?"High rolls":Useful?"Useful pair":"Lower rolls";
}

internal sealed partial class ReferenceBook
{
    internal IndexedPair[] FindPairs(Item i){
        if(i.Reference is not {} b||!Combinations.Eligible(i)||i.Partial||i.MapBase||i.Locked||
           i.Fractured||i.Level<1||i.Kind is "Charm" or "Flask")return [];
        bool Valid(Affix a)=>a.Clear&&!a.Special&&a.Source=="explicit"&&a.Def is {} d&&Ids[b.Pool].Contains(d.Id)&&
            Mods.TryGetValue(d.Id,out var row)&&row.SideName==a.Side&&row.Level<=i.Level&&row.Family==a.Id&&
            a.Lines.All(l=>!l.Conditional&&!l.OutOfRange);
        var aff=i.Explicits.Where(Valid).ToArray();
        if(aff.Length<2)return [];
        var hits=new List<IndexedPair>();
        foreach(var rule in Rules){
            if(!rule.Slots.Contains(b.Slot)||!rule.Pools.Contains(b.Pool))continue;
            foreach(var x in aff.Where(t=>rule.Need[0].Contains(t.Id)))
            foreach(var y in aff.Where(t=>rule.Need[1].Contains(t.Id))){
                if(x==y||x.Id==y.Id||x.Def!.Exclusions.Intersect(y.Def!.Exclusions).Any()||
                    x.Def.Blocked.Intersect(y.Def.Tags).Any()||y.Def.Blocked.Intersect(x.Def.Tags).Any())continue;
                // Cross-check against the ordinary tier order for this exact base.
                int Place(Affix a){
                    var list=Families[b.Pool].FirstOrDefault(f=>f[0].Family==a.Id&&f[0].SideName==a.Side);
                    if(list==null)return 0;
                    return Array.FindIndex(list,r=>r.Id==a.Def!.Id)+1;
                }
                int left=Place(x),right=Place(y);
                if(left<1||right<1||x.EffectiveTier is int xt&&left!=xt||y.EffectiveTier is int yt&&right!=yt)continue;
                bool High(Affix t)=>!t.IsVariable||t.Within>=.75;
                bool strong=left==1&&right==1&&High(x)&&High(y)&&(x.IsVariable||y.IsVariable);
                bool useful=strong||Max(left,right)<=2&&(x.Within??1)>=.40&&(y.Within??1)>=.40;
                hits.Add(new(rule,x,y,strong,useful));
            }
        }
        // Never allow multiple choices for the same pattern to inflate synergy.
        return hits.OrderByDescending(x=>x.Strong).ThenByDescending(x=>x.Useful)
            .ThenByDescending(x=>Min(x.First.Strength??0,x.Second.Strength??0))
            .DistinctBy(x=>x.Rule.Title).ToArray();
    }
    internal void Match(Result a,List<Fit> fits){
        var it=a.Item;
        a.Indexed=FindPairs(it);
        if(a.Indexed.Length==0)return;
        // A deeper curated profile can cover more rolls than one catalogue pair.
        // Do not discard it or force unrelated stats into a comparison.
        if(a.Pair!=null){
            a.Indexed=a.Indexed.OrderByDescending(m=>m.Same(a.Pair)).ToArray();
            if(a.Pair.WorthReview||a.Indexed[0].Same(a.Pair)||!a.Indexed[0].Strong)return;
        }
        var best=a.Indexed[0];
        var peer=fits.FirstOrDefault(f=>f.Members.ContainsKey(best.First)&&f.Members.ContainsKey(best.Second));
        if(it.Kind!="Relic"){
            if(!best.Useful||a.Fit.Count>=3&&(peer==null||peer.Count<a.Fit.Count))return;
            if(a.Fit.Count>=2&&peer==null&&!best.Strong)return;
        }
        a.Pair=best.AsCombination;
        a.Fit=peer??new Fit(best.Rule.Title,new(){{best.First,1},{best.Second,1}},2,it.Explicits.Count());
    }
    internal void AddLevels(Result a){
        var i=a.Item;
        if(i.Reference is not {} b||i.Unique||!i.Gear||i.Unidentified||i.Level<1||
           i.SpecialBase&&!(i.BaseInfo?.RingPool==true&&i.Rarity=="Normal")||
           i.Partial||i.Locked||i.Augmented||i.Fractured)return;
        a.Levels=i.OrdinaryLevels??=Thresholds(b,i.Level,i.Explicits.Where(x=>x.Clear&&x.Def!=null&&Ids[b.Pool].Contains(x.Def.Id)).Select(x=>x.Id).ToHashSet());
        if(a.Levels.Length==0)return;
        if(i.SpecialBase){
            a.Method="This transformed base has a mixed pool. The level table is for reference only. Confirm its ring and body armour restrictions in game.";
            return;
        }
        if(i.MapBase){
            a.Quality="Base only";a.RollHint="iLvl "+i.Level;a.Synergy="Map pool";a.SynergyHint="Check effects";
            a.Set(Verdict.Review,"Check map effects",$"{a.Levels.Count(t=>t.Here!=null)} ordinary families at iLvl {i.Level}. Individual map effects need a manual check.");
            a.Method="This is an item-level reference. It does not rate map difficulty, rewards or modifier combinations.";
            return;
        }
        if(i.Rarity=="Normal"){
            var top=a.Levels[0];
            a.ReferenceHint=top.Compact;
            if(i.Kind=="Relic"){
                a.Set(Verdict.Base,"Trial relic base",top.Compact);
                a.Synergy="Trial relic";a.SynergyHint=Shape(i);a.Method="Relic footprint determines the allowed prefix and suffix pools.";
            }else if(a.Verdict==Verdict.Routine||(a.Title is "Check crafting base" or "Inspect base")&&i.Quality<=20&&i.Sockets<=i.BaseInfo!.NormalSockets){
                a.Reason=top.Compact;
            }
        }else if(a.Indexed.FirstOrDefault() is {} hit&&i.Kind!="Relic"){
            a.ReferenceHint=hit.Rule.Title+" · "+hit.Grade.ToLowerInvariant();
            if(hit.Strong&&a.Title=="Investigate"&&(i.Kind=="Shield"||a.Reason.StartsWith("3 modifiers work",StringComparison.Ordinal)))
                a.Reason=JewelReport.Short(Join(hit.AsCombination.Summary,i.Kind=="Shield"?i.Defences:i.Dps),140);
        }
    }
    internal static string Shape(Item i)=>i.Reference?.Size is {} s?s+" · "+i.Reference.Kind+" relic":"Relic";
    internal static void Relic(Result a){
        var it=a.Item;
        a.Method="Compare the same relic shape. A magic relic has room for one prefix and one suffix.";
        if(it.Partial||it.SpecialBase||it.Locked||it.Rarity!="Magic"){
            a.Set(Verdict.Review,"Check relic manually","Verify the original relic name, item level and modifier ranges.");
            a.Synergy="Unverified";a.SynergyHint=Shape(it);return;
        }
        if(a.Indexed.FirstOrDefault() is {} hit){
            var pair=hit.AsCombination;
            a.Synergy=hit.Strong?"Strong pair":hit.Useful?"Useful pair":"Trial pair";
            a.SynergyHint=Shape(it);
            a.Set(hit.Strong?Verdict.Investigate:Verdict.Review,hit.Rule.Title,JewelReport.Short(pair.Summary,152));
        }else{
            a.Synergy="Trial relic";a.SynergyHint=Shape(it);
            var pick=it.Explicits.OrderByDescending(m=>m.Strength??0).FirstOrDefault();
            var text=pick?.Lines.FirstOrDefault()?.Display??"Compare the same relic shape.";
            a.Set(Verdict.Review,"Compare trial relic",Join(text,a.Slots));
        }
    }
}
