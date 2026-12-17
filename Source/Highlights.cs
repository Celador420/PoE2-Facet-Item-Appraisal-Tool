namespace Facet;
internal sealed class Highlights(Catalogue c)
{
    internal static string Short(Result a)
    {
        var i=a.Item;
        if(i.Partial||i.Unique||i.Unidentified)return "";
        var mods=i.Explicits.Where(m=>m.Clear).ToArray();
        if(i.Jewel)return Jewel(a);
        var lines=i.Mods.Where(a=>a.Clear&&(a.Explicit||a.Source is "implicit" or "rune" or "enchant")).SelectMany(m=>m.Lines).Where(l=>!l.Conditional&&l.Values.Length==1).ToArray();
        double Sum(string shape)=>lines.Where(l=>l.Shape==shape).Sum(l=>l.Values[0].Value);
        var bits=new List<string>();
        double life=Sum("# to maximum life"),spirit=Sum("# to spirit");
        double fire=Sum("#% to fire resistance"),cold=Sum("#% to cold resistance"),light=Sum("#% to lightning resistance");
        double elemental=fire+cold+light+3*Sum("#% to all elemental resistances"),chaos=Sum("#% to chaos resistance");
        double rarity=Sum("#% increased rarity of items found");
        double arrows=Sum("bow attacks have #% surpassing chance to fire an additional projectile");
        double bowDamage=Sum("#% increased damage with bow skills");
        if(i.Pdps>0||i.Edps>0){
            if(i.Pdps>0)bits.Add(F(Round(i.Pdps,1))+" physical DPS");
            if(i.Edps>0)bits.Add(F(Round(i.Edps,1))+" elemental DPS");
        }else if(i.Kind is "Body Armour" or "Helmet" or "Shield" or "Focus" && i.Defences!=""&&mods.Any(m=>m.Id.StartsWith("Local")))bits.Add(i.Defences);
        if(arrows>0)bits.Add(F(arrows)+"% extra projectile chance");
        if(bowDamage>0)bits.Add(F(bowDamage)+"% bow damage");
        if(life>0)bits.Add("+"+F(life)+" Life");
        if(spirit>0)bits.Add("+"+F(spirit)+" Spirit total");
        if(elemental>0){
            if(fire==elemental)bits.Add("+"+F(fire)+"% Fire");
            else if(cold==elemental)bits.Add("+"+F(cold)+"% Cold");
            else if(light==elemental)bits.Add("+"+F(light)+"% Lightning");
            else bits.Add(F(elemental)+"% combined elemental res.");
        }
        if(chaos>0)bits.Add("+"+F(chaos)+"% Chaos");
        if(rarity>0)bits.Add(F(rarity)+"% item rarity");
        return string.Join("  ·  ",bits.Take(4));
    }
    internal static string Unique(Item i,string fallback){
        var all=i.Mods.Where(x=>x.Clear&&x.Source is "implicit" or "unique").SelectMany(x=>x.Lines).Where(x=>x.Values.Length==1).ToArray();
        var rolls=all.Where(l=>!l.Conditional).ToArray();
        double? Value(string text)=>rolls.FirstOrDefault(l=>l.Shape.Contains(text))?.Values[0].Value;
        switch(i.Name){
            case "Goldrim" when Value("to all elemental resistances") is double res:
                return $"+{F(res)}% to each elemental resistance. Compare the resistance roll first.";
            case "Headhunter" when i.CharmSlots>0:
                return $"{i.CharmSlots} charm slot{(i.CharmSlots==1?"":"s")}. Compare the same slot count and life roll.";
            case "Widowhail" when Value("bonuses gained from equipped quiver") is double scale:
                return F(scale)+"% increased quiver bonuses. A 200% increase triples the original bonus before other modifiers.";
            case "The Adorned" when Value("increased effect of jewel socket passive skills") is double jewel:
                return F(jewel)+"% effect roll. Compare this exact version and check rounding on corrupted magic jewels.";
            case "Temporalis" when Value("seconds to cooldown") is double offset&&offset<0:
                return F(-offset)+" seconds removed from cooldowns. Small differences can change trigger thresholds.";
            case "Astramentis" when all.Count(l=>l.Shape=="# to all attributes")==2:
                return "+"+F(all.Where(l=>l.Shape=="# to all attributes").Sum(l=>l.Values[0].Value))+" to each attribute, including the implicit. Match the explicit roll separately.";
            case "Ingenuity" when Value("left equipped ring") is double left&&Value("right equipped ring") is double right:
                return $"Ring bonuses · {F(left)}% left and {F(right)}% right. Match both sides when comparing.";
            default:return fallback;
        }
    }
    static string Jewel(Result a)
    {
        var fits=a.Fit.Members;
        if(fits.Count<3)return "";
        var lines=fits.Keys.SelectMany(m=>m.Lines).ToArray();
        bool Has(string text)=>lines.Any(l=>l.Shape.Contains(text));
        string why=a.Fit.Name switch{
            "Bow attacks" when Has("quiver")=>"Quiver scaling helps bow users. Compare similar quiver effect rolls first.",
            "Bow attacks" when Has("critical")&&Has("attack speed")=>"Bow hits benefit from damage and speed. The critical bonus needs a crit build.",
            "Bow attacks" when Has("projectile damage")=>"Bow and projectile damage can scale the same bow hit.",
            "Minion builds"=>"These stats scale minions directly. Compare other minion jewels.",
            "Triggered spells" when Has("meta skills")=>"Energy helps fuel triggers. The damage roll applies to triggered spells.",
            "Triggered spells"=>"Compare jewels for triggered spells. Cast speed alone does not guarantee more triggers.",
            "Cold spells" or "Fire spells" or "Lightning spells" or "Chaos spells" when Has("spell damage")=>a.Fit.Name+" can use both the spell and the matching damage bonuses.",
            "Curse support"=>"Curse effect and uptime can matter together on a dedicated support.",
            "Poison attacks" when Has("poison duration")=>"Magnitude and duration benefit poison. Faster damage changes how long it lasts.",
            "Bleed attacks"=>"Physical damage and bleeding modifiers suit a physical bleed build.",
            "Shock"=>"Shock chance, magnitude and uptime support the same debuff.",
            "Impale attacks"=>"Check the impale count, magnitude and extra extraction together.",
            "Ignite"=>"Compare the ignite and flammability rolls on a fire build.",
            "Energy shield"=>"Check the shield total and recharge bonuses together.",
            _=>fits.Count+" affixes suit "+a.Fit.Name.ToLowerInvariant()+". Match those effects before comparing prices."
        };
        return why;
    }
    // A reference item, not a theoretical cap, price estimate, or recommendation to craft.
    public void Add(Result a)
    {
        var i=a.Item;
        if(i.Partial||i.Unique||i.Unidentified||i.BaseInfo is not {} b||i.Jewel||i.Level<1||i.SpecialBase||i.Locked)return;
        var pool=c.Pool(b);
        ModDef? Best(string group)=>(pool.ByGroup.GetValueOrDefault(group)??[])
            .FirstOrDefault(d=>d.Kind=="Item"&&d.Level<=i.Level&&!d.Genesis(b));
        static bool Compatible(params ModDef?[] mods)=>mods.All(x=>x!=null)&&
            mods.All(x=>!x!.Blocked.Intersect(mods.Where(y=>y!=x).SelectMany(y=>y!.Tags)).Any());
        static double MaxAt(ModDef d,int line=0,int value=0)=>d.Patterns[line].Limits[value].Hi;
        string? example=null,description=null;
        if(i.Kind=="Bow"&&i.Pdps>0&&b.Stats.TryGetValue("PhysicalMin",out var min)&&b.Stats.TryGetValue("PhysicalMax",out var max)&&b.Stats.TryGetValue("AttackRateBase",out var aps)){
            var flat=Best("LocalPhysicalDamage");var percent=Best("LocalPhysicalDamagePercent");
            var hybrid=Best("LocalIncreasedPhysicalDamagePercentAndAccuracyRating");var speed=Best("LocalIncreasedAttackSpeed");
            if(Compatible(flat,percent,hybrid,speed)&&flat!.Patterns[0].Limits.Length==2&&hybrid!.Patterns[0].Shape=="#% increased physical damage"){
                double scale=1.2*(1+(MaxAt(percent!)+MaxAt(hybrid))/100);
                double rate=Round(aps*(1+MaxAt(speed!)/100),2,MidpointRounding.AwayFromZero);
                double p=(Round((min+MaxAt(flat))*scale,MidpointRounding.AwayFromZero)+Round((max+MaxAt(flat,0,1))*scale,MidpointRounding.AwayFromZero))*.5*rate;
                a.StrongForLevel=p>0&&i.Pdps/p>=.77;
                example=$"{i.Pdps:N1} physical DPS here. A high-roll comparison on this base reaches about {p:N0} physical DPS.";
                description="flat physical, increased physical, hybrid physical/accuracy and attack speed";
            }
        }
        else if(i.Kind=="Body Armour"&&b.Sub is "Armour" or "Evasion" or "Energy Shield"){
            var spec=b.Sub switch {
                "Armour"=>("Armour",i.Armour,"LocalPhysicalDamageReductionRating","LocalPhysicalDamageReductionRatingPercent","LocalIncreasedArmourAndBase"),
                "Evasion"=>("Evasion",i.Evasion,"LocalEvasionRating","LocalEvasionRatingIncreasePercent","LocalIncreasedEvasionAndBase"),
                _=>("EnergyShield",i.Es,"LocalEnergyShield","LocalEnergyShieldPercent","LocalIncreasedEnergyShieldAndBase")
            };
            var flat=Best(spec.Item3);var percent=Best(spec.Item4);var hybrid=Best(spec.Item5);
            if(spec.Item2>0&&b.Stats.TryGetValue(spec.Item1,out var start)&&Compatible(flat,percent,hybrid)&&hybrid!.Patterns.Length==2&&hybrid.Patterns[1].Shape.Contains("increased")){
                double val=Round((start+MaxAt(flat!)+MaxAt(hybrid))*(1+(MaxAt(percent!)+MaxAt(hybrid,1))/100)*1.20,MidpointRounding.AwayFromZero);
                a.StrongForLevel=val>0&&spec.Item2/val>=.82;
                example=$"{spec.Item2:N0} {b.Sub} here. A high-roll comparison on this base reaches about {val:N0} {b.Sub}.";
                description="flat, percentage and hybrid defence prefixes";
            }
        }
        if(example!=null){
            a.Notes.Add(example);
            a.Notes.Add($"Reference at iLvl {i.Level} · 20% quality, highest ordinary {description}, no socket effects or special mods. Other versions can exceed this figure.");
        }
    }
}
