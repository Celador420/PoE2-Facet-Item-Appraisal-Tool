using Facet;
using FacetLink;
using static Facet.TextUtil;

internal static partial class QA
{
    static void PatchAndScarcity(){
        var engine=new Analyst(C,new Market("",false));
        var shifted=C.Mods.Where(x=>x.Legacy.Length>0).ToArray();
        Check(shifted.Count(x=>x.Group=="SpellDamage")==6&&shifted.Length==22,"16 ring and 6 amulet families refreshed");
        foreach(var row in shifted){
            string kind=row.Group=="SpellDamage"?"Amulets":"Rings";
            string type=kind=="Amulets"?"Solar Amulet":"Prismatic Ring";
            var tiers=C.Pool(C.GetBase(type)!).ByGroup[row.Group].Select(d=>d.Level).Distinct().OrderDescending().ToArray();
            int tier=Array.IndexOf(tiers,row.Level)+1;
            foreach(bool old in new[]{false,true}){
                var pattern=old?row.LegacyPatterns.Single():row.Patterns.Single();
                var line=F(pattern.Limits[0].Lo)+pattern.Raw;
                string head=$"Item Class: {kind}\nRarity: Rare\nSample Loop\n{type}\n--------\nItem Level: 82\n--------\n";
                var item=Parse(head+"{ Prefix Modifier \""+row.Name+"\" (Tier: "+tier+") }\n"+line);
                var aff=item.Explicits.Single();
                Check(aff.Clear&&aff.Def==row&&aff.Legacy==old&&aff.Lines[0].Values[0].Range==pattern.Limits[0],
                    $"Exact {(old?"legacy":"current")} bounds for {row.Id}");
            }
        }
        var sample="Item Class: Amulets\nRarity: Rare\nTest Stone\nSolar Amulet\n--------\nItem Level: 60\n--------\n{ Prefix Modifier \"Scholar's\" (Tier: 4) — Damage, Caster }\n24";
        var cast="\n{ Suffix Modifier \"of Nimbleness\" (Tier: 5) — Caster, Speed }\n14(13-14)% increased Cast Speed";
        foreach(var (bounds,band) in new[]{("21-26","Legacy · 21–26 · 60% in range"),("24-28","24–28 · 0% in range")}){
            var game=Cards.Summarize(engine.Read(sample+"("+bounds+")% increased Spell Damage"+cast));
            Check(game.Gear?.Rolls[0].Band==band,"Copied range wins for 24% · "+band+" · "+game.Gear?.Rolls[0].Band);
        }
        Check(C.GetBase("Enriched Crimson Amulet")!=null&&C.GetBase("Enriched Bloodstone Amulet")!=null,"Enriched jewellery");
        var market=new Market("",false);
        var lineages=new Analyst(C,market);
        string Gem(string name)=>"Item Class: Support Gems\nRarity: Gem\n"+name+"\n--------\nRequires: Level 65";
        foreach(string gem in C.Lineage){
            var b=Cards.Paired(lineages.Read(Gem(gem)),"Game data changed");
            Check(b.Name==gem&&b.Market?.Lineage==true&&b.ExchangeEx==null&&b.Caution==null&&
                b.Title=="Lineage support"&&b.Metrics.All(x=>x.Label!="Roll quality"&&x.Label!="Synergy"),"Lineage exchange "+gem);
        }
        Check(C.OrdinarySupports.All(name=>Parse(Gem(name)).Family=="Support")&&
            Parse(Gem("Unknown Gem")).Family!="Currency","All ordinary supports and unknown identities stay separate");
        market.Put(new Snapshot(Settings.League,"Exchange",Market.Now-3800,[new Observation("Vruun's Aftermath",1.1,215)]),false);
        var available=Cards.Summarize(lineages.Read(Gem("Vruun's Aftermath")));
        Check(available.ExchangeEx==1.1m&&available.Metrics[2].Value=="Medium","Eligible Lineage hourly evidence");
        const string gloves="""
Item Class: Gloves
Rarity: Rare
Iron Guard
Polished Bracers
--------
Evasion Rating: 340 (augmented)
--------
Requires: Level 80, 101 Dex
--------
Item Level: 82
--------
{ Prefix Modifier "Vaporous" (Tier: 1) — Evasion }
+170(147-176) to Evasion Rating
{ Prefix Modifier "Steady" (Tier: 4) — Attack }
+218(168-236) to Accuracy Rating
{ Prefix Modifier "Shocking" (Tier: 3) — Damage, Elemental, Lightning, Attack }
Adds 1(1-2) to 41(41-47) Lightning Damage to Attacks
{ Suffix Modifier "of Renown" (Tier: 1) — Attack, Speed }
16(14-16)% increased Attack Speed
{ Suffix Modifier "of Haast" (Tier: 1) — Elemental, Cold, Resistance }
+41(41-45)% to Cold Resistance
{ Suffix Modifier "of Dueling" (Tier: 1) — Attack }
+2 to Level of all Melee Skills
""";
        const string dagger="""
Item Class: Daggers
Rarity: Rare
Iron Point
Cinquedea
--------
Physical Damage: 21-62 (augmented)
Elemental Damage: 36-59 (cold), 2-138 (lightning)
Critical Hit Chance: 15.00%
Attacks per Second: 1.75
--------
Requires: Level 61, 51 (augmented) Dex, 36 (augmented) Int
--------
Item Level: 82
--------
{ Implicit Modifier }
Extracts an additional Impale on Hit
--------
{ Prefix Modifier "Glaciated" (Tier: 4) — Damage, Elemental, Cold, Attack }
Adds 36(31-38) to 59(47-59) Cold Damage
{ Prefix Modifier "Discharging" (Tier: 3) — Damage, Elemental, Lightning, Attack }
Adds 2(1-8) to 138(111-152) Lightning Damage
{ Prefix Modifier "Mercenary's" (Tier: 5) — Damage, Physical, Attack }
37(35-44)% increased Physical Damage
+77(73-97) to Accuracy Rating
{ Suffix Modifier "of Degeneration" (Tier: 1) — Damage }
38(31-45)% increased Magnitude of Damaging Ailments you inflict
{ Suffix Modifier "of Consumption" (Tier: 4) — Mana }
Gain 20(15-20) Mana per enemy killed
{ Suffix Modifier "of the Talented" (Tier: 3) }
25% reduced Attribute Requirements
""";
        var hero=Cards.Summarize(engine.Read(gloves));
        Check(hero.Gear?.Advice?.AcrossGloves==true&&hero.Focus.Select(x=>x.Minimum).SequenceEqual(new double?[]{2,15,35})&&
            hero.Totals?.Length==0&&hero.Metrics[2].Value=="None","Strong linked rolls across glove bases, no price invented");
        var control=engine.Read(gloves.Replace("of Dueling","of Legend").Replace("+2 to Level of all Melee Skills","Gain 78(69-84) Life per enemy killed"));
        Check(control.Review!=null&&control.Item.Explicits.Count(x=>x.EffectiveTier==1)==4&&EquipmentReview.Advice(control)==null,
            "Four top tiers alone do not earn a warning");
        Check(EquipmentReview.Advice(engine.Read(gloves.Replace("16(14-16)","14(14-16)")))==null,"Lower-speed control");
        var knife=engine.Read(dagger);
        Check(knife.Item.Pdps==72.625&&knife.Item.Edps==205.625&&knife.Reason.Contains("278.25 total DPS")&&
            knife.Review!=null&&EquipmentReview.Advice(knife)==null,"Mixed attack damage counted once, no scarcity warning");
    }
}
