using Facet;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Facet.TextUtil;
internal static partial class QA{
    static string Specimen(string name,params string[] groups){
        var b=C.Bases[name];var pool=C.Pool(b).All;
        return ItemText(name,groups.Select(g=>pool.Where(x=>x.Kind is "Item" or "Jewel"&&x.Group==g).MaxBy(x=>x.Level)??throw new InvalidDataException(name+": unavailable "+g)).ToArray());
    }
    static string ItemText(string name,ModDef[] mods,int endpoint=2){
        var b=C.Bases[name];
        string Part(ModDef m)=>"{ "+m.Side+" Modifier \""+m.Name+"\" }\n"+
            string.Join("\n",m.Lines.Select(x=>Regex.Replace(x,@"\(("+Num+@")-("+Num+@")\)",v=>v.Groups[endpoint].Value+v.Value)));
        return "Item Class: "+b.Type+"\nRarity: Rare\nTrial Spark\n"+name+"\n--------\nItem Level: 85\n--------\n"+string.Join("\n",mods.Select(Part));
    }
    static void Pairs(){
        var e=new Analyst(C,new Market("",false));Result G(string k)=>e.Read(Cases[k]);
        const string dmg="explicit.stat_2843214518",speed="explicit.stat_681332047",shade="explicit.stat_3725547027";
        bool Same(TradeLink link)=>link.Filters.Count==2&&link.Filters.Any(f=>f.Id==dmg&&f.Min==10)&&link.Filters.Any(f=>f.Id==speed&&f.Min==4);
        var r=G("fulgent");
        foreach(var a in new[]{r,G("plain-fulgent"),e.Read(Cases["plain-fulgent"].Replace("Fulgent Vessel","Any Name").Replace("11% increased Attack Damage\n4% increased Attack Speed\nShades have 12% increased maximum Life","Shades have 15% increased maximum Life\n4% increased Attack Speed\n11% increased Attack Damage"))}){
            Check(a.HighlightPair&&a.Verdict==Verdict.Investigate&&a.Title=="Keep for a price check","Price-check alert for a strong pair even with an unrelated third roll");
            Check(a.Item.Open("Prefix")==1&&a.Item.Open("Suffix")==0&&a.Reason.Contains("open prefix"),"Correct one-sided capacity");
            Check(a.Price.Ex==null&&a.Price.Confidence=="None"&&a.Price.Value=="Unknown","Synergy gives no automatic currency prediction");
            Check(a.Fit.Name=="Attack builds"&&a.Fit.Count==2&&a.Pair?.Perfect==1&&a.Synergy=="Strong pair"&&a.Quality=="High rolls","Quality on the two key rolls");
            Check(a.Craft.Any(s=>s.Contains("Damage with Bows"))&&a.Craft.Any(s=>s.Contains("Projectile Damage"))&&a.Craft.All(s=>s.StartsWith("Prefix")),"Possible fourth affixes, on the right side: "+string.Join(" | ",a.Craft));
            var link=Trade.Make(a)!;
            Check(Same(link)&&!link.Url.Contains(shade)&&!link.Url.Contains("pseudo_number")&&!link.Url.Contains("Fulgent"),"Nearby two-stat search without unrelated Shade or rare name");
            using var doc=JsonDocument.Parse(Uri.UnescapeDataString(link.Url[Trade.Prefix.Length..]));
            var q=doc.RootElement.GetProperty("query");
            Check(q.GetProperty("type").GetString()=="Emerald"&&q.GetProperty("stats")[0].GetProperty("filters").GetArrayLength()==2&&
                q.GetProperty("filters").GetProperty("type_filters").GetProperty("filters").GetProperty("rarity").GetProperty("option").GetString()=="rare","Parsed official search body");
            Check(Trade.Choices(a).Count==3&&Trade.Choices(a).Any(f=>f.Id==shade),"Excluded stat retained as a user option");
        }
        var c=new SearchChoice{Tight=true,OpenSlots=true};
        var tight=Trade.Make(r,choice:c)!;
        Check(tight.Filters.Count==3&&tight.Filters.Any(f=>f.Id==dmg&&f.Min==11)&&tight.Filters.Any(f=>f.Id==speed&&f.Min==4)&&
            tight.Filters.Any(f=>f.Id=="pseudo.pseudo_number_of_empty_prefix_mods"&&f.Min==1)&&!tight.Url.Contains(shade),"Exact minima and empty prefix switch");
        c.Ids=[shade,"invalid.id"];c.OpenSlots=false;
        Check(Trade.Make(r,choice:c)!.Filters.Single() is {Id:shade,Min:12}&&!Trade.Make(r,choice:c)!.Url.Contains("invalid"),"Manual selection whitelists only verified stat ids");
        c.Ids=[];Check(Trade.Make(r,choice:c)!.Filters.Count==0,"Allow manual removal of every stat");
        c.Reset();Check(!c.Changed&&Same(Trade.Make(r,choice:c)!),"Reset restores automatic search");
        var low=e.Read(Cases["plain-fulgent"].Replace("11%","8%").Replace("4%","2%").Replace("12%","15%"));
        Check(!low.HighlightPair&&low.Verdict!=Verdict.Investigate,"Weak combination does not inherit maximum unrelated stat");
        var good=e.Read(Cases["plain-fulgent"].Replace("11%","10%"));
        Check(good.HighlightPair&&good.Quality=="Good pair","Middle attack damage and maximum speed still flag useful interaction");
        var weakExtra=e.Read(Cases["plain-fulgent"]+"\n8% increased Projectile Damage");
        Check(weakExtra.HighlightPair&&Same(Trade.Make(weakExtra)!),"Do not require a minimum rolled filler on a strong attack pair");
        var strongExtra=e.Read(Cases["plain-fulgent"]+"\n12% increased Projectile Damage");
        Check(Trade.Make(strongExtra)!.Filters.Count==3&&!Trade.Make(strongExtra)!.Url.Contains(shade),"Keep a relevant high third roll and exclude other line");
        var locked=e.Read(Cases["fulgent"]+"\n--------\nCorrupted");
        Check(locked.Item.Locked&&!locked.HighlightPair&&locked.Craft.Count==0&&!Trade.Make(locked,choice:new(){OpenSlots=true})!.Url.Contains("pseudo_number"),"No open-slot promise on corrupted items");
        var bad=e.Read(Cases["fulgent"].Replace("11(8-12)","19(8-12)"));
        Check(bad.Item.Partial&&!bad.HighlightPair&&bad.Craft.Count==0&&!Trade.Make(bad)!.Url.Contains(dmg),"Impossible rolls never promoted or searched");
        Check(G("split-jewel").Verdict!=Verdict.Investigate&&Trade.Make(G("split-jewel"))!.Filters.Count==2,"Four unrelated high rolls do not force four filters");
        Check(!G("low-jewel").HighlightPair&&G("low-jewel").Verdict!=Verdict.Investigate,"Coherent low rolls do not get high priority");
        foreach(var key in new[]{"bow-jewel","caster-jewel","minions","poison","bleed","impale","shock","curse","trigger","boots","high-bow","armour"}){
            var a=G(key);var t=Trade.Make(a)!;
            Check(!a.Item.Partial&&a.Verdict==Verdict.Investigate,$"Broad positive {key} {a.Title}");
            Check((a.Pair!=null||a.Fit.Count>=3)&&a.Price.Ex==null&&t.Filters.All(s=>C.TradeIds.Contains(s.Id)),$"Verified combination and ids {key}");
            if(key is "minions" or "bow-jewel" or "caster-jewel")Check(t.Filters.Count==a.Item.Explicits.Count(),"Keep coherent high rolls on "+key+" "+string.Join(" ",t.Filters.Select(f=>f.Label)));
            if(key is "armour" or "high-bow")Check(t.Properties.Count>0&&t.Filters.All(f=>!f.From!.Id.StartsWith("Local")),"No redundant local filters "+key);
        }
        foreach(var (name,x,y,z) in new (string,string,string,string)[]{
            ("Sapphire","MinionDamage","MinionAttackSpeedAndCastSpeed","ShadeLife"),
            ("Sapphire","DamageWithTriggeredSpells","EnergyGeneration","MinionDamage"),
            ("Sapphire","WeaponSpellDamage","IncreasedCastSpeed","ShadeLife"),
            ("Emerald","ProjectileDamage","IncreasedBowDamageForJewel","ShadeDuration"),
            ("Diamond","GlobalEnergyShieldPercent","CriticalStrikeMultiplier","CompanionDamage"),
            ("Solar Amulet","BaseSpirit","GlobalIncreaseMinionSpellSkillGemLevel","ManaRegeneration"),
            ("Solar Amulet","BaseSpirit","GlobalIncreaseProjectileSkillGemLevel","ManaRegeneration")
        }){
            var a=e.Read(Specimen(name,x,y,z));var t=Trade.Make(a)!;
            string detail=x+" + "+y+" with "+z+" · "+a.Fit.Name+" "+a.Fit.Count+" "+string.Join(",",t.Filters.Select(f=>f.From!.Id))+" "+string.Join("/",a.Item.Warnings);
            Check(a.Verdict==Verdict.Investigate&&a.Pair is {Strong:true},"Recognise "+detail);
            Check(t.Filters.Select(f=>f.From!.Id).ToHashSet().SetEquals([x,y]),"Match only core "+detail);
        }
        var niche=e.Read(Specimen("Emerald","ShadeLife","ShadeDuration","AttackDamage"));
        Check(niche.Fit.Name=="Shade skills"&&Trade.Make(niche)!.Filters.All(f=>f.From!.Id.StartsWith("Shade")),"Shade modifiers are retained for actual Shade combinations");
        var magic=e.Read(Specimen("Emerald","AttackDamage","IncreasedAttackSpeed").Replace("Rarity: Rare","Rarity: Magic"));
        Check(magic.HighlightPair&&magic.Item.Open("Prefix")==0&&magic.Item.Open("Suffix")==0&&magic.Craft.Count==0,"Full magic jewel has two stats and no free magic slot");
        Check(G("unique").Pair==null&&G("radius").Pair==null&&G("rune").Pair==null&&G("unid").Pair==null,"No ordinary combinations on other item classes");
    }
}
