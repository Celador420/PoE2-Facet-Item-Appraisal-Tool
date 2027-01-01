using Facet;
using FacetLink;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static partial class QA
{
    // All texts are constructed here from the shipped catalogue. No copy of
    // a player's stash enters the release or the public test inputs.
    static void CheckMaps(Analyst app){
        var b=C.Reference;
        int n=0;
        string Printed(ReferenceMod m,bool high,bool advanced){
            string value=PrintThreshold(m.Text.Split('\n').TakeWhile(l=>!l.EndsWith("Waystones found in Area")).Aggregate((x,y)=>x+"\n"+y),high,advanced);
            return (advanced?$"{{ {m.SideName} Modifier \"{m.Name}\" (Tier: 1) }}\n":"")+value;
        }
        string Tablet(string body,string type="Expedition Tablet",string uses="10 uses remaining",string rarity="Rare")=>
            "Item Class: Tablet\n"+MagicCopy(type,82,uses+"\n--------\n"+body,rarity);
        static void Local(Result r){
            var brief=Cards.Paired(r,null);
            Check(r.Map!=null&&!brief.CanCompare&&brief.Basis==null&&brief.Focus.Length==0&&brief.Metrics.Length==4&&
                brief.Metrics[0].Label=="Roll quality"&&brief.Metrics[0].Value==r.Quality&&brief.Title==r.Title&&Trade.Make(r)==null,
                "Shared local grade for "+r.Item.Base);
        }
        foreach(var (name,def) in b.Bases.Where(x=>x.Value.Slot=="Tablet")){
            foreach(var id in b.Ids[def.Pool]){
                var m=b.Mods[id];
                foreach(bool adv in new[]{true,false})foreach(bool high in new[]{true,false}){
                    var r=app.Read(Tablet(Printed(m,high,adv),name));
                    var t=r.Item.Map?.Rolls.SingleOrDefault();
                    bool ambiguous=!adv&&name=="Overseer Tablet"&&
                        (id is "TowerAdditionalAzmeriWisp1" or "TowerAdditionalEssence1" or "TowerAdditionalShrine1" or "TowerAdditionalStrongbox1"||
                         !high&&id.StartsWith("TowerMapBossAdditional"));
                    Check(ambiguous?r.Quality=="Unverified":t?.Mod.Id==id&&r.Quality==(t.Variable?high?"Max":"Low":"Fixed")&&r.Map?.Fields[3].Value=="10",
                        $"{name} {id} advanced {adv} high {high} {r.Reason}");
                    n++;
                }
            }
        }
        string affix(string key,bool hi=true)=>Printed(b.Mods[key],hi,true);
        const string rem="TowerExpeditionChanceForVerisiumRemnant",runic="TowerExpedition2RunicModPassoverChance",
            extra="TowerMapAdditionalModifier",eff="TowerMonsterEffectiveness1",rare="TowerRarePackIncrease1",
            boxes="TowerExpeditionBuriedStrongboxes",spirit="TowerAdditionalAzmeriWisp1";
        Result Mix(params string[] ids)=>app.Read(Tablet(string.Join('\n',ids.Select(k=>affix(k)))));
        foreach(var alt in new[]{extra,runic}){
            var top=Mix(eff,rare,rem,alt);
            Local(top);
            Check(top.Quality=="Max"&&top.Title.StartsWith("Top combo")&&top.Reason.Contains("40%")&&
                top.Reason.Contains(alt==extra?"+1 random":"35% extra Runic")&&top.SynergyHint.Contains("15%")&&top.SynergyHint.Contains("35%"),
                "Both top Expedition alternatives");
            var reversed=Mix(alt,rare,rem,eff);
            Check(top.Reason==reversed.Reason&&top.Title==reversed.Title,"Order independent");
        }
        var valuable=app.Read(Tablet(affix(rem,false),"Expedition Tablet","1 use remaining","Magic"));
        Check(valuable.Quality=="Low"&&valuable.Verdict==Verdict.Investigate&&valuable.Map?.Fields[3].Value=="1",
            "A low Remnant and one use still deserve inspection");
        var secondary=Mix("TowerExperienceGainIncrease1","TowerMonsterRarityIncrease1","TowerExpeditionRunicMonsters","TowerExpeditionIncreasedVerisium");
        Check(secondary.Quality=="Max"&&secondary.Map?.Fields[2].Value=="None"&&secondary.Verdict!=Verdict.Investigate,"Markers and ore are not extra Remnants or Runic modifiers");
        var niche=Mix(boxes,spirit);
        Check(niche.Synergy=="Boxes + spirit"&&Mix(boxes,"TowerAdditionalSpiritChance").Synergy!=niche.Synergy&&
            Mix(spirit,"TowerAdditionalStrongbox1").Synergy!=niche.Synergy,"Require buried boxes and a guaranteed Spirit");
        Check(Mix("TowerExpeditionFrozenBosses","TowerExpeditionAdditionalSentinels").Synergy=="Boss + sentry"&&
            Mix("TowerExpeditionLogbookIncrease","TowerExpeditionChanceForTwinnedElites").Synergy=="Logbooks","Specialist pairs");
        foreach(var (text,id) in new[]{
            ("Expeditions contain 1(1-2) buried Strongbox in Map",boxes),
            ("Expeditions contain 1 Additional Verisium Sentry in Map","TowerExpeditionAdditionalSentinels"),
            ("The first unearthed Runic Monster will be a Rare Monster in Map","TowerExpeditionUnearthedRares"),
            ("Expeditions contain 1 Vaal Relic in Map","TowerExpeditionVaalRemnants"),
            ("Map has 1 additional random Modifier",extra)
        })Check(app.Read(Tablet(text)).Item.Map?.Rolls.SingleOrDefault()?.Mod.Id==id,"Singular "+text);
        var boss=app.Read(Tablet(affix("TowerMapBossQuantity")+"\n"+affix("TowerMapBossRarity"),"Overseer Tablet","3 uses remaining"));
        Local(boss);
        Check(boss.Map?.Fields[3].Value=="3"&&boss.Synergy=="Qty + rarity","Overseer is a different pool");
        var fixedOnly=app.Read(Tablet(affix(extra),"Irradiated Tablet",""));
        Check(fixedOnly.Quality=="Fixed"&&fixedOnly.Map?.Fields[3].Value=="Unknown","Missing uses and fixed affixes");
        Check(Mix(extra,rem,runic).Quality=="Unverified"&&Mix(extra,extra).Quality=="Unverified"&&Mix(rare,eff,spirit).Quality=="Unverified","No impossible tablet combinations");
        foreach(string bad in new[]{affix(rem).Replace("40(","41("),affix(rem).Replace("30-40","20-40"),
            affix(extra).Replace("1 additional","2 additional"),affix(rare).Replace("Prefix","Suffix"),affix(rare)+"\nNot a known roll",
            affix(extra).Replace("of Undertaking","of Contest"),affix(eff).Replace("increased","reduced")})
            Check(app.Read(Tablet(bad)).Quality=="Unverified","Ambiguous copy");
        Check(app.Read(Tablet(affix(rem),"Overseer Tablet")).Quality=="Unverified","Never move a suffix across pools");
        Check(app.Read(Tablet(affix(rare),"Expedition Tablet","0 uses remaining")).Title=="No uses left","Exhaustion");
        Check(app.Read(Tablet(affix(rem)+"\n--------\nUnidentified")).Quality=="Hidden","Do not grade hidden rolls");
        const string t15="Waystone (Tier 15)",t16="Waystone (Tier 16)";
        string Map(string name,string header,string body,string last="")=>"Item Class: Waystones\nRarity: Rare\nTrial Journey\n"+name+
            "\n--------\nMonster Level: 80\nRevives Available: 0 (augmented)\n"+header+"\n--------\nItem Level: 82\n--------\n"+body+last;
        string Reward(ReferenceMod m){
            var lines=m.Text.Split('\n');
            int bonus=TextUtil.First(lines.Single(l=>l.Contains("Waystones found")));
            var line=lines.First(l=>l.Contains("% more")&&!l.Contains("Waystones")&&!l.Contains("Monster Life"));
            string property=line.Contains("Effectiveness")?"Monster Effectiveness":line.Contains("Pack size")?"Pack Size":
                line.Contains("Rarity of Items")?"Item Rarity":"Monster Rarity";
            return $"{property}: +{TextUtil.First(line)}% (augmented)\nWaystone Drop Chance: +{bonus}% (augmented)";
        }
        foreach(string name in new[]{t15,t16})foreach(var id in b.Ids[b.Bases[name].Pool]){
            var m=b.Mods[id];
            foreach(bool adv in new[]{true,false})foreach(bool high in new[]{true,false}){
                var r=app.Read(Map(name,Reward(m),Printed(m,high,adv)));
                Check(r.Item.Map?.Rolls.SingleOrDefault()?.Mod.Id==id&&r.Map?.Details.Rolls.Length==1&&r.Quality=="Light"&&
                    r.Map.Fields[2].Value!="Other effects",$"{name} {id} advanced {adv} high {high} {r.Reason}");
                n++;
            }
        }
        string[] full=["MapMonsterDamageAsFire3","MapMonsterStunBuildup3","MapMonsterBleeding3","MapMonsterArmourBreak3",
            "MapPlayerEnfeeble1","MapSpreadBurningGround3","MapMonsterStunAilmentThreshold3","MapMonsterArmoured1"];
        var eight=Map(t15,"Monster Effectiveness: +86%\nMonster Rarity: +37%\nWaystone Drop Chance: +110%",
            string.Join('\n',full.Select(k=>affix(k))),"\n--------\nCorrupted");
        var best=app.Read(eight);
        Local(best);
        Check(best.Quality=="Excellent"&&best.Map?.Details.Rolls.Length==8&&best.Map.Fields[3].Value=="None","Eight effects including hybrid · "+best.Reason);
        var lines=Printed(b.Mods["MapMonsterStunAilmentThreshold3"],true,true).Split('\n');
        var reverse=eight.Replace(lines[1]+"\n"+lines[2],lines[2]+"\n"+lines[1]);
        Check(reverse!=eight&&app.Read(reverse).Quality=="Excellent","Client can reverse the order of threshold lines");
        Check(app.Read(eight.Replace(lines[1],lines[2])).Quality=="Unverified","A repeated line is not a hybrid");
        var rarity=new[]{"MapMonsterLifeIncrease3","MapMonsterArmourBreak3","MapMonsterDamageIncrease3",
            "MapMonsterArmoured1","MapMonstersBaseSelfCriticalMultiplier3","MapMonsterEnergyShield1"};
        var rareMap=Map(t15,"Monster Rarity: +103%\nItem Rarity: +13%\nWaystone Drop Chance: +85%",
            string.Join('\n',rarity.Select(k=>affix(k))));
        Check(app.Read(rareMap).Title=="Keep for rare monsters","Protect a rare-monster specialist roll without effectiveness");
        Check(app.Read(eight.Replace("+86%","+85%")).Quality=="Unverified","Cross-check printed rewards");
        Check(app.Read(eight.Replace("Tier 15","Tier 14")).Map==null,"No low-tier Expedition grade");
        var cold=b.Mods["MapMonsterDamageAsCold3"];
        var changed=Map(t16,Reward(cold),Printed(cold,true,true));
        Check(app.Read(changed).Quality=="Unverified"&&app.Read(changed+"\n--------\nCorrupted").Quality=="Light","T15 roll retained through corruption");
        var pair=Map(t15,"Pack Size: +9%\nMonster Effectiveness: +13%\nWaystone Drop Chance: +40%",
            affix("MapMonsterSpeedIncrease3")+"\n"+affix("MapMonsterStunBuildup3"));
        var speed=app.Read(pair);
        Check(speed.Map?.Fields[2].Value=="Speed + stun"&&speed.Map.Context=="","Combined warning does not repeat itself");
        Check(app.Read(pair.Replace("15(10-15)","10(10-15)")).Quality==speed.Quality,"Danger roll cannot improve reward rating");
        Check(app.Read(pair.Replace("Pack Size: +9%","")).Quality=="Unverified","Never estimate missing reward totals");
        Check(app.Read(pair.Replace("Pack Size: +9%","Pack Size: +9%\nPack Size: +9%")).Quality=="Unverified","Duplicate properties");
        Check(Cards.Paired(best,"Version changed").Caution=="Version changed","Data change remains visible");
        var sample=Cards.Paired(best,null);
        Check(sample.Map is {Effects.Length:8,Remaining:0}&&sample.Basis==null&&!sample.CanCompare,"price target without automatic gear search");
        Check(Cards.Paired(app.Read(eight.Replace("+86%","+85%")),null).Map==null,"bad totals cannot match");
        Check(Cards.Paired(app.Read(eight.Replace("Revives Available: 0 (augmented)\n","")),null).Map==null,"unknown revives cannot match");
        Check(Cards.Paired(app.Read(eight.Replace("Corrupted","Twice Corrupted")),null).Map==null,"special corruption stays manual");
        var quote=new AskUpdate(42,AskState.MapAsks,Map:new(MapRead.Estimate,new AskBand("Ex",5,6,7),Estimate:5,AgeSeconds:154));
        var test=new Request(43,CardAction.Price,17,"",quote);
        Check(Wire.Valid(test)&&Wire.Valid(JsonSerializer.Deserialize<Request>(JsonSerializer.Serialize(test))!),"bounded map reply roundtrip");
        Check(!Wire.Valid(test with{Update=quote with{Map=new(MapRead.Estimate,new AskBand("Ex",5,6,2),Estimate:5)}}),
            "few asks cannot be called an estimate");
        Check(!Wire.Valid(test with{Update=quote with{Amount="5 Ex"}}),"mixed gear and map data");
        Check(!Wire.Valid(test with{Update=quote with{For=44}}),"stale price association");
        Console.WriteLine($"Map checks · {n} catalogue endpoint copies, pairs, ambiguity, reward reconciliation and local cards");
    }
}
