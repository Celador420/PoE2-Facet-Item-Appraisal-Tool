using FacetLink;
namespace Facet;

// For paired rare gear, start with the benefit a buyer can actually filter.
// Keep the full set of affixes in the editor. Only the initial query is reduced.
internal static class GearComparison
{
    // Keep an assessment of practical use separate from crafting restrictions.
    // This text never claims a market price or a sale.
    internal static void Describe(Result a){
        var i=a.Item;
        if(i.Rarity!="Rare"||i.Jewel||i.Unidentified||i.Partial||!i.Advanced||
           i.Mirrored||i.Sanctified||i.Unmodifiable||i.SpecialBase&&!i.Runeforged)return;
        var lines=i.Explicits.SelectMany(m=>m.Lines).Where(x=>!x.Conditional&&x.Values.Length==1&&!x.OutOfRange).ToArray();
        double Value(string shape)=>lines.Where(x=>x.Shape==shape).Sum(x=>x.Values[0].Value);
        double life=Value("# to maximum life"),spirit=Value("# to spirit");
        var level=lines.FirstOrDefault(x=>x.Shape.Contains("to level of all")&&x.Values[0].Value>0);
        string? note=null;
        if(i.Runeforged)note=Highlights.Short(a)+". Match the Runeforged base and Ward.";
        else if(i.Kind=="Helmet"&&level!=null&&(life>=60||i.Es>=100))
            note=Join(level.Display,life>0?"+"+F(life)+" Life":null,i.Defences);
        else if(spirit>=30&&(i.Es>=100||life>=60||i.Kind is "Ring" or "Amulet")){
            note=Join("+"+F(spirit)+" Spirit",life>0?"+"+F(life)+" Life":null,i.Defences,level?.Display);
            if(level!=null)note+=". Check the skill bonus separately.";
        }else if(i.Corrupted&&Value("#% increased cast speed")>0&&Value("#% increased spell damage")>0){
            note=Join(F(Value("#% increased spell damage"))+"% spell damage",F(Value("#% increased cast speed"))+"% cast speed",
                Value("#% increased mana regeneration rate")>0?F(Value("#% increased mana regeneration rate"))+"% mana regen":null);
        }else if(i.Fractured&&i.Kind is "Ring" or "Amulet" or "Belt"){
            var totals=EffectiveStats.Read(i.Mods.Where(x=>x.Source=="implicit"||x.Explicit).SelectMany(x=>x.Lines).Select(x=>x.Display));
            var attr=totals.Attributes.OrderByDescending(x=>x.Value).First();
            if(totals.Elemental>=30&&attr.Value>=20)
                note="+"+attr.Value+" total "+attr.Name+" · "+totals.Elemental+"% total elemental resistance";
        }else if(i.Fractured&&i.Pdps+i.Edps>=25)note=i.Dps;
        if(string.IsNullOrEmpty(note))return;
        if(i.Fractured)note=note.TrimEnd('.')+". Check the fracture separately.";
        if(i.Corrupted)note=note.TrimEnd('.')+". Compare corrupted copies.";
        if(i.Augmented)note=note.TrimEnd('.')+". Check catalyst quality.";
        if(a.Verdict==Verdict.Investigate&&!i.Fractured&&!i.SpecialBase)return;
        a.Set(i.Fractured?Verdict.Investigate:Verdict.Review,
            i.Runeforged?"Check Runeforged gear":i.Corrupted?"Check corrupted gear":"Worth a look",note);
    }

    internal static Brief Select(Result result,Brief fallback){
        var i=result.Item;
        if(i.Kind is "Relic" or "Charm" or "Flask"||i.MapBase||i.Variant!=null||i.Partial||i.Russian)return fallback;
        // Explicitly offered in the editor. Never let one extra evasion requirement
        // hide armour or ES gloves with the same attack and resistance combination.
        if(fallback.Gear?.Advice is {AcrossGloves:true}&&i.Kind=="Gloves"){
            var focus=new List<Comparison>();
            foreach(var g in result.Review!.Groups.Where(x=>x.Affix.Source=="explicit"&&x.Share>=.80)){
                if(g.Affix.Lines.Count!=1)continue;
                var line=g.Affix.Lines[0];
                if(line.Values.Length!=1||!line.TradeId.StartsWith("explicit.stat_",StringComparison.Ordinal))continue;
                var min=g.Effect switch{
                    "Skill" when g.Affix.Id.Contains("Melee")=>2,
                    "IncreasedAttackSpeed"=>15,
                    "ColdResistance" or "FireResistance" or "LightningResistance"=>35,
                    _=>0
                };
                if(min>0&&min<=line.Values[0].Value)focus.Add(new(line.Display,"Min "+min,line.TradeId,min,null));
            }
            if(focus.Count==3&&focus.DistinctBy(f=>f.StatId).Count()==3)
                return fallback with {Focus=focus.OrderBy(x=>x.Minimum).ToArray(),Totals=[],Properties=[]};
        }
        var totals=new List<GearMinimum>();
        var labels=new List<string>();
        void Minimum(string id,string label,double value,double fraction=.85){
            var cut=(int)Floor(value*fraction);
            if(cut<1)return;
            totals.Add(new(id,cut));labels.Add(label+" ≥ "+cut);
        }
        // Use the finished defence or DPS, never the number of local prefixes that produced it.
        bool attack=i.Pdps+i.Edps>=25&&i.Kind is "Bow" or "Crossbow" or "Spear" or "Dagger" or "Quarterstaff"
            or "One Hand Mace" or "Two Hand Mace" or "One Hand Sword" or "Two Hand Sword";
        if(attack){
            if(i.Pdps>=.5*i.Edps)Minimum("pdps","Physical DPS",i.Pdps,i.Pdps>=125?.90:.85);
            if(i.Edps>=.5*i.Pdps)Minimum("edps","Elemental DPS",i.Edps,i.Edps>=125?.90:.85);
        }
        if(i.Armour>=180)Minimum("ar","Armour",i.Armour,i.Armour>=500?.90:.80);
        if(i.Evasion>=180)Minimum("ev","Evasion",i.Evasion,i.Evasion>=500?.90:.80);
        if(i.Es>=60)Minimum("es","Energy shield",i.Es,i.Es>=140?.90:.80);
        var candidates=new List<(Comparison Cue,double Priority)>();
        void Add(string id,string text,double min,double priority,double? total=null){
            if(min>0&&double.IsFinite(min))
                candidates.Add((new(text,"Min "+F(min),id,min,null,total),priority));
        }
        var lines=i.Explicits.SelectMany(m=>m.Lines.Select(l=>(Mod:m,Line:l))).ToArray();
        var merged=new Dictionary<string,Comparison>();
        static bool Relevant(string text)=>!text.Contains("Light Radius",StringComparison.OrdinalIgnoreCase);
        // A hybrid can provide a second part of the same visible roll. Only
        // combine known additive lines with the same exact trade ID. Sidekick
        // must independently reproduce the combined number before applying it.
        static bool Additive(string shape)=>shape is
            "# to accuracy rating" or "# to maximum life" or "# to maximum mana" or
            "# to maximum energy shield" or "# to armour" or "# to evasion rating" or
            "# to stun threshold" or "#% more spell damage" or "#% increased spirit" or
            "#% increased evasion rating" or "#% increased armour" or "#% increased energy shield" or
            "#% increased evasion and energy shield" or "#% increased armour and evasion" or
            "#% increased armour and energy shield" or "#% increased physical damage";
        // Keep only stats resolvable as a single native control. A fracture, by
        // itself, says nothing about the usefulness of the fixed modifier.
        foreach(var group in lines.Where(x=>x.Mod.Source=="explicit"&&x.Mod.Clear&&
                x.Line.TradeId.StartsWith("explicit.stat_",StringComparison.Ordinal)).GroupBy(x=>x.Line.TradeId)){
            var line=group.First().Line;
            if(group.Any(x=>x.Line.Conditional||x.Line.OutOfRange||x.Line.TradeSign<0||x.Line.Values.Length!=1||
                x.Line.Shape!=line.Shape||x.Line.Values[0].Value<=0))continue;
            double v=group.Sum(x=>x.Line.Values[0].Value);
            string label=line.Display;
            if(group.Count()>1){
                if(!Additive(line.Shape)||lines.Count(x=>x.Line.TradeId==group.Key)!=group.Count())continue;
                label=Regex.Replace(line.Display,@"\d+(?:\.\d+)?",F(v));
                var minimum=Max(1,Floor(v*.82));
                merged[group.Key]=new(label,"Min "+F(minimum),group.Key,minimum,null,Combined:true);
            }
            var (rank,cut)=line.Shape switch{
                var x when x.Contains("to level of all")=>(v>=2||i.Kind is "Helmet" or "Gloves"||attack?130:72,1.0),
                var x when x.Contains("surpassing chance to fire")&&v>=100=>(126,1.0),
                "#% increased movement speed" when i.Kind=="Boots"=>(120,1.0),
                "# to spirit" when v>=20=>(118,.84),
                "# to maximum life"=>(v>=65?110:v>=45?84:60,.82),
                "#% to chaos resistance"=>(v>=15?97:67,.78),
                "#% increased cast speed"=>(96,.83),
                "#% more spell damage" when i.Kind is "Wand" or "Staff"=>(109,.85),
                "#% increased spirit" when i.Kind=="Sceptre"=>(108,.82),
                "#% increased physical damage" when i.Kind=="Trap"&&totals.Count==0=>(85,.82),
                var x when i.Kind is "Wand" or "Staff" && x.StartsWith("gain #% of damage as extra ")&&x.EndsWith(" damage")=>(92,.8),
                "#% increased spell damage"=>(91,.81),
                "#% increased attack speed" when attack||i.Kind is "Gloves" or "Quiver"=>(90,.78),
                "#% increased critical hit chance" when attack=>(84,.78),
                "#% to critical damage bonus" when attack=>(81,.78),
                "#% increased damage with bow skills" or "#% increased projectile speed"=>(90,.85),
                _=>(0,0.0)
            };
            if(rank==0)continue;
            var min=Max(1,Floor(v*cut));
            if(line.Shape.Contains("surpassing chance to fire"))min=Max(Floor(v/100)*100,Floor(v*.90));
            Add(line.TradeId,label,min,rank);
        }
        var visible=i.Mods.Where(x=>x.Source=="implicit"||x.Explicit).SelectMany(x=>x.Lines).Select(x=>x.Display);
        var sum=EffectiveStats.Read(visible);
        var jewellery=i.Kind is "Ring" or "Amulet" or "Belt";
        if(sum.Elemental>=30&&(jewellery||sum.Sources>=2)){
            var v=sum.Elemental;
            Add(EffectiveStats.ElementalId,F(v)+"% total elemental resistance",Floor(.8*v),v>=60?104:80,v);
        }
        if(jewellery){
            var attr=sum.Attributes.OrderByDescending(x=>x.Value).First();
            if(attr.Value>=20&&sum.All>0)
                Add(attr.Id,"+"+F(attr.Value)+" total "+attr.Name,Floor(.82*attr.Value),99,attr.Value);
        }
        var prior=fallback.Focus.Where(x=>Relevant(x.Label)).Select(x=>merged.GetValueOrDefault(x.StatId,x)).ToList();
        if(prior.Count<fallback.Focus.Length&&!i.Augmented&&!i.Fractured&&!i.SpecialBase){
            foreach(var other in Trade.Choices(result).Where(x=>x.Id.StartsWith("explicit.stat_")&&Relevant(x.Label)&&
                x.From!=null&&result.Fit.Members.ContainsKey(x.From)&&prior.All(p=>p.StatId!=x.Id)).Take(Max(0,2-prior.Count))){
                prior.Add(merged.GetValueOrDefault(other.Id,new(other.Label,other.Threshold,other.Id,other.Min,other.Max)));
            }
        }
        fallback=fallback with {Focus=prior.ToArray()};
        // Do not infer catalyst base rolls. Use only independently checked native
        // thresholds for the unboosted effects. Other catalyst gear uses ForItem.
        if(i.Augmented){
            if(!i.Original.Contains("Quality (Life Modifiers)",StringComparison.Ordinal))return fallback;
            candidates.RemoveAll(x=>x.Cue.Label.Contains("Life",StringComparison.OrdinalIgnoreCase));
        }
        var picks=candidates.OrderByDescending(x=>x.Priority).DistinctBy(x=>x.Cue.StatId).Take(2)
            .Select(x=>merged.ContainsKey(x.Cue.StatId)?x.Cue with {Combined=true}:x.Cue).ToList();
        if(picks.Count==0&&totals.Count==0)return fallback;
        if(picks.Count<2&&totals.Count==0&&!i.Fractured&&!i.SpecialBase&&!i.Augmented)
            foreach(var other in fallback.Focus.Where(x=>x.StatId.StartsWith("explicit.stat_")&&picks.All(p=>p.StatId!=x.StatId)).Take(2-picks.Count))
                picks.Add(other);
        // Where the initial defence threshold or attack total was the only
        // evidence, don't discard existing valid anchors for a bare total.
        if(picks.Count==0)return fallback;
        return fallback with {Focus=picks.ToArray(),Totals=totals.ToArray(),Properties=labels.ToArray()};
    }
}
