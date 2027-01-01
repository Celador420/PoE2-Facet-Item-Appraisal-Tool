using FacetLink;
namespace Facet;

internal static partial class MapAssessment
{
    const string Effectiveness="Monster Effectiveness",MonsterRarity="Monster Rarity",
        ItemRarity="Item Rarity",Pack="Pack Size",Drops="Waystone Drop Chance";
    // The rewards are fixed per affix, even on a bad danger roll. The two
    // "magic and rare" lines describe one contribution to Monster Rarity.
    static readonly (string Tail,string Field,string Label)[] Payouts=[
        ("% more Effectiveness",Effectiveness,"effectiveness"),
        ("% more Magic and Rare Monsters",MonsterRarity,"monster rarity"),
        ("% more Rarity of Items found in this Area",ItemRarity,"item rarity"),
        ("% more Pack size",Pack,"pack size"),
        ("% more Waystones found in Area",Drops,"Waystones")
    ];
    static void Waystone(Result a,MapCopy copy){
        var sums=new Dictionary<string,int>();
        var rows=new List<RollInfo>();
        foreach(var roll in copy.Rolls){
            string reward="",sustain="";
            foreach(var line in roll.Mod.Text.Split('\n')){
                foreach(var (tail,field,label) in Payouts){
                    if(!line.EndsWith(tail,StringComparison.Ordinal))continue;
                    int bonus=First(line);
                    sums[field]=sums.GetValueOrDefault(field)+bonus;
                    string amount=$"+{bonus}% {label}";
                    if(field==Drops)sustain=amount;else reward=amount;
                }
            }
            if(reward==""||sustain==""){Incomplete(a,copy,"Unverified bonus");return;}
            rows.Add(new(roll.Text,roll.Mod.SideName+" · "+roll.Mod.Name,"",sustain,reward));
        }
        // Zero lines can be omitted. Never manufacture a missing non-zero
        // bonus, infer an affix from a total, or grade inconsistent copies.
        foreach(var (_,field,_) in Payouts){
            if(copy.Header.GetValueOrDefault(field)!=sums.GetValueOrDefault(field)){
                Incomplete(a,copy,"Reward totals differ");return;
            }
        }
        int e=copy.Header.GetValueOrDefault(Effectiveness),m=copy.Header.GetValueOrDefault(MonsterRarity),
            i=copy.Header.GetValueOrDefault(ItemRarity),p=copy.Header.GetValueOrDefault(Pack),
            w=copy.Header.GetValueOrDefault(Drops),count=copy.Rolls.Count;
        var tier=a.Item.Base=="Waystone (Tier 16)"?"T16":"T15";
        // Expedition farming bands, not drop probabilities or price estimates.
        // Effectiveness 26 / 40 / 55 generally requires two / three / four
        // such affixes. A dense rare pack is a secondary farming profile.
        var (grade,title,tone)=GradeMap(e,m,i,count);
        // Preserve exceptional specialist maps even with little or no
        // effectiveness. These headings explicitly name the alternative farm.
        if(tone!=Verdict.Investigate){
            if(m>=78||m>=60&&(i>=40||p>=22))
                (grade,title,tone)=("Strong","Keep for rare monsters",Verdict.Investigate);
            else if(i>=70||i>=55&&p>=22)
                (grade,title,tone)=("Strong","Keep for item rarity",Verdict.Investigate);
            else if(p>=40)
                (grade,title,tone)=("Strong","Keep for pack size",Verdict.Investigate);
        }
        string combo=e>=26&&m>=36?"Effect + rares":e>=26&&i>=20?"Effect + items":
            e>=26?"Effectiveness":m>=36&&i>=40?"Both rarities":m>=36&&p>=14?"Dense rares":m>=36?"Monster rarity":
            i>=40?"Item rarity":p>=25?"Pack size":w>=110?"Map sustain":"Mixed";
        string text=string.Join(" · ",new[]{(e,"effectiveness"),(m,"monster rarity"),(i,"item rarity"),(p,"pack size")}
            .Where(x=>x.Item1!=0).Select(x=>$"{x.Item1}% {x.Item2}"));
        var (watch,detail,other)=Hazards(copy);
        var guide="Expedition favours effectiveness, then monster and item rarity. Exceptional rarity or pack size can flag a different farm. Check every hazard for your build.";
        Show(a,tone,title,text,other,tier+" rewards and dangers",guide,rows.ToArray(),
            new("Roll quality",grade,$"{tier} · {count} mod"+(count==1?"":"s"),tone==Verdict.Investigate),
            new("Combination",combo,$"+{w}% Waystones"),new("Watch for",watch,detail),Revives(a.Item,copy));
    }

    internal static (string Grade,string Title,Verdict Tone) GradeMap(int e,int m,int i,int count){
        bool top=e>=55||e>=40&&(count>=8||m>=36||i>=40);
        bool strong=e>=40||e>=26&&(m>=18||i>=35||count>=7)||m>=54&&e>=13||count>=8&&e>=13&&m>=36;
        bool useful=e>=26||e>=13&&(m>=36||i>=39||count>=7)||m>=54||i>=53||count>=8;
        if(top)return ("Excellent","Top Expedition roll",Verdict.Investigate);
        if(strong)return ("Strong","Keep for Expedition",Verdict.Investigate);
        if(useful)return ("Good","Good for Expedition",Verdict.Reference);
        if(count<5)return ("Light","Lightly rolled",Verdict.Reference);
        return ("Modest","Lower Expedition priority",Verdict.Reference);
    }

    // Consume every effect in a highlighted interaction before listing
    // individual warnings. Otherwise "speed + stun" reappears as two extras.
    static (string main,string sub,string more) Hazards(MapCopy copy){
        var left=copy.Rolls.ToDictionary(r=>r.Mod.Family[3..],r=>r);
        string extra=new[]{"Fire","Cold","Lightning"}.FirstOrDefault(t=>left.ContainsKey("MonsterDamageAs"+t))??"";
        var warnings=new List<(string text,string sub)>();
        void pair(string one,string two,string what,string hint){
            if(!left.ContainsKey(one)||!left.ContainsKey(two))return;
            var first=left[one];var second=left[two];
            left.Remove(one);left.Remove(two);
            if(first.Variable&&second.Variable&&one!="MonsterCritIncrease")
                hint=$"{(one=="PlayerMaximumResists"?"−":"")}{first.Value}% / {second.Value}%";
            warnings.Add((what,hint));
        }
        pair("PlayerMaximumResists","MonstersElementalPenetration","Max res + pen","Elemental hits");
        if(extra!=""){
            string damage="MonsterDamageAs"+extra,element=extra.ToLowerInvariant();
            pair("PlayerMaximumResists",damage,"Max res + "+element,"Elemental hits");
            pair("MonstersElementalPenetration",damage,"Pen + "+element,"Elemental hits");
            pair("PlayerElementalWeakness",damage,"Curse + "+element,"Elemental weakness");
        }
        pair("PlayerElementalWeakness","PlayerMaximumResists","Curse + max res","Elemental weakness");
        pair("PlayerElementalWeakness","MonstersElementalPenetration","Curse + pen","Elemental weakness");
        pair("MonsterCritIncrease","MonsterSpeedIncrease","Crit + speed","Burst damage");
        pair("MonsterCritIncrease","MonsterDamageIncrease","Crit + damage","Burst damage");
        pair("MonsterSpeedIncrease","MonsterStunBuildup","Speed + stun","Stun buildup");
        if(extra!="")pair("MonsterSpeedIncrease","MonsterDamageAs"+extra,"Speed + "+extra.ToLowerInvariant(),"Fast hits");
        pair("MonsterSpeedIncrease","MonsterDamageIncrease","Speed + damage","Fast hits");
        pair("SpreadShockedGround","MonsterDamageIncrease","Shock + damage","Damage taken");
        pair("PlayerRecoveryRate","PlayerFlaskChargeGain","Flasks + recovery","Low sustain");
        pair("MonsterLifeIncrease","MonsterEnergyShield","Life + ES","Tough enemies");
        foreach(var (id,name,sub) in Threats){
            if(left.ContainsKey(id))warnings.Add((name,sub));
        }
        if(warnings.Count==0)return ("Other effects","Check your build","Check the map effects against your build.");
        string context=warnings.Count<2?"":"Also check "+string.Join(" · ",warnings.Skip(1).Take(2).Select(x=>x.text));
        return (warnings[0].text,warnings[0].sub,context);
    }

    static readonly (string Id,string Text,string Hint)[] Threats=[
        ("PlayerRecoveryRate","Less recovery","Life and ES"),
        ("PlayerMaximumResists","Lower max res","Player resists"),
        ("MonstersElementalPenetration","Penetration","Elemental hits"),
        ("MonsterCritIncrease","Monster crit","Chance + damage"),
        ("PlayerElementalWeakness","Ele weakness","Curse"),
        ("SpreadShockedGround","Shocked ground","Damage taken"),
        ("MonsterDamageAsChaos","Extra chaos","Chaos hits"),
        ("PlayerCooldownRecovery","Cooldowns","Slower recovery"),
        ("PlayerTemporalChains","Temp Chains","Curse"),
        ("PlayerEnfeeble","Enfeeble","Curse"),
        ("MonsterDamageIncrease","Monster damage","Incoming hits"),
        ("MonsterSpeedIncrease","Fast monsters","Attack, cast, move"),
        ("MonsterStunBuildup","Stuns","Higher buildup"),
        ("MonsterDamageAsFire","Extra fire","Elemental hits"),
        ("MonsterDamageAsCold","Extra cold","Elemental hits"),
        ("MonsterDamageAsLightning","Extra lightning","Elemental hits"),
        ("SpreadBurningGround","Ignited ground","Fire damage"),
        ("PlayerFlaskChargeGain","Flask charges","Reduced gain"),
        ("MonsterBleeding","Bleeding","On hit"),
        ("MonsterPoisoning","Poison","On hit"),
        ("MonsterArmourBreak","Armour break","Physical hits"),
        ("MonsterElementAilmentChance","Ailment chance","Elemental hits"),
        ("MonsterElementalResistances","Ele resistance","Tough enemies"),
        ("MonstersBaseSelfCriticalMultiplier","Crit resistance","Less crit damage"),
        ("MonstersCurseEffectOnSelf","Weaker curses","On monsters"),
        ("MonsterStunAilmentThreshold","Ailment resist","Also stun resist"),
        ("MonsterLifeIncrease","Monster life","Tough enemies"),
        ("MonsterEnergyShield","Extra ES","Tough enemies"),
        ("MonsterAccuracy","Accuracy","Monster hits"),
        ("MonsterArmoured","Armoured","Physical defence"),
        ("MonsterEvasive","Evasive","Attack defence"),
        ("SpreadChilledGround","Chilled ground","Slows actions")
    ];
}
