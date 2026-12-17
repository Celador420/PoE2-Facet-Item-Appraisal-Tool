namespace Facet;

// Two different, verified affixes. A hybrid can participate only once.
// These are reasons to compare offers, never multipliers or a prediction of sale.
internal sealed record Combination(Affix First, Affix Second, string Use, string Why, bool Strong, bool WorthReview)
{
    internal bool Contains(Affix m)=>m==First||m==Second;
    internal IEnumerable<Affix> Members {get{yield return First;yield return Second;}}
    internal int Perfect=>Members.Count(m=>m.Perfect);
    internal string Summary=>Brief(First)+" + "+Brief(Second);
    static string Brief(Affix m){
        var line=m.Lines[0];
        string s=line.Display.Replace(" increased "," ").Replace(" to Level of all "," to ").Replace(" to maximum "," max ");
        s=s.Replace("Bow Attacks have ","").Replace("Surpassing chance to fire an additional Projectile","extra arrow chance");
        return s.TrimStart('+');
    }
}

internal static class Combinations
{
    // Match game modifier groups rather than names, printed stat order or English substrings.
    // Strength -> weight for deciding *which pair to inspect* if multiple uses compete.
    sealed record Rule(string Use,string Why,int Weight);
    static readonly Dictionary<(string,string),Rule> jewel=new(),gear=new();
    static (string,string) KeyOf(string a,string b)=>string.CompareOrdinal(a,b)<=0?(a,b):(b,a);
    static void Add(Dictionary<(string,string),Rule> set,string left,string right,string use,string why,int weight){
        var rule=new Rule(use,why,weight);
        foreach(var x in left.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            foreach(var y in right.Split(' ',StringSplitOptions.RemoveEmptyEntries)){
                if(x==y)continue;
                var k=KeyOf(x,y);
                if(!set.TryGetValue(k,out var old)||old.Weight<weight)set[k]=rule;
            }
    }
    static Combinations(){
        void J(string a,string b,string who,string why,int weight=3)=>Add(jewel,a,b,who,why,weight);
        void G(string a,string b,string who,string why,int weight=3)=>Add(gear,a,b,who,why,weight);
        const string crit="CriticalStrikeMultiplier", speed="IncreasedAttackSpeed";
        const string bow="IncreasedBowDamageForJewel",projectile="ProjectileDamage",quiver="QuiverModifierEffect";
        const string physical="PhysicalDamagePercent";
        const string weapon="IncreasedDaggerDamageForJewel IncreasedStaffDamageForJewel IncreasedMaceDamageForJewel IncreasedSwordDamageForJewel SpearDamage";
        const string elements="FireDamagePercentage ColdDamagePercentage LightningDamagePercentage";
        const string spell="WeaponSpellDamage",cast="IncreasedCastSpeed";
        const string ailments="AilmentEffect FasterAilmentDamageForJewel DamagingAilmentDuration";

        J("AttackDamage",speed,"Attack builds","The same attack gains damage per hit and attacks faster. Neither roll requires a particular weapon.",5);
        J(bow,projectile,"Bow attacks","Both bonuses scale projectile hits from a bow.",5);
        J(bow+" "+projectile,quiver,"Bow attacks","A bow character can scale projectile hits and the bonuses on an equipped quiver.",5);
        J(bow,speed+" AttackDamage "+crit,"Bow attacks","These stats can benefit the same bow attack. Critical bonuses need a crit build.",4);
        J(projectile,"AttackDamage "+speed,"Projectile attacks","Projectile attacks can use both rolls. Generic attack bonuses do not scale projectile spells.",4);
        J(quiver,"AttackDamage "+speed+" "+crit,"Bow attacks","A bow build can use both the quiver bonus and the offensive roll.",4);
        J("AttackDamage "+speed+" "+projectile+" "+physical,crit,"Critical hits","The critical damage bonus pays off on a build that frequently crits.",4);
        J("CrossbowDamage","CrossbowReloadSpeed "+projectile+" AttackDamage "+speed,"Crossbow attacks","Compare crossbows separately from bows. Reload speed only helps skills that reload.",4);
        J("MeleeDamage",physical+" AttackDamage IncreasedMaceDamageForJewel IncreasedSwordDamageForJewel IncreasedStaffDamageForJewel IncreasedDaggerDamageForJewel","Melee attacks","Both stats can increase damage from the same melee attack.",4);
        J(weapon,"AttackDamage "+physical+" "+speed+" "+crit,"Weapon attacks","Compare the same weapon family and damage type. A critical bonus needs a crit build.");
        J("AttackDamage",physical+" DamageVsRareOrUnique","Attack builds","Both rolls can scale physical attack hits on tough targets.",4);
        J("DamageVsRareOrUnique",speed+" "+projectile+" "+bow+" "+crit+" "+spell+" "+cast,"Hit damage","The rare and unique bonus requires hits. Check the accompanying damage source.");
        J("DamageWithTriggeredSpells","EnergyGeneration","Triggered spells","Energy generation helps fuel triggers, and triggered spell damage scales their hits.",5);
        J("DamageWithTriggeredSpells",spell+" "+crit,"Triggered spells","Both bonuses can scale the same triggered spell hit.",4);
        J(spell,cast+" "+crit,"Spellcaster","These rolls can scale the same spell. Cast speed is useful when casting it directly.",5);
        J(cast,crit,"Critical spells","A self-cast critical spell can use both speed and critical damage.",4);
        J(spell+" "+cast,elements+" IncreasedChaosDamage ElementalDamagePercent","Spellcaster","Look for a spell that deals the matching damage type.",4);
        J("ElementalDamagePercent",elements,"Elemental hits","The bonuses stack on a hit dealing the matching element.");
        J("GlobalEnergyShieldPercent",crit,"Energy shield & crit","This pairing can suit a crit character using energy shield. Check both rolls on similar jewels.",4);
        J("GlobalEnergyShieldPercent","FocusEnergyShield EnergyShieldDelay","Energy shield","Check the matching shield source and recharge mechanics.",4);
        J("GlobalPhysicalDamageReductionRatingPercent","ShieldArmourIncrease IncreasedBlockChance","Shield defence","Compare shield users relying on armour and block.");
        J("ManaRegeneration","DamageRemovedFromManaBeforeLife","Mana defence","Damage taken from mana needs a way to restore that mana.");
        foreach(var element in new[]{"Cold","Lightning","Fire"}){
            J(element+"DamagePercentage",element+"ResistancePenetration",element+" hits","A hit of the matching element can use both rolls. Penetration needs a hit.",4);
            J("ElementalDamagePercent",element+"ResistancePenetration",element+" hits","Check the element and whether the skill hits.");
        }
        J("IncreasedChaosDamage","WitheredEffect","Chaos damage","Compare builds that actually apply Withered.",4);
        J("HazardDamage","HazardRearmChance","Hazards","A damaging Hazard that rearms can activate again.",3);
        J("GlobalEnergyShieldPercent","StunThresholdfromEnergyShield AilmentThresholdfromEnergyShield","Energy shield","Both lines depend on building a large energy shield.",3);
        J("MinionDamage","MinionAttackSpeedAndCastSpeed","Minion builds","Both bonuses scale minion output. Player attack and cast speed cannot substitute for them.",5);
        J("MinionDamage MinionAttackSpeedAndCastSpeed","MinionCriticalStrikeMultiplier MinionLife MinionAreaOfEffect","Minion builds","Both lines affect minions. Check the type of minion and whether it can crit.",4);
        J("MinionLife","MinionElementalResistance MinionPhysicalDamageReduction MinionChaosResistance","Minion defence","Compare minion survival bonuses separately from player defences.",2);
        J("CompanionDamage","CompanionLife","Companions","Both lines affect companions. They do not give the player life or attack damage.",2);
        J("ShockEffect","ShockChanceIncrease ShockDuration LightningDamagePercentage","Shock","Shock strength, application or lightning damage can support one shock build.",4);
        J("IgniteEffect","IgniteChanceIncrease FireDamagePercentage "+ailments,"Ignite","Ignite magnitude benefits a build investing in fire ailments.",4);
        J("PoisonEffect","PoisonDuration "+ailments,"Poison attacks","Compare poison magnitude and its duration or damage rate together.",4);
        J("BleedDotMultiplier","BleedDuration "+physical+" "+ailments,"Bleed attacks","Bleeding rewards a physical hit and bleed-specific scaling.",4);
        J("AilmentEffect","FasterAilmentDamageForJewel DamagingAilmentDuration","Damaging ailments","The ailment must deal damage. Faster damage also shortens its duration.",4);
        J("FreezeDamageIncrease","ColdDamagePercentage IncreasedChillDuration","Freeze & chill","Check the exact cold ailment and damage type.");
        J("CurseEffectivenessForJewel","BaseCurseDuration CurseAreaOfEffect CurseDelay","Curse support","Compare the strength and delivery of curses.");
        J("MarkEffect","MarkCastSpeed MarkDuration","Mark skills","Both modifiers support marks.",2);
        J("IncreasedMaceDamageForJewel","MaceStun","Mace attacks","Stun buildup can complement damage from a mace.");
        J("IncreasedStaffDamageForJewel","QuarterstaffFreezeBuildup","Quarterstaff attacks","Check the skill can build up Freeze with a quarterstaff.");
        J("MaximumRage","RageOnHit GainRageWhenHit","Rage attacks","A higher rage cap needs a way to generate rage.");
        J("ImpaleEffect AdditionalMaximumImpale","ImpaleEffect AdditionalMaximumImpale ImpaleSurpassingChanceExtraction","Impale attacks","Check the impale count, strength and extraction together.",4);
        J("ArmourBreak","ArmourBreakDuration DamagevsArmourBrokenEnemies","Armour break","These bonuses need a build that breaks armour.");
        J("WarcryDamage","WarcryCooldownSpeed WarcrySpeed","Warcries","Compare damaging warcries with their speed or cooldown.",3);
        J("TotemDamageForJewel","IncreasedTotemLife SummonTotemCastSpeed","Totems","The damage and utility both apply to totems.",3);
        J("TrapDamage","TrapCooldownRecovery HazardRearmChance","Traps","Check that the trap benefits from the accompanying cooldown or rearm effect.");
        J("ShadeLife","ShadeDuration","Shade skills","Both lines help Shades survive longer. Shade life never becomes player life.",2);
        J("SanddiskArea","SanddiskTravelDistance","Sand disks","Both properties need a skill that creates Sand Disks.",2);
        J("BannerArea","BannerDuration BannerValourGained","Banner support","These benefits are specific to banners.",2);
        J("AdditionalMaximumImpale","ImpaleSurpassingChanceExtraction","Impale attacks","Look for skills that apply and extract impales.");

        const string hp="IncreasedLife", spirit="BaseSpirit", mana="IncreasedMana";
        const string res="FireResistance ColdResistance LightningResistance ChaosResistance AllResistances";
        const string gem="GlobalIncreaseSpellSkillGemLevel GlobalIncreaseSpellSkillGemLevelWeapon GlobalIncreaseFireSpellSkillGemLevelWeapon GlobalIncreaseColdSpellSkillGemLevelWeapon GlobalIncreaseLightningSpellSkillGemLevelWeapon GlobalIncreasePhysicalSpellSkillGemLevelWeapon GlobalIncreaseChaosSpellSkillGemLevelWeapon";
        const string projLevel="GlobalIncreaseProjectileSkillGemLevel GlobalIncreaseProjectileSkillGemLevelWeapon";
        const string meleeLevel="GlobalIncreaseMeleeSkillGemLevel GlobalIncreaseMeleeSkillGemLevelWeapon";
        const string minionLevel="GlobalIncreaseMinionSpellSkillGemLevel GlobalIncreaseMinionSpellSkillGemLevelWeapon";
        const string spellPower="SpellDamage WandMoreSpellDamage StaffMoreSpellDamage FocusMoreSpellDamage WandMoreSpellDamageManaHybrid StaffMoreSpellDamageManaHybrid";
        const string roll="PhysicalDamage ColdDamage FireDamage LightningDamage";
        const string local="LocalPhysicalDamage LocalPhysicalDamagePercent LocalIncreasedPhysicalDamagePercentAndAccuracyRating";
        const string elem="LocalFireDamage LocalColdDamage LocalLightningDamage";
        const string localSpeed="LocalIncreasedAttackSpeed";
        const string arrow="AdditionalArrowChanceCanExceed100%";
        const string lifeWhy="Life and resistances are useful on many builds. Compare similar totals and the available slots.";
        G("MovementVelocity",hp+" LocalEnergyShield LocalEnergyShieldPercent","Fast boots","Movement speed is the first comparison. Check the life or energy shield roll next.",5);
        G("MovementVelocity",res,"Fast boots","Compare the same speed breakpoint, then check resistance totals.",4);
        G(hp,"MaximumLifeIncreasePercent","Life stacking","Flat and percentage life work together.",5);
        G(mana,"MaximumManaIncreasePercent ManaRegeneration PercentDamageGoesToMana","Mana builds","A larger mana pool helps builds that spend or defend with mana.",3);
        G(hp,"AllResistances ChaosResistance", "Life & defence",lifeWhy,4);
        G(hp,res,"Life & defence",lifeWhy,2);
        G("AllResistances","ChaosResistance","Resistances","Check the combined elemental coverage and chaos resistance.",4);
        G(res,res,"Resistances","Useful together for resistance caps. Check the other properties as well.",2);
        G(hp,spirit,"Life & Spirit","Spirit reserves more persistent skills while life improves survival.",4);
        G("GlobalEnergyShieldPercent",spirit+" "+gem,"Energy shield","Spell or Spirit builds may want a high energy shield bonus.",4);
        G(gem,spirit+" "+cast+" "+spellPower+" SpellCriticalStrikeChance","Spellcaster","Check skill levels first. Pair with power, cast speed, Spirit or critical chance for the same spell.",5);
        G(spellPower,cast+" SpellCriticalStrikeChance SpellCriticalStrikeMultiplier","Spellcaster","Compare the spell bonus and the speed or critical roll together.",4);
        G("SpellCriticalStrikeChance","SpellCriticalStrikeMultiplier","Critical spells","Critical chance and critical damage can scale the same spell hits.",4);
        G(minionLevel,spirit+" LocalIncreasedSpiritPercent LocalIncreasedSpiritAndMana MinionDamage MinionLife AlliesInPresenceAllDamage","Minion builds","Minion levels and Spirit or minion bonuses can support the same army.",5);
        G("LocalIncreasedSpiritPercent","AlliesInPresenceAllDamage AlliesInPresenceIncreasedAttackSpeed AlliesInPresenceIncreasedCastSpeed","Minion builds","Spirit and ally bonuses can support a minion build.",4);
        G(projLevel,spirit+" "+arrow+" DamageWithBowSkills ProjectileSpeed "+speed+" "+localSpeed,"Projectile attacks","Skill levels and projectile or reservation bonuses make useful comparison points.",5);
        G(meleeLevel,spirit+" "+speed+" "+localSpeed+" "+roll,"Melee attacks","Compare skill levels and the other offensive or reservation bonus.",4);
        G("GlobalIncreaseTrapSkillGemLevel","TrapCooldownRecoveryWeapon TrapGlobalLimit BaseSpirit","Traps","Check trap levels and limits together.",4);
        G(arrow,"DamageWithBowSkills "+localSpeed+" "+speed+" "+local+" "+roll,"Bow attacks","Extra projectile chance and attack output can be important together.",5);
        G("DamageWithBowSkills",speed+" "+roll+" AttackCriticalStrikeMultiplier ProjectileSpeed","Bow attacks","Compare the bow bonus and the second attack stat.",4);
        G("AttackCriticalStrikeChance LocalCriticalStrikeChance CriticalStrikeChance","AttackCriticalStrikeMultiplier LocalCriticalStrikeMultiplier CriticalStrikeMultiplier","Critical hits","Critical chance and critical damage work on the same hits.",4);
        G(local,local+" "+localSpeed+" LocalCriticalStrikeChance","Physical attacks","Flat physical damage, local percentage and speed contribute to weapon output. Check physical DPS.",4);
        G(elem,elem+" "+localSpeed+" IncreasedWeaponElementalDamagePercent","Elemental attacks","Compare elemental DPS on a similar weapon.",4);
        G(roll,speed+" "+roll+" CriticalStrikeChance","Attack builds","Added damage and attack speed can scale hits from the same attack.",4);
        G("LocalEnergyShield","LocalEnergyShieldPercent LocalEnergyShieldAndStunThreshold","Energy shield","Compare the total energy shield, including the effect of local bonuses.",4);
        G("LocalEvasionRating","LocalEvasionRatingPercent LocalEvasionRatingAndStunThreshold","Evasion","Use the final evasion rating to compare local modifiers.",4);
        G("LocalPhysicalDamageReductionRating","LocalPhysicalDamageReductionRatingPercent LocalIncreasedArmourAndBase","Armour","Use the final armour total to compare local modifiers.",4);
        G("ItemFoundRarityIncrease","ItemFoundRarityIncreasePrefix","Item rarity","Both affixes contribute to the total rarity bonus. Check their combined roll.",4);
        G("AllAttributes","Strength Dexterity Intelligence","Attributes","Flat attributes can help meet a large stat requirement.",3);
    }

    internal static bool Eligible(Item i)=>i.Rarity is "Magic" or "Rare"&&i.BaseInfo!=null&&!i.Unidentified&&
        !i.SpecialBase&&!i.Augmented&&i.BaseInfo.Sub!="Radius";
    static bool Valid(Affix m)=>m.Clear&&m.Def is {Kind:"Item" or "Jewel"}&&!m.Special&&m.Source=="explicit"&&m.Lines.All(l=>!l.Conditional&&!l.OutOfRange);
    internal static double Rank(Affix m)=>m.Strength??0;
    internal static bool NearTop(Affix m)=>m.TierCount==1?m.Within>=.66:
        m.TierCount>1&&(m.EffectiveTier==1||m.EffectiveTier==2&&m.Strength>=.68);
    internal static bool Recognised(bool jewels,string x,string y)=>(jewels?jewel:gear).ContainsKey(KeyOf(x,y));
    internal static bool Supports(Combination pair,ModDef m)=>
        pair.Members.All(other=>jewel.ContainsKey(KeyOf(other.Id,m.Group)));

    internal static Combination? Find(Item i,List<Fit> fits,ref Fit fit){
        if(!Eligible(i))return null;
        var valid=i.Explicits.Where(Valid).OrderBy(m=>m.Id,StringComparer.Ordinal).ToArray();
        var rules=i.Jewel?jewel:gear;
        Combination? winner=null;Fit? chosen=null;
        double best=double.MinValue;
        for(int k=0;k<valid.Length;k++)for(int j=k+1;j<valid.Length;j++){
            var x=valid[k];var y=valid[j];
            if(!rules.TryGetValue(KeyOf(x.Id,y.Id),out var rule))continue;
            var peer=fits.FirstOrDefault(f=>f.Members.ContainsKey(x)&&f.Members.ContainsKey(y));
            var strength=Min(Rank(x),Rank(y));
            var tierPair=i.Jewel?(NearTop(x)&&NearTop(y)||rule.Weight==5&&x.Within>=.5&&y.Within>=.5)&&x.Within+y.Within>=1.49:
                NearTop(x)&&NearTop(y)&&(x.EffectiveTier==1||y.EffectiveTier==1)&&i.Level>=55;
            bool full=i.Open("Prefix")==0&&i.Open("Suffix")==0;
            bool standout=rule.Weight>=3&&tierPair&&!i.Partial&&!i.Locked&&
                (!full||peer?.Count>=3||rule.Weight>=5)&&(i.Jewel||rule.Weight>=4);
            bool useful=standout||rule.Weight>=3&&strength>=.58&&(NearTop(x)||NearTop(y));
            double merit=(standout?12:useful?6:0)+rule.Weight*.55+strength*2+Rank(x)+Rank(y)+Min(4,peer?.Count??0)*.35;
            if(merit<=best)continue;
            best=merit;chosen=peer;
            winner=new(x,y,rule.Use,rule.Why,standout,useful);
        }
        // Keep a deeper, well-supported fit over a pair of peripheral utility rolls.
        if(winner==null)return null;
        if(fit.Count>=3&&fit.Members.Keys.Count(NearTop)>=2&&(!fit.Members.ContainsKey(winner.First)||!fit.Members.ContainsKey(winner.Second))&&
            (!winner.Strong||chosen==null||chosen.Count<fit.Count))return null;
        if(chosen!=null)fit=chosen;
        else if(winner.WorthReview||fit.Count<2)
            fit=new(winner.Use,new(){{winner.First,1},{winner.Second,1}},2,i.Explicits.Count());
        else if(!fit.Members.ContainsKey(winner.First)||!fit.Members.ContainsKey(winner.Second))return null;
        return winner;
    }
}
