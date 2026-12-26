using FacetLink;
namespace Facet;

// An offline reading of the equipped item. Roles and cutoffs guide inspection,
// never pricing, native filter selection, or eligibility for a trade request.
internal sealed record GearReading(string Use, RatedGroup[] Groups, int Strong, int Core, int Support,
    string Condition, string Summary, bool Borderline)
{
    internal string Quality=>Strong==0?"Modest":Strong==1?"1 strong":Strong+" strong";
    internal string Hint=>Core+" core"+(Support>0?" · "+Support+" support":"");
    internal string Other=>Groups.Length>Core+Support?(Groups.Length-Core-Support)+" other":"";
}
internal sealed record RatedGroup(Affix Affix,string Role,string Effect,double? Share,bool Skill){
    internal string Strength=>Share is double q?Pct(q)+" of max":"Unrated";
    internal static string Band(IEnumerable<StatLine> lines,string? benefitGroup=null){
        var readings=lines.SelectMany(line=>line.Values.Where(v=>v.Range?.Variable==true).Select(v=>{
            var dir=line.Direction==0&&benefitGroup!=null&&EquipmentReview.KnownBenefit(benefitGroup)?1:line.Direction;
            var bounds=F(v.Range!.Value.A)+"–"+F(v.Range.Value.B);
            return bounds+" · "+(v.Goodness(dir) is double q?Pct(q)+" in range":"Check direction");
        })).ToArray();
        return readings.Length==0?"Fixed":string.Join(" / ",readings);
    }
    internal string Side=>Affix.Source=="explicit"?Affix.Side:Inv.TextInfo.ToTitleCase(Affix.Source)+" "+Affix.Side.ToLowerInvariant();
    internal string Level(int level)=>Affix.Def?.Level>level?"Above ordinary level":
        Affix.BestAllowed is not int best?"":best==Affix.EffectiveTier?"Best at this iLvl":"iLvl allows T"+best;
    internal RollInfo Info(int level)=>new(
        string.Join(" · ",Affix.Lines.Select(x=>x.Display)),Join(Affix.TLabel,Side,Level(level)),Role,
        (Affix.Legacy?"Legacy · ":"")+Band(Affix.Lines,Affix.Id),Strength);
}

internal static class EquipmentReview
{
    internal static string Explanation(GearReading review)=>
        "Strong means at least 60% of the ordinary maximum on this base. Related local rolls count once. "+
        (review.Borderline?"Near a cutoff. ":"")+"Demand needs separate evidence.";
    // Tiers have different lengths and spacing across bases. Compare a displayed
    // value to the best *ordinary* band of its own family, regardless of item level.
    // The existing resolver supplies the side, tier, ranges and shared hybrid group.
    internal static double? Share(ModPool pool,BaseInfo b,Affix mod){
        if(!mod.Clear||mod.Def is not {Kind:"Item"} def||def.Genesis(b)||
           !pool.ByGroup.TryGetValue(def.Group,out var family))return null;
        var top=family.FirstOrDefault(x=>x.Kind==def.Kind&&x.Side==def.Side&&!x.Genesis(b));
        if(top==null||top.Patterns.Length!=mod.Lines.Count||mod.Lines.Count==0)return null;
        double sum=0;
        foreach(var line in mod.Lines){
            if(line.OutOfRange||line.Conditional||line.Values.Length==0||line.Direction<0)return null;
            // Do not grade an unknown cost, penalty, or ambiguous direction as a benefit.
            if(line.Direction==0&&!KnownBenefit(def.Group))return null;
            var options=top.Patterns.Where(p=>p.Shape==line.Shape&&p.Limits.Length==line.Values.Length).ToArray();
            if(options.Length!=1||line.Values.Any(v=>v.Value<0))return null;
            var limits=options[0].Limits;
            if(limits.Any(v=>v.Lo<0))return null;
            double ceiling=limits.Sum(v=>v.Hi);
            if(ceiling<=0)return null;
            // The ratio of the two sums is also the ratio of the mean damage values.
            var ratio=line.Values.Sum(v=>v.Value)/ceiling;
            if(!double.IsFinite(ratio)||ratio is <0 or >1)return null;
            sum+=ratio;
        }
        return sum/mod.Lines.Count;
    }
    internal static bool KnownBenefit(string group)=>group is "LocalAttributeRequirements" or "LocalLightRadiusAndAccuracy"
        or "ManaLeechLocalPermyriad" or "LifeLeechLocalPermyriad" or "EvasionAppliesToDeflection"
        or "LocalIncreasedEnergyShieldAndMana" or "LocalIncreasedEvasionAndEnergyShieldAndLife"
        or "ChanceToPierce" or "LifeGainPerTargetLocal" or "LifeGainedFromEnemyDeath" or "ManaGainedFromEnemyDeath"
        or "EnergyShieldRegeneration" or "LifeRegeneration" or "StunThreshold" or "BaseSpirit" or "ManaRegeneration"
        or "GlobalPhysicalDamageReductionRatingPercent" or "GlobalEnergyShieldPercent" or "FireDamagePercentage"
        or "ColdDamagePercentage" or "IncreasedChaosDamage" or "ItemFoundRarityIncreasePrefix"
        or "TrapCooldownRecoveryWeapon" or "TrapGlobalLimit" or "DruidShapeshiftEffect"
        or "LocalIncreasedSpiritPercent" or "LocalIncreasedSpiritAndMana" or "LocalIncreasedBlockPercentage"
        or "AlliesInPresenceAllDamage" or "AlliesInPresenceIncreasedAttackSpeed" or "AlliesInPresenceIncreasedCastSpeed"
        or "AlliesInPresenceAllResistances" or "AlliesInPresenceAddedPhysicalDamage" or "AlliesInPresenceAddedFireDamage"
        or "AlliesInPresenceAddedColdDamage" or "AlliesInPresenceAddedLightningDamage";
    internal static string Effect(string f)=>f switch{
        "EnergyShield" or "GlobalEnergyShieldPercent" or "LocalEnergyShield" or "LocalEnergyShieldPercent"
            or "LocalIncreasedEnergyShieldAndBase" or "LocalIncreasedEnergyShieldAndLife" or "LocalIncreasedEnergyShieldAndMana"=>"Shield",
        "LocalPhysicalDamageReductionRating" or "LocalPhysicalDamageReductionRatingPercent"
            or "LocalIncreasedArmourAndLife" or "LocalIncreasedArmourAndBase"=>"Armour",
        "LocalEvasionRating" or "LocalEvasionRatingIncreasePercent" or "LocalIncreasedEvasionAndLife"
            or "LocalIncreasedEvasionAndBase"=>"Evasion",
        "LocalPhysicalDamage" or "LocalPhysicalDamagePercent" or "LocalIncreasedPhysicalDamagePercentAndAccuracyRating"=>"Physical",
        "LocalIncreasedSpiritPercent" or "LocalIncreasedSpiritAndMana"=>"LocalSpirit",
        "AlliesInPresenceAddedFireDamage" or "AlliesInPresenceAddedColdDamage" or "AlliesInPresenceAddedPhysicalDamage" or "AlliesInPresenceAddedLightningDamage"=>"AllyHits",
        "WandMoreSpellDamage" or "WandMoreSpellDamageManaHybrid" or "FocusMoreSpellDamage" or "StaffMoreSpellDamage"
            or "StaffMoreSpellDamageManaHybrid"=>"SpellDamage",
        _ when f.StartsWith("Local")&&(f.Contains("ArmourAndEvasion")||f.Contains("EvasionAndEnergyShield")||f.Contains("ArmourAndEnergyShield")
            ||f.Contains("EvasionRatingAndEnergyShield"))=>"Hybrid",
        _ when f.StartsWith("GlobalIncrease")&&f.Contains("SkillGemLevel")=>"Skill",
        _=>f
    };

    // Prefer a concrete use over a generic match. A requirement anchors a profile
    // to the relevant slot or skill. Unrelated specialised stats stay secondary.
    internal sealed record Profile(string Label,string Main,string Also){
        public string Role(string f){
            var key=Effect(f);
            if(Main.Contains(" "+key+" ",StringComparison.Ordinal))return "Core";
            return Also.Contains(" "+key+" ",StringComparison.Ordinal)?"Support":"Other";
        }
    }
    static Profile? Choose(Item i,Affix[] mods){
        bool Has(string key)=>mods.Any(m=>Effect(m.Id)==key);
        bool Skill(string type)=>mods.Any(m=>Effect(m.Id)=="Skill"&&m.Id.Contains(type,StringComparison.Ordinal));
        const string res=" FireResistance ColdResistance LightningResistance AllResistances ChaosResistance ";
        const string attr=" Strength Intelligence Dexterity AllAttributes ";
        const string normal=" IncreasedLife Shield Evasion Armour Hybrid ";
        const string attack=" PhysicalDamage ColdDamage LightningDamage FireDamage IncreasedAttackSpeed ";
        const string spell=" SpellDamage IncreasedCastSpeed SpellCriticalStrikeChance SpellCriticalStrikeMultiplier ";
        const string utility=" ItemFoundRarityIncreasePrefix ItemFoundRarityIncrease ManaRegeneration LifeRegeneration ";
        Profile P(string name,string main,string also="")=>new(name," "+main+" "," "+also+" ");
        switch(i.Kind){
            case "Helmet" when Skill("Minion"):
                return P("Minion defence",normal+" Skill BaseSpirit",res+attr);
            case "Body Armour" when Has("Evasion")&&Has("EvasionAppliesToDeflection"):
                return P("Deflection",normal+" EvasionAppliesToDeflection ChaosResistance BaseSpirit","StunThreshold"+res+attr);
            case "Body Armour" when Has("BaseSpirit")&&Has("Shield"):
                return P("Spirit & ES","BaseSpirit Shield IncreasedLife",attr+res);
            case "Body Armour" when Has("Shield")&&Has("EnergyShieldRegeneration"):
                return P("ES recovery","Shield IncreasedLife ChaosResistance","EnergyShieldRegeneration"+attr+res);
            case "Boots":
                return P("Movement",normal+res+"MovementVelocity",attr+utility);
            case "Gloves" when Has("PhysicalDamage")||Has("IncreasedAttackSpeed")||Has("ColdDamage")||Has("FireDamage")||Has("LightningDamage"):
                return P(Skill("Melee")?"Melee attacks":"Attack builds",attack+"IncreasedLife Skill CriticalStrikeChance",attr+res+"IncreasedAccuracy");
            case "Shield" when Has("LocalIncreasedBlockPercentage"):
                return P("Block defence",normal+"LocalIncreasedBlockPercentage"+res,attr);
            case "Gloves" or "Body Armour" or "Helmet" or "Shield" or "Belt":
                return P(Has("Hybrid")?"Hybrid defence":Has("IncreasedLife")?"Life & defence":"Defences",normal+res+"BaseSpirit EvasionAppliesToDeflection ArmourAppliesToElementalDamage",attr+utility+"StunThreshold");
            case "Amulet" or "Ring" when Skill("Minion")||Has("MinionDamage")&&Has("MinionAttackSpeedAndCastSpeed"):
                return P("Minion builds","Skill BaseSpirit MinionDamage MinionAttackSpeedAndCastSpeed MinionLife IncreasedLife Shield",res+attr);
            case "Amulet" or "Ring" when Has("IncreasedCastSpeed")||Skill("Spell"):
                return P(Has("ManaRegeneration")?"Mana caster":"Spellcaster",spell+"ManaRegeneration IncreasedMana BaseSpirit IncreasedLife Shield"+(Skill("Spell")?" Skill":""),attr+utility+res);
            case "Amulet" when Has("SpellDamage")&&Has("BaseSpirit"):
                return P("Spirit caster","BaseSpirit SpellDamage IncreasedLife",res+attr+"Skill");
            case "Amulet" when Skill("Melee")||Skill("Projectile")||Skill("Trap"):
                return P(Skill("Melee")?"Melee skills":Skill("Trap")?"Trap skills":"Projectile skills",
                    "Skill BaseSpirit IncreasedLife Shield CriticalStrikeChance CriticalStrikeMultiplier",attr+res);
            case "Amulet" when Has("BaseSpirit"):
                return P("Spirit & resists","BaseSpirit IncreasedLife Shield"+res,attr+"Skill GlobalPhysicalDamageReductionRatingPercent");
            case "Amulet" or "Ring" when Has("SpellDamage"):
                return P("Spellcaster",spell+"CriticalStrikeChance CriticalStrikeMultiplier Shield IncreasedLife",attr+res);
            case "Ring" or "Amulet" when Has("AllAttributes")&&(Has("Intelligence")||Has("Strength")||Has("Dexterity")):
                return P("Attributes",attr+res+"IncreasedLife",attack);
            case "Ring" when Has("FireDamagePercentage")&&!Has("FireDamage"):
                return P("Fire damage","FireDamagePercentage IncreasedLife"+res,"LifeRegeneration LifeGainedFromEnemyDeath EvasionRating");
            case "Ring" when Has("PhysicalDamage")||Has("LightningDamage")||Has("FireDamage")||Has("ColdDamage"):
                return P("Attack builds",attack+"IncreasedLife"+res,attr+"IncreasedAccuracy");
            case "Amulet" or "Ring":
                return P("Life & resists",res+"IncreasedLife Shield BaseSpirit",attr+utility);
            case "Quiver":
                return P("Bow skills",attack+"ProjectileSpeed DamageWithBowSkills AttackCriticalStrikeChance AttackCriticalStrikeMultiplier Skill AdditionalArrowChanceCanExceed100%",attr+"ChanceToPierce ManaGainedFromEnemyDeath");
            case "Bow" or "Crossbow" or "Spear" or "Dagger" or "Quarterstaff" or "One Hand Mace" or "Two Hand Mace" or "One Hand Sword" or "Two Hand Sword" or "One Hand Axe" or "Two Hand Axe" or "Trap" or "Talisman":
                return P(i.Kind switch{"Bow"=>"Bow attacks","Trap"=>"Trap skills","Talisman"=>"Shapeshifting",_=>"Weapon hits"},
                    "Physical LocalFireDamage LocalColdDamage LocalLightningDamage LocalCriticalStrikeChance LocalCriticalStrikeMultiplier LocalIncreasedAttackSpeed Skill AdditionalArrowChanceCanExceed100% IncreasedWeaponElementalDamagePercent TrapCooldownRecoveryWeapon TrapGlobalLimit DruidShapeshiftEffect",
                    "Dexterity ManaLeechLocalPermyriad LocalAccuracyRating LifeGainPerTargetLocal ManaGainedFromEnemyDeath LifeLeechLocalPermyriad");
            case "Focus" when Has("Shield")&&!Skill("Spell")&&!Has("SpellDamage")&&!Has("IncreasedCastSpeed"):
                return P("ES & mana","Shield IncreasedMana"+res,"Intelligence ManaRegeneration");
            case "Wand" or "Staff" or "Focus":
                return P("Spellcaster",spell+"Skill DamageGainedAsCold DamageGainedAsFire DamageGainedAsLightning","IncreasedMana ManaRegeneration Intelligence Shield");
            case "Sceptre":
                return P("Ally support","Skill LocalSpirit AlliesInPresenceAllDamage AlliesInPresenceIncreasedAttackSpeed AlliesInPresenceIncreasedCastSpeed AlliesInPresenceAllResistances MinionLife AllyHits","ManaRegeneration Intelligence");
            default:return null;
        }
    }

    internal enum Priority { Check, Compare, Levelling, Limited }
    internal static Priority Rank(RatedGroup[] core,double cutoff,Item i){
        var hits=core.Where(x=>x.Share>=cutoff).Select(x=>x.Effect).ToHashSet();
        bool spread=hits.Count>=3||hits.Count>=2&&!hits.Contains("Skill")&&core.Any(g=>g.Skill&&g.Share>0);
        // Missing or weak movement speed limits the appeal of otherwise tanky boots.
        if(spread&&(i.Kind!="Boots"||hits.Contains("MovementVelocity")))return Priority.Check;
        if(hits.Count>0&&core.Where(x=>x.Share>=.50).Select(x=>x.Effect).Distinct().Count()>=2)return Priority.Compare;
        if(i.Kind=="Bow"&&i.BaseInfo?.Stats is {} b){
            var original=(b.GetValueOrDefault("PhysicalMin")+b.GetValueOrDefault("PhysicalMax"))*.5*b.GetValueOrDefault("AttackRateBase");
            if(original>0&&i.Aps>0)return i.Pdps+i.Edps+i.ChaosDps>=2*original?Priority.Levelling:Priority.Limited;
        }
        return core.Where(x=>x.Share>=.30).Select(x=>x.Effect).Distinct().Count()>=2?Priority.Levelling:Priority.Limited;
    }

    internal static void Apply(Catalogue c,Result a){
        var i=a.Item;
        if(!i.Advanced||i.Level<=0||i.Rarity is not ("Rare" or "Magic")||i.Jewel||i.Unidentified||
           i.Partial||i.Mirrored||i.Sanctified||i.Unmodifiable||i.Variant!=null||i.SpecialBase&&!i.Runeforged||
           i.BaseInfo is not {} b||i.Original.Contains("Twice Corrupted")||i.Original.Contains("Doubly Corrupted"))return;
        var aff=i.Explicits.ToArray();
        if(aff.Length<2||aff.Any(x=>x.Header==""||x.Def==null||x.Lines.Any(l=>l.OutOfRange))||
           aff.GroupBy(x=>x.Side).Any(g=>g.Count()>i.Capacity)||Choose(i,aff) is not {} use)return;
        var pool=c.Pool(b);
        var rated=aff.Select(m=>{
            var effect=Effect(m.Id);
            var role=use.Role(m.Id);
            // A trap level cannot make an unrelated caster or projectile profile stronger.
            if(effect=="Skill"&&m.Id.Contains("Trap")&&role=="Core"&&use.Label!="Trap skills")role="Support";
            return new RatedGroup(m,role,effect,Share(pool,b,m),effect=="Skill");
        }).ToArray();
        var core=rated.Where(g=>g.Role=="Core").ToArray();
        if(core.Count(g=>g.Share!=null)<2||core.Any(g=>g.Share==null))return;
        int strong=core.Where(g=>g.Share>=.60).Select(g=>g.Effect).Distinct().Count();
        var priority=Rank(core,.60,i);
        bool borderline=priority!=Rank(core,.65,i)||priority!=Rank(core,.55,i);
        string condition=Condition(i,aff);
        string summary=Evidence(i,core);
        if(string.IsNullOrEmpty(summary))return;
        a.Review=new(use.Label,rated,strong,core.Length,rated.Count(g=>g.Role=="Support"),condition,summary,borderline);
        if(Advice(a) is {AcrossGloves:true} fit){
            a.Set(Verdict.Investigate,"Strong melee combination",fit.Combination);
            return;
        }
        if(i.Kind=="Dagger"&&strong==0&&i.Aps>0&&i.Pdps>0&&i.Edps>0&&
           a.Verdict==Verdict.Investigate&&!a.Price.Alert&&!a.HighlightPair&&i.Sockets<=b.NormalSockets&&i.Quality<=20){
            a.Set(Verdict.Review,"Check mixed damage",summary);
            return;
        }
        // Never discard an independent warning, a premium crafting base, a
        // verified standout property, a manual quote or an exceptional copy.
        if(a.Price.Alert||a.Verdict==Verdict.Base||a.HighlightPair||a.Title=="Strong for levelling"||
           i.Quality>20||i.Sockets>b.NormalSockets)return;
        // A narrow skill bonus or a serious mismatch deserves its own warning
        // even if the group as a whole is a weak fit.
        if(priority is Priority.Levelling or Priority.Limited&&
           (a.Title is "Check the key roll" or "Check the combination" or "Review special mod"||
            a.Verdict==Verdict.Review&&core.Any(g=>g.Skill)))return;
        var (verdict,title)=priority switch{
            Priority.Check=>(Verdict.Investigate,"Check first"),
            Priority.Compare=>(Verdict.Review,"Worth comparing"),
            Priority.Levelling when i.Level<65=>(Verdict.Level,"Levelling option"),
            Priority.Limited=>(Verdict.Routine,"Lower priority"),
            _=>(Verdict.Routine,"Modest fit")
        };
        if(a.Verdict==Verdict.Investigate&&verdict!=Verdict.Investigate&&!i.Fractured){
            // Preserve a specific crafting, niche skill or finished-stat finding.
            return;
        }
        if(verdict is Verdict.Level or Verdict.Routine && (i.Locked||i.Level>=60&&i.Fractured||
           core.Any(g=>g.Skill&&g.Affix.EffectiveTier==1)||rated.Any(g=>g.Share==null&&g.Affix.Special)||
           a.Verdict==Verdict.Review&&i.Level>=65)){
            verdict=Verdict.Review;title="Check other uses";
        }
        string limit=Limitation(i,core,priority);
        a.Set(verdict,title,Join(summary,limit));
    }

    // A premium is a possibility to check, never a price prediction. Require
    // independent, ordinary rolls that serve the same use. Gaps between asks
    // and user sales, listing counts, item names and raw tier counts are absent.
    internal static FitAdvice? Advice(Result a){
        var i=a.Item;
        if(a.Review is not {} review||i.Rarity!="Rare"||i.Locked||i.Augmented||i.SpecialBase||
           i.CustomSlots||i.Partial||i.Russian||i.Unidentified||a.Price.Basis=="Manual prices")return null;
        var candidates=review.Groups.Where(g=>g.Role!="Other"&&g.Share>=.80&&g.Affix.Clear&&
            g.Affix.Source=="explicit"&&!g.Affix.Legacy&&g.Affix.Lines.Count==1).ToArray();
        RatedGroup? Find(string effect,double min=0)=>candidates.FirstOrDefault(g=>g.Effect==effect&&
            g.Affix.Lines[0].Values.Length==1&&g.Affix.Lines[0].Values[0].Value>=min);
        RatedGroup? Skill(string what)=>candidates.FirstOrDefault(g=>g.Skill&&g.Affix.Id.Contains(what,StringComparison.Ordinal));
        var resist=Find("ColdResistance",35)??Find("FireResistance",35)??Find("LightningResistance",35);
        var melee=Skill("Melee");
        var speed=Find("IncreasedAttackSpeed",15);
        var group=i.Kind switch{
            "Gloves" when melee!=null&&melee.Affix.Lines[0].Values[0].Value>=2&&speed!=null&&resist!=null=>new[]{melee,speed,resist},
            "Gloves" when speed!=null=>[speed,Find("IncreasedLife"),resist],
            "Amulet" or "Focus" when Skill("Spell")!=null=>[Skill("Spell"),Find("IncreasedCastSpeed"),Find("SpellDamage")],
            "Amulet" when Skill("Minion")!=null=>[Skill("Minion"),Find("BaseSpirit"),Find("MinionDamage")],
            "Helmet" when Skill("Minion")!=null=>[Skill("Minion"),Find("IncreasedLife"),resist],
            "Boots"=>[Find("MovementVelocity",30),Find("IncreasedLife"),resist],
            "Quiver"=>[Find("DamageWithBowSkills"),Find("IncreasedAttackSpeed"),Skill("Projectile")],
            _=>Array.Empty<RatedGroup?>()
        };
        if(group.Length!=3||group.Any(g=>g==null)||group.Distinct().Count()!=3)return null;
        bool gloves=i.Kind=="Gloves"&&group[0]==melee;
        var labels=group.Select(g=>g!.Affix.Lines[0].Display.Replace("to Level of all ","").Replace("increased ","").Replace("to maximum ","").Replace("to ",""));
        return new(string.Join(" · ",labels),gloves?
            "Compare all glove bases first. Add damage, evasion or accuracy one at a time.":
            "Compare the three strengths together, then relax one filter at a time.",gloves);
    }

    static string Condition(Item i,Affix[] mods){
        var open=new List<string>();
        foreach(string side in new[]{"Prefix","Suffix"}){
            int? n=i.Open(side);
            if(n>0)open.Add(n+" open "+side.ToLowerInvariant()+(n>1?"es":""));
        }
        return Join(i.Corrupted?"Corrupted · locked":i.Runeforged?"Runeforged":i.CustomSlots?"Check special slot limits":open.Count>0?string.Join(" · ",open):
            i.Rarity=="Magic"?"Full magic item":"Full rare",
            i.Fractured?"Fractured":null,mods.Any(m=>m.Source=="desecrated")?"Desecrated":null,
            mods.Any(m=>m.Source=="crafted")?"Crafted":null,i.Augmented?"Catalyst":null,
            i.Mods.Any(x=>x.Source=="rune")?"Runes included":null);
    }

    static string Limitation(Item i,RatedGroup[] core,Priority priority){
        if(i.Corrupted)return "Corrupted · compare locked copies";
        if(i.Runeforged)return "Match Runeforged Ward";
        if(i.CustomSlots)return "Check special slot limits";
        if(i.Fractured&&i.Explicits.Any(x=>x.Def?.Level>i.Level))return "Fracture above normal iLvl";
        if(i.Augmented)return "Check catalyst and raw rolls";
        if(i.Fractured)return "Check fracture separately";
        if(i.Kind=="Boots"&&!core.Any(x=>x.Effect=="MovementVelocity"&&x.Share>=.6))return "Check movement speed";
        if(i.Explicits.Any(x=>x.Id.Contains("TrapSkill"))&&!core.Any(x=>x.Skill))return "Check trap bonus separately";
        if(i.Open("Prefix")>0)return "Open prefix";
        if(i.Open("Suffix")>0)return "Open suffix";
        if(core.Any(g=>g.Affix.Id=="IncreasedLife"&&g.Share<.30))return "Low life roll";
        if(priority==Priority.Limited&&i.Explicits.Count(m=>m.Perfect)>=2)return "Max rolls in low bands";
        if(i.Rarity=="Magic")return "Full magic pair";
        return "";
    }

    static string Evidence(Item i,RatedGroup[] core){
        // Use the totals already present on the weapon or armour. The copy
        // includes rune/quality changes. Adding local prefixes again inflates it.
        var lines=i.Mods.Where(m=>m.Explicit||m.Source is "implicit" or "rune" or "enchant")
            .SelectMany(m=>m.Lines).Where(x=>!x.Conditional&&!x.OutOfRange).ToArray();
        double Amount(string key)=>lines.Where(x=>x.Shape==key&&x.Values.Length==1).Sum(l=>l.Values[0].Value);
        var stats=EffectiveStats.Read(lines.Select(x=>x.Display));
        var bits=new List<string>();
        void Add(double value,string unit,bool percent=false){
            if(value>0)bits.Add((percent?"":"+")+F(value)+(percent?"% ":" ")+unit);
        }
        var skill=core.FirstOrDefault(x=>x.Skill);
        if(skill!=null)bits.Add(skill.Affix.Lines[0].Display.Replace("to Level of all ","").Replace("to Level of ",""));
        var dps=i.Pdps+i.Edps+i.ChaosDps;
        if(i.Aps>0&&dps>0&&i.Kind is not ("Wand" or "Staff" or "Sceptre")){
            bits.Add(F(Round(dps,2))+(dps==i.Pdps?" physical DPS":" total DPS"));
            if(i.Pdps>0&&dps>i.Pdps)bits.Add(F(Round(i.Pdps,1))+" physical");
            bits.Add(F(i.Aps)+" APS");
            Add(i.Crit,"crit",true);
            return Join(bits.Take(4).ToArray());
        }
        if(i.Kind=="Boots")Add(Amount("#% increased movement speed"),"movement",true);
        Add(Amount("# to spirit"),"Spirit");
        if(i.Kind=="Sceptre")Add(Amount("#% increased spirit"),"increased Spirit",true);
        if(i.Defences!="")bits.Add(i.Defences);
        if(i.Kind=="Ring"&&core.Any(x=>x.Effect=="AllAttributes")){
            var attr=stats.Attributes.MaxBy(x=>x.Value);
            Add(attr.Value,"total "+attr.Name);
        }
        Add(stats.Life,"life");
        Add(Amount("#% increased spell damage"),"spell damage",true);
        Add(Amount("#% more spell damage"),"more spell damage",true);
        Add(Amount("#% increased cast speed"),"cast speed",true);
        Add(Amount("#% increased attack speed"),"attack speed",true);
        Add(Amount("#% increased damage with bow skills"),"bow damage",true);
        Add(Amount("#% increased projectile speed"),"projectile speed",true);
        if(i.Kind is "Wand" or "Staff" or "Focus" or "Sceptre" or "Trap"){
            // A displayed spell level and mana regen alone can hide a strong
            // caster, summon or trap stat. Prefer a specific useful line.
            if(core.Any(g=>g.Effect=="IncreasedMana"))Add(Amount("# to maximum mana"),"mana");
            foreach(var g in core.Where(g=>!g.Skill&&g.Effect is not ("LocalSpirit" or "SpellDamage" or "IncreasedCastSpeed"
                or "IncreasedMana" or "ManaRegeneration" or "Shield" or "AllResistances")&&!g.Effect.EndsWith("Resistance"))
                .OrderByDescending(g=>g.Share)){
                if(bits.Count>=3)break;
                var line=g.Affix.Lines[0].Display;
                if(line.Length<=65&&!bits.Contains(line,StringComparer.OrdinalIgnoreCase))bits.Add(line);
            }
        }
        Add(stats.Chaos,"chaos res",true);
        Add(stats.Elemental,"total ele res",true);
        Add(Amount("gain deflection rating equal to #% of evasion rating"),"deflection scaling",true);
        Add(Amount("#% increased mana regeneration rate"),"mana regen",true);
        // A new family can still supply an exact useful line without inventing a total.
        if(bits.Count<2){
            foreach(var group in core.OrderByDescending(g=>g.Share)){
                if(group.Skill||group.Effect is "Shield" or "Armour" or "Hybrid" or "Evasion" or "IncreasedLife" or "BaseSpirit" or "AllAttributes"
                    or "LocalSpirit" or "IncreasedMana" or "SpellDamage" or "IncreasedCastSpeed" or "IncreasedAttackSpeed"
                    or "DamageWithBowSkills" or "ProjectileSpeed" or "MovementVelocity" or "ManaRegeneration"
                    ||group.Effect.EndsWith("Resistance")||group.Effect=="AllResistances")continue;
                var text=group.Affix.Lines[0].Display;
                if(!bits.Contains(text,StringComparer.OrdinalIgnoreCase))bits.Add(text);
                if(bits.Count>=2)break;
            }
        }
        return Join(bits.Take(4).ToArray());
    }
}
