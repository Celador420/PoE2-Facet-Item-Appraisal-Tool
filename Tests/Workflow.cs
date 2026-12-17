using Facet;
using System.Text.Json;
using System.IO;
using static Facet.TextUtil;
internal static partial class QA{
    static void Workflow(){
        var gate=new CopyGate();
        CopyGate.Step Poll(bool mod,bool key,uint serial,long tick)=>gate.Update(mod,key,serial,tick);
        bool Idle(bool mod,bool key,uint serial,long tick)=>Poll(mod,key,serial,tick)==CopyGate.Step.Idle;
        Check(Idle(false,false,100,0)&&Idle(true,false,100,16)&&Idle(true,true,100,35)&&Idle(true,true,101,63),"Wait for manual press and copy");
        Check(Poll(true,false,101,110)==CopyGate.Step.Read,"Read once after quick tap");
        Check(Idle(true,false,101,128)&&Idle(true,true,102,146)&&Poll(true,true,102,215)==CopyGate.Step.Read,"Game completed copy before next poll");
        Check(Enumerable.Range(1,120).All(k=>Idle(true,true,(uint)(102+k),215+16*k)),"Holding C does not repeat even on clipboard changes");
        Check(Idle(true,false,222,2300)&&Idle(true,true,222,2315)&&Poll(true,true,222,2745)==CopyGate.Step.NoChange,"No stale item reused on empty copy");
        Check(Idle(true,true,223,2775),"Late change ignored");
        gate.Reset();
        Check(Idle(true,false,224,3000)&&Idle(true,true,224,3020)&&Poll(false,false,225,3700)==CopyGate.Step.NoChange,"Late different item refused");
        gate.Reset();
        Check(Idle(true,true,226,4000)&&Poll(true,false,226,4450)==CopyGate.Step.NoChange,"No baseline at first fast copy means no read");
        gate.Reset();
        Check(Idle(true,false,0,5000)&&Idle(true,true,0,5020)&&Idle(false,false,0,5120),"Zero counter never accepted");
        gate.Reset();
        Check(Idle(false,false,300,6100)&&!gate.Pending&&Idle(false,false,301,6300),"Losing focus clears pending copy");
        Check(CopyGesture.IsTitle("Path of Exile 2")&&!CopyGesture.IsTitle("Path of Exile")&&!CopyGesture.IsTitle("Path of Exile 2 - Google Chrome"),"Only game titles");
        var analyst=new Analyst(C,new Market("",false));
        var lines=new List<string>();
        foreach(var (key,text) in Cases){
            var r=analyst.Read(text);var link=Trade.Make(r);
            if(link==null){Check(false,"Missing link "+key);continue;}
            string unencoded=Uri.UnescapeDataString(link.Url[Trade.Prefix.Length..]);
            using var doc=JsonDocument.Parse(unencoded);
            var q=doc.RootElement.GetProperty("query");var it=r.Item;
            Check(link.Url.StartsWith(Trade.Prefix)&&link.Url.Length<4000&&q.GetProperty("type").GetString()==it.Base&&
                q.GetProperty("status").GetProperty("option").GetString()=="available"&&
                q.TryGetProperty("name",out var name)==it.Unique&&(!it.Unique||name.GetString()==it.Name)&&
                (!it.Gear||q.GetProperty("filters").GetProperty("type_filters").GetProperty("filters").GetProperty("rarity").GetProperty("option").GetString()==it.Rarity.ToLowerInvariant())&&
                link.Filters.All(f=>C.TradeIds.Contains(f.Id))&&!unencoded.Contains("seller")&&!unencoded.Contains("Note:")&&!unencoded.Contains("whisper"),"Search envelope "+key);
            if(key=="bow-jewel")Check(link.Filters.Count==4&&link.Filters.All(s=>s.Min!=null)&&!unencoded.Contains("Gale Eye"),"Jewel search with four graded thresholds");
            if(key=="unid")Check(link.Filters.Count==0&&unencoded.Contains("\"unidentified_tier\":{\"min\":4}"),"No invented unidentified filters");
            if(key=="base82")Check(unencoded.Contains("\"ilvl\":{\"min\":82}"),"Search item-level threshold");
            if(key=="exceptional")Check(unencoded.Contains("\"quality\":{\"min\":25}")&&unencoded.Contains("\"rune_sockets\":{\"min\":3}"),"Quality and sockets in comparable search");
            if(key=="corrupt")Check(unencoded.Contains("\"corrupted\":{\"option\":\"true\"}"),"Corrupt only");
            var broad=Trade.Make(r,true);
            Check(broad!=null&&broad.Filters.Count==0,"Second broad search "+key);
            lines.Add(key+"  "+unencoded);
        }
        File.WriteAllLines("Verification/Search structures.txt",lines);
        const string ring="Item Class: Rings\nRarity: Rare\nSmall Loop\nGold Ring\n--------\nItem Level: 80\n--------\n";
        string rarity=" increased Rarity of Items found";
        foreach(var amount in new[]{14,19,25,37}){
            var flat=analyst.Read(ring+amount+"%"+rarity);
            Check(flat.Item.Partial&&flat.Item.Open("Prefix")==null&&flat.Item.Open("Suffix")==null&&
                flat.Item.Explicits.Single().Issue.Contains("combined")&&flat.Top==0&&flat.Noteworthy,"Merged item rarity on plain copy "+amount);
        }
        var separate=analyst.Read(ring+"{ Prefix Modifier \"Hoarder's\" (Tier: 1) }\n19(16-19)%"+rarity+"\n{ Suffix Modifier \"of Archaeology\" (Tier: 1) }\n18(15-18)%"+rarity);
        Check(separate.Top==2&&separate.Item.Open("Prefix")==2&&separate.Item.Open("Suffix")==2&&!separate.Item.Partial,"Advanced copy verifies both rarity affixes");
        var single=analyst.Read(ring+"6%"+rarity);
        Check(!single.Item.Partial&&single.Item.Explicits.Single().Side=="Suffix","Below minimum possible total, one unambiguous rarity suffix");
        var rareBase=Cases["base82"].Replace("Evasion Rating: 255","Evasion Rating: 255\nSockets: S S");
        Check(analyst.Read(rareBase).Reason.Contains("above the usual count"),"Game data socket limit on boots");
        var badClash=analyst.Read(Cases["armour"].Replace("Level: 82","Level: 32"));
        Check(badClash.Item.Partial&&badClash.Craft.Count==0&&badClash.Noteworthy,"Overlevel modifiers never rated low");
        var temp="Item Class: Body Armours\nRarity: Unique\nTemporalis\nSilk Robe\n--------\nItem Level: 80\n--------\n{ Unique Modifier }\nSkills have -1.98(2-1) seconds to Cooldown";
        var slow=analyst.Read(temp);
        Check(slow.Item.Mods.Single().Within is >.979 and <.981&&slow.Reason.Contains("1.98")&&slow.Price.Ex==null,"Cooldown negative direction");
        Check(Trade.Make(slow)!.Filters.SingleOrDefault()?.Max is >-1.99 and <-1.7,"Negative trade comparison");
        var either="Item Class: Belts\nRarity: Unique\nIngenuity\nUtility Belt\n--------\nItem Level: 82\n--------\n{ Unique Modifier }\n30(20-30)% increased bonuses gained from left Equipped Ring\n{ Unique Modifier }\n20(20-30)% increased bonuses gained from right Equipped Ring";
        var sides=analyst.Read(either);
        Check(sides.Price.Ex==null&&sides.Reason.Contains("30% left")&&sides.Reason.Contains("20% right"),"Match both ring rolls");
        var ventor="Item Class: Rings\nRarity: Unique\nVentor's Gamble\nGold Ring\n--------\nItem Level: 82\n--------\n{ Unique Modifier }\n-40(-40-40)% to Fire Resistance\n{ Unique Modifier }\n+40(-40-40)% to Lightning Resistance";
        var mixed=analyst.Read(ventor);
        Check(mixed.Quality=="Mixed"&&mixed.Item.Mods[0].Within==0&&mixed.Item.Mods[1].Within==1,"Positive and negative resistance across zero");
        var magic="Item Class: Belts\nRarity: Magic\nHeavy Belt of Nourishing\n--------\nItem Level: 81\n--------\n{ Suffix Modifier \"of Nourishing\" (Tier: 1) }\n25(25-23)% reduced Flask Charges used";
        var belt=analyst.Read(magic);
        Check(belt.Item.Base=="Heavy Belt"&&belt.Item.Explicits.Single().Within==1&&belt.Item.Open("Prefix")==1,"Lower cost better and magic capacity");
        var radius=analyst.Read(Refs["Sidekick.JewelParsing.1"]);
        Check(radius.Item.BaseInfo?.Sub=="Radius"&&radius.Verdict==Verdict.Review,"Check radius manually");
        var fragmented=analyst.Read(Cases["bow-jewel"]+"\n{ Prefix Modifier }");
        Check(fragmented.Noteworthy&&fragmented.Item.Partial&&fragmented.Craft.Count==0,"Missing modifier text");
        var identified=analyst.Read(Cases["bow-jewel"].Replace("Item Level: 42","Item Level: 42\n--------\n+10 to Dexterity (rune)"));
        Check(identified.Item.Explicits.Count()==4&&identified.Item.Mods.Count==5,"Socket effect consumes no affix");
        string radiusExample="""
            Item Class: Jewels
            Rarity: Rare
            Gleaming Eye
            Time-Lost Emerald
            --------
            Radius: Small
            --------
            Item Level: 80
            --------
            { Prefix Modifier "Perforating" }
            Small Passive Skills in Radius also grant 2(1-2)% increased Damage with Bows
            { Prefix Modifier "Archer's" }
            Small Passive Skills in Radius also grant 2(1-2)% increased Projectile Damage
            { Suffix Modifier "of Alacrity" }
            Notable Passive Skills in Radius also grant 2(1-2)% increased Attack Speed
            { Suffix Modifier "of Potency" }
            Notable Passive Skills in Radius also grant 9(6-9)% increased Critical Damage Bonus
            """;
        var jewel=analyst.Read(radiusExample);
        var scoped=Trade.Make(jewel)!;
        Check(jewel.Fit.Count==4&&jewel.Maxed==4&&!jewel.Item.Partial&&jewel.Verdict==Verdict.Investigate&&jewel.Reason.Contains("Small radius"),"Radius modifiers considered with scope");
        Check(scoped.Filters.Select(x=>x.Id).ToHashSet().SetEquals(new[]{"explicit.stat_2359002191","explicit.stat_2822644689","explicit.stat_455816363","explicit.stat_945774314"}),"Scoped search for time-lost bonuses");
        Check(scoped.Filters.Count(x=>x.Label.StartsWith("Small passive"))==2&&scoped.Filters.Count(x=>x.Label.StartsWith("Notable passive"))==2,"Radius labels preserved");
        Check(!scoped.Filters.Any(x=>Trade.Make(analyst.Read(Cases["bow-jewel"]))!.Filters.Any(t=>t.Id==x.Id)),"Time-lost never uses an ordinary stat id");
        var wrongScope=analyst.Read(radiusExample.Replace("Small Passive Skills","Notable Passive Skills"));
        Check(wrongScope.Item.Partial&&wrongScope.Verdict==Verdict.Review&&!Manual.Compatible(jewel.Item,wrongScope.Item,out _),"Unknown passive scope treated as uncertain");
        Check(analyst.Read(radiusExample.Replace("Time-Lost Emerald","Emerald")).Item.Partial,"No ordinary jewel gets radius credit");
        using var scout=JsonDocument.Parse(File.ReadAllBytes("Research/Scout-sixhours.json"));
        var logs=scout.RootElement.GetProperty("Items").EnumerateArray().Select(Market.LastObservation).ToArray();
        Check(logs.Length==100&&logs.Count(x=>x>0)==81,"Only 81 of 100 exact dated price and quantity pairs in the public example");
        long noon=DateTimeOffset.Parse("2026-12-15T03:00:00Z").ToUnixTimeSeconds();
        using var versionStamp=JsonDocument.Parse(File.ReadAllText("Verification/Version-at-publish.json"));
        var live=versionStamp.RootElement;
        long buildTime=DateTimeOffset.Parse(live.GetProperty("checkedAt").GetString()!).ToUnixTimeSeconds();
        Check(Market.ReadStamp(live,buildTime+60)?.Version==C.Build&&Market.ReadStamp(live,buildTime+90000)==null&&Market.ReadStamp(live,buildTime-90000)==null,"ExileData build data and date cutoffs");
        using var malformedStamp=JsonDocument.Parse("""{"checkedAt":"2026-12-15T03:00:00Z","games":{"poe2":"1.0rc"}}""");
        Check(Market.ReadStamp(malformedStamp.RootElement,noon+60)==null&&Market.ReadStamp(default,noon+60)==null,"Malformed or non-object build data ignored");
        var guard=new Market("",false);
        guard.Put(new Snapshot(Settings.League,"Exchange",Market.Now-4500,[new Observation("Test",500,410)]),false);
        guard.UpdateLeague(false);
        Check(guard.LiveCount(Market.Now)==0&&!guard.Look("Test",Market.Now).Any()&&guard.Inactive,"Retired league rejects even fresh listings");
        guard.UpdateLeague(true);
        Check(guard.LiveCount(Market.Now)==1&&!guard.Inactive,"Valid league clears the warning");
        var foot=new Snapshot(Settings.League,"Scout-armour",noon,[]);
        Check(logs.Count(x=>foot.LiveRow(new Observation("check",2,3,ObservedAt:x),noon))==75,"Only 75 of 100 observations fresh enough for a quote at replay time");
        using var swapped=JsonDocument.Parse("""{"CurrentPrice":10,"CurrentQuantity":9,"PriceLogs":[null,{"Time":"2026-12-15T00:00:00Z","Price":9,"Quantity":9},{"Time":"2026-12-15T00:00:00Z","Price":10,"Quantity":7}]}""");
        Check(Market.LastObservation(swapped.RootElement)==0,"Observation must match both quantity and price");
        var campaignBoots=analyst.Read("""
            Item Class: Boots
            Rarity: Rare
            Fast Step
            Threaded Shoes
            --------
            Item Level: 34
            --------
            { Prefix Modifier "Stallion's" }
            20% increased Movement Speed
            { Prefix Modifier "Stout" }
            +78(60-79) to maximum Life
            { Suffix Modifier "of the Drake" }
            +20(16-20)% to Fire Resistance
            { Suffix Modifier "of the Narwhal" }
            +20(16-20)% to Cold Resistance
            """);
        Check(!campaignBoots.Item.Partial&&campaignBoots.Top==0&&campaignBoots.Title=="Strong for levelling"&&campaignBoots.Reason.StartsWith("4 matching"),"Exceptional campaign gear gets its own flag");
        Check(campaignBoots.Quality=="Best at iLvl 34"&&campaignBoots.RollHint=="2 max · 1 fixed","Fixed movement speed and perfect variable rolls are counted separately");
        var lowSkill=analyst.Read("Item Class: Two Hand Maces\nRarity: Rare\nTraining Club\nFelled Greatclub\n--------\nItem Level: 22\n--------\n{ Suffix Modifier }\n+2 to Level of all Melee Skills");
        Check(!lowSkill.Item.Partial&&!lowSkill.Noteworthy&&lowSkill.Item.Explicits.Single().EffectiveTier==4,"+2 is low tier on a two-handed mace");
        var high=new Preferences{HighlightsOnly=true};
        Check(!high.Show(campaignBoots)&&!high.Show(lowSkill)&&high.Show(analyst.Read(Cases["bow-jewel"]))&&high.Show(analyst.Read(Cases["base82"])),"Optional highlights filter");
        Check(new Preferences().Show(lowSkill)&&new Preferences{FocusOnly=true}.Show(campaignBoots),"Default and review cards");
        var emptyMarket=new Market("",false);
        var rateMarket=new Market("",false);var current=Market.Now;
        rateMarket.Put(new Snapshot(Settings.League,"Exchange",current-4200,[
            new Observation("Divine Orb",142.5,3400,Pairs:[new PairPrice("Ex",3400,142.5,142.5)]),
            new Observation("Chaos Orb",6,500,Pairs:[new PairPrice("Ex",500,6,6)])
        ]),false);
        string offer=Cases["bow-jewel"]+"\n--------\nNote: ";
        Check(Listing.Read(offer+"~b/o 6 exalted",emptyMarket,current)?.Ex==6,"Accepted asking note");
        Check(Listing.Read(offer+"~price 2.5 divine",rateMarket,current)?.Ex==356.25,"Native ask conversion from completed hour");
        Check(Listing.Read(offer+"~price 1.5 divine",rateMarket,current+12000)?.Ex==null,"Stale ask conversion disabled");
        Check(Listing.Read(offer+"~price 4 chaos",rateMarket,current)?.Ex==null,"Low volume conversion disabled");
        Check(Listing.Read(offer+"~price 4 divine",emptyMarket,current)?.Ex==null,"Offline never guesses currency conversion");
        foreach(var note in new[]{"~price 2/5 divine","~b/o 2 mirror","~price 1 exalted\nNote: ~price 5 exalted","25 exalted","~b/o 0 exalted","~b/o -2 exalted","~price 25 exalted extra"}){
            Check(Listing.Read(offer+note,rateMarket,current)==null,"Unrecognised seller notes ignored");
        }
        Check(analyst.Read(offer+"~price 1000 exalted").Price.Ex==null,"One seller asking price cannot set a quote");
        var secret="TEST-PRIVATE-PRICE-550";
        var pasted=analyst.Read(Cases["bow-jewel"]+"\n--------\nNote: "+secret);
        Check(!Trade.Make(pasted)!.Url.Contains(secret)&&!new Desk.Entry(pasted.Item).CleanCopy.Contains(secret),"Personal note stays out of comparisons and saved copy");
        foreach(var raw in new[]{"","some web text","Rarity: Rare\nItem\n-----\nRarity: Unique\nBoots",Cases["rune"].Replace("4/10","999/10"),Cases["high-bow"]+new string('x',24500)}){
            bool rejected=false;try{analyst.Read(raw);}catch(FormatException){rejected=true;}
            Check(rejected,"Reject incomplete or multiple copies");
        }
    }
}
