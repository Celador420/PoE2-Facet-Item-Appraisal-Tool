using Facet;
using FacetLink;
using System.Text.Json;

internal static partial class QA{
    static void EquipmentChecks(){
        var engine=new Analyst(C,new Market("",false));
        Result From(string name)=>engine.Read(Cases[name]);
        var unid=From("unid");
        Check(unid.Verdict==Verdict.Identify&&unid.Reason.Contains("Drop tier 4")&&unid.Review==null&&!Cards.Paired(unid,null).CanCompare,"Unidentified drop bonus stays separate from affix tiers");
        var hidden=engine.Read(Cases["unid"].Replace(" (Tier 4)",""));
        Check(!hidden.Reason.Contains("tier",StringComparison.OrdinalIgnoreCase)&&Cards.Summarize(hidden).Gear==null,"No invented drop tier");
        var weak=From("high-roll-low-tier");
        var low=From("low-roll");
        Check(weak.Review is {Strong:0}&&weak.Verdict==Verdict.Routine&&weak.Price.Ex==null,"High item level does not turn weak rolls into standouts");
        var highLife=weak.Review?.Groups.FirstOrDefault(x=>x.Effect=="IncreasedLife");
        var lowLife=low.Review?.Groups.FirstOrDefault(x=>x.Effect=="IncreasedLife");
        Check(highLife?.Share is >0 and <.25&&highLife.Affix.Perfect&&highLife.Share==lowLife?.Share,"Perfect in a low band uses the base ceiling regardless of item level");
        Check(highLife?.Info(82).Band is {} band&&band.Contains("10–19")&&band.Contains("100%")&&highLife.Level(82)!=lowLife?.Level(7),"Separate actual band, position, item-level cap and ceiling");
        var plate=From("armour");
        Check(plate.Review is {Strong:3,Groups.Length:5}&&plate.Review.Groups.Count(g=>g.Effect=="Armour")==3,"Three armour modifiers vote once with two other effects");
        Check(plate.Review?.Groups.Single(x=>x.Affix.Lines.Count==2).Share==1&&plate.Review.Condition.Contains("1 open suffix"),"A two-line hybrid occupies one slot");
        var bow=From("high-bow");
        Check(bow.Review?.Groups.Any(g=>g.Skill&&g.Role=="Core")==true&&bow.Review.Summary.Contains("487.7")&&bow.Review.Summary.Contains("Projectile"),"Read final DPS once and keep the projectile level");
        var shoes=From("boots");
        var slow=engine.Read(Cases["boots"].ReplaceLineEndings("\n").Replace("Hellion's","Stallion's").Replace("Tier: 1) }\n35%","Tier: 4) }\n20%"));
        Check(shoes.Review is {Strong:4}&&shoes.Title=="Check first"&&shoes.Price.Ex==null,"A coherent group is useful even without offers");
        Check(slow.Review!=null&&slow.Title!="Check first"&&slow.Review.Strong==3,"Weak movement limits otherwise excellent boots");
        var raw=Cases["boots"].TrimEnd();
        var dexBase=raw.Replace("Silk Slippers","Rawhide Boots").Replace("Energy Shield: 36","Evasion Rating: 50");
        const string dex="\n{ Suffix Modifier \"of the Mongoose\" (Tier: 8) }\n+5(5-8) to Dexterity";
        var original=engine.Read(dexBase);
        var extra=engine.Read(dexBase+dex);
        Check(extra.Review is {Strong:4}&&extra.Title==original.Title,"Weak extra attribute does not veto a coherent group");
        Check(engine.Read(raw+dex).Review==null,"An impossible modifier on an Intelligence-only base stays unverified");
        var corrupt=engine.Read(raw+"\n--------\nCorrupted");
        Check(corrupt.Review?.Condition.Contains("Corrupted")==true&&!corrupt.Review.Condition.Contains("open"),"Locked gear makes no crafting promise");
        var malformed=engine.Read(raw.Replace("+159(140-159)","+999(140-159)"));
        Check(malformed.Review==null&&!Cards.Paired(malformed,null).CanCompare,"Impossible range does not get a rating or automatic price");
        Check(From("plain-armour").Review==null&&From("bow-jewel").Review==null,"Inferred groups and jewel-specific decisions remain separate");
        var unique=From("unique-low");
        Check(unique.Quality=="Low rolls"&&unique.Review==null&&Cards.Summarize(unique).Gear?.Rolls.Length==2,"A unique uses its own variable ranges");
        var reversed=new StatLine("11(15-10)% reduced Charges per use",C,false){Direction=1};
        Check(RatedGroup.Band([reversed]).Contains("20% in range"),"Higher charge reduction is better even when the printed range runs backwards");
        reversed.Direction=0;
        Check(RatedGroup.Band([reversed]).Contains("Check direction"),"Unverified direction cannot masquerade as an excellent roll");
        var b=Cards.Summarize(plate);
        var before=JsonSerializer.Serialize(new{b.Focus,b.Totals,b.Basis,b.CanCompare});
        plate.Review=null;
        b=Cards.Summarize(plate);
        Check(before==JsonSerializer.Serialize(new{b.Focus,b.Totals,b.Basis,b.CanCompare}),"Assessment cannot select filters or change eligibility");
        var offer=engine.Read(raw,new Quote{Ex=42,Value="42 Ex",Alert=true});
        Check(offer.Price.Ex==42&&offer.Review?.Strong==shoes.Review?.Strong,"Evidence and appraisal remain independent");
        var niche=engine.Read("""
            Item Class: Amulets
            Rarity: Rare
            Unusual Loop
            Amber Amulet
            --------
            Item Level: 55
            --------
            { Suffix Modifier "of Dueling" (Tier: 2) }
            +2 to Level of all Melee Skills
            { Suffix Modifier "of the Salamander" (Tier: 7) }
            +15(11-15)% to Fire Resistance
            { Prefix Modifier "Hale" (Tier: 9) }
            +16(10-19) to maximum Life
            """);
        Check(niche.Review!=null&&niche.Noteworthy&&niche.Reason.Contains("Melee Skills"),"A weak group cannot erase a valuable skill warning");
        var limited=engine.Read(niche.Item.Original.Replace("Amber Amulet","Absent Amulet"));
        Check(limited.Item.CustomSlots&&limited.Item.Open("Prefix")==null&&limited.Review?.Condition.Contains("special slot")==true,"No standard crafting count on a slot-altering base");
    }
}
