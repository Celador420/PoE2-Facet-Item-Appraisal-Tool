using Facet;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
internal static partial class QA{
    static void UniqueCheck(){
        string abyssus="""
            Item Class: Helmets
            Rarity: Unique
            Abyssus
            Goliath Greathelm
            --------
            Item Level: 78
            --------
            299% increased Armour
            36% increased Critical Hit Chance
            +17 to all Attributes
            Every Rage also grants 1 to 3 Added Physical Damage to Melee Attacks
            Every Rage also grants 1% increased physical Damage Taken
            Every Rage also grants 1 Life gained per enemy killed
            Extra gore
            """;
        var market=new Market("",false);
        var now=Market.Now;
        var snap=new Snapshot(Settings.League,"Ninja-Armours",now-100,[new Observation("Abyssus|Goliath Greathelm",27,100,Properties:["(200-299)% increased Armour","(30-40)% increased Critical Hit Chance","+(10-20) to all Attributes"])]);
        market.Put(snap,false);
        var engine=new Analyst(C,market);
        var a=engine.Read(abyssus);
        var b=engine.Read(abyssus.Replace("299%","300%"));
        Check(a.Item.UniqueInfo!=null&&a.Item.Mods[0].Within==.99&&a.Maxed==0&&b.Maxed==1,"Observed maximum never becomes the possible maximum");
        Check(b.Item.Mods[0].Lines[0].Values[0].Range?.Hi==300&&a.Price.Reference&&b.Price.Ex==27&&b.Price.Reference,"Observed range subset is reference only");
        market.Put(snap with{Rows=[new Observation("Abyssus|Goliath Greathelm",80,150,Properties:["(100-301)% increased Armour"])]},false);
        Check(engine.Read(abyssus).Price.Ex==null,"Outside-range market data rejected");
        var boots=engine.Read("Item Class: Boots\nRarity: Unique\nThe Knight-errant\nMail Sabatons\n--------\nItem Level: 79\n--------\n10% increased Movement Speed\n85% increased Armour and Evasion\nGain 1 Valour for every metre travelled");
        Check(boots.Item.Mods[1].Within==.625&&boots.Item.Mods[1].Lines[0].Values[0].Range?.Lo==60,"Knight-errant armour uses the 1.0 mode");
        var old=engine.Read("Item Class: Boots\nRarity: Unique\nThe Knight-errant\nMail Sabatons\n--------\nItem Level: 77\n--------\n10% increased Movement Speed\n50% increased Armour and Evasion");
        Check(old.Item.Mods[1].Issue!=""&&old.Price.Ex==null,"Legacy roll needs exact review");
        var wrongEra=engine.Read(boots.Item.Original+"\nIron Reflexes");
        Check(wrongEra.Item.Uncertain&&wrongEra.Verdict==Verdict.Review&&wrongEra.Price.Ex==null&&wrongEra.Item.Mods.Any(x=>x.Issue=="Check version"),"Knight-errant legacy fixed property never treated as current");
        var bp="Item Class: Helmets\nRarity: Unique\nBlood Price\nFierce Greathelm\n--------\nItem Level: 80\n--------\n90% increased Armour\n+210 to maximum Life\nAttacks gain added Physical damage equal to 20% of their Life Cost\nEnemies in your Presence have at least 10% of Life Reserved\nBlood Magic";
        market.Put(snap with{Rows=[new Observation("Blood Price|Fierce Greathelm",35,91)]},false);
        var bpLive=engine.Read(bp);
        Check(bpLive.Price.Reference&&bpLive.Maxed==1&&!bpLive.Item.IncompleteUnique&&bpLive.Item.Mods[2].Lines[0].Values[0].Range is {Lo:15,Hi:20},"Actual Blood Price interval is 15 to 20 in this export");
        Check(engine.Read(bp.Replace("equal to 20%","equal to 33%")).Price.Ex==null,"Patch announcement endpoint does not override the live interval");
        var cut=engine.Read(bp.Replace("+210 to maximum Life\n",""));
        Check(cut.Item.IncompleteUnique&&cut.Price.Ex==null&&cut.Quality=="Partial"&&!Manual.Compatible(cut.Item,cut.Item,out _),"Truncated version cannot inherit a price or perfect grade");
        var quill=engine.Read("Item Class: Wands\nRarity: Unique\nThe Wicked Quill\nWithered Wand\n--------\nItem Level: 75\n--------\n95% increased Spell Damage\n+90 to maximum Mana\n+10% to Chaos Resistance");
        Check(quill.Item.Uncertain&&quill.Item.Mods.First().Within==null&&quill.Price.Ex==null,"A missing current effect with the old wording cannot use older endpoints");
        var quillCurrent=engine.Read(quill.Item.Original.Replace("95% increased Spell Damage","40% more Spell Damage"));
        Check(!quillCurrent.Item.Uncertain&&!quillCurrent.Item.IncompleteUnique&&quillCurrent.Item.Mods.First().Within is >.89 and <.91,"More and increased are separate affixes");
        var chest="Item Class: Body Armours\nRarity: Unique\nDoryani's Prototype\nScale Mail\n--------\nItem Level: 80\n--------\n82% increased Armour and Evasion\n+64 to maximum Life\n-40% to Lightning Resistance";
        var neg=engine.Read(chest);
        var lower=engine.Read(chest.Replace("-40%","-20%"));
        Check(!neg.Item.IncompleteUnique&&neg.Item.Mods.Last().Within==1&&lower.Item.Mods.Last().Within==0&&neg.Maxed==1,"Doryani's negative Lightning Resistance is desirable");
        Check(Trade.Make(neg)!.Filters.Any(t=>t.Label=="-40% to Lightning Resistance"&&t.Max==-38&&t.Min==null),"Search for more negative Doryani's resistance");
        var inc=engine.Read("Item Class: Belts\nRarity: Unique\nIngenuity\nUtility Belt\n--------\nItem Level: 80\n--------\n20% increased Charm Charges gained\n10% increased Charm Charges used\n29% increased bonuses gained from left Equipped Ring\n27% increased bonuses gained from right Equipped Ring");
        Check(inc.Item.Mods[0].Within==1&&inc.Item.Mods[1].Within==0&&inc.Price.Ex==null,"Signed increased branch has correct opposite directions");
        var dec=engine.Read(inc.Item.Original.Replace("increased Charm","reduced Charm"));
        Check(dec.Item.Mods[0].Within==0&&dec.Item.Mods[1].Within==1&&dec.Price.Ex==null,"Signed reduced branch has correct opposite directions");
        var dream=engine.Read("Item Class: Gloves\nRarity: Unique\nDreamer's Benediction\nSpiral Wraps\n--------\nItem Level: 82\n--------\n+45 to Evasion Rating\n+50 to maximum Energy Shield");
        Check(dream.Item.Mods[1].Within==1&&dream.Item.Mods[1].Lines[0].Values[0].Range is {Lo:30,Hi:50},"Dreamer's hybrid game record governs energy shield cap");
        Check(C.Uniques["Loreweave|Ornate Ringmail"].Variable&&C.Uniques["Grip of Kulemak|Abyssal Signet"].Variable&&C.Uniques["Serpent's Egg|Gold Amulet"].Variable,"Variable unique identities");
        var amulet=engine.Read("Item Class: Amulets\nRarity: Unique\nAstramentis\nStellar Amulet\n--------\nItem Level: 79\n--------\n+6 to all Attributes (implicit)\n--------\n+100 to all Attributes\n-4 Physical Damage taken from Attack Hits");
        Check(amulet.Item.Mods[0].Within==.5&&amulet.Item.Mods[1].Within==1&&amulet.Maxed==1&&amulet.Reason.Contains("106"),"Implicit and explicit values stay separate");
        var penalty=new StatLine("20(10-20)% reduced Attack Speed",C,false);
        Check(penalty.Direction<0&&penalty.Values[0].Goodness(penalty.Direction)==0,"A larger attack speed penalty is worse");
        var gain=new StatLine("10(10-20)% reduced Damage taken",C,false);
        Check(gain.Direction>0&&gain.Values[0].Goodness(gain.Direction)==0,"Damage taken reversed");
        var poison=engine.Read("Item Class: Body Armours\nRarity: Rare\nFrost Hide\nRusted Cuirass\n--------\nItem Level: 80\n--------\n{ Suffix Modifier \"of the Antidote\" (Tier: 1) }\n60(56-60)% reduced Poison Duration on you");
        Check(!poison.Item.Partial&&poison.Maxed==1&&poison.Fit.Name!="Poison attacks","Less poison on the wearer is beneficial and not offensive");
        Check(Trade.Make(poison)!.Filters.SingleOrDefault(x=>x.Id=="explicit.stat_3301100256") is {Min:null,Max:-59},"Inverted trade stat searches for more poison protection");
        var hate=engine.Read("Item Class: Gloves\nRarity: Unique\nHateforge\nMoulded Mitts\n--------\nItem Level: 82\n--------\n{ Unique Modifier }\nGain a random Charge on reaching Maximum Rage, no more than once every 3(3-6) seconds");
        Check(hate.Maxed==1&&Trade.Make(hate)!.Filters.Single().Max==3&&hate.Reason.Contains("shorter"),"A short cooldown interval is preferable");
        var curse=new StatLine("35(25-35)% reduced effect of Curses on you",C,false);
        Check(curse.Direction==1,"Curse mitigation has a positive direction");
        var block=new StatLine("You take 8(8-15)% of damage from Blocked Hits while Blocking",C,false);
        Check(block.Direction<0&&block.Values[0].Goodness(block.Direction)==1,"Taking less damage through a block");
        var cost=new StatLine("10(5-10)% increased Cost of Skills for each 200 total Mana Spent Recently",C,false);
        Check(cost.Direction==0&&cost.Values[0].Goodness(cost.Direction)==null,"Indigon mana breakpoint remains buyer-specific");
        var ring=engine.Read("Item Class: Rings\nRarity: Rare\nFrost Loop\nGold Ring\n--------\nItem Level: 80\n--------\n{ Suffix Modifier \"of Legerdemain\" }\n20(19-20)% increased Cast Speed\n{ Suffix Modifier \"of the Narwhal\" }\n+20(16-20)% to Cold Resistance");
        Check(!ring.Item.Partial&&ring.Fit.Name=="Spellcaster","A passive resistance does not decide the offensive spell element");
        var endpoint=new StatLine("100(60-100)% increased Armour and Evasion",C,false);
        Check(new Pattern("(61-92)% increased Armour and Evasion").ObservedFits(endpoint)&&!new Pattern("(61-92)% increased Armour and Evasion").Fits(endpoint),"Separate observation and actual limits");
        Check(!new Pattern("(60-101)% increased Armour and Evasion").ObservedFits(endpoint),"Impossible upper range");
        Check(!new Pattern("(60-100)% increased Armour and Energy Shield").ObservedFits(endpoint),"Wrong defensive pair");
        Check(C.Uniques["Prism of Belief|Diamond"].Variable,"Special affinity and jewel cases require separate pricing");
        var known=C.Uniques.Where(p=>p.Value.Lines.Length>0).ToArray();
        var directions=new SortedSet<string>();
        int graded=0,skip=0,wrong=0;
        var issues=new List<string>();
        foreach(var kv in known){
            string[] name=kv.Key.Split('|');
            if(kv.Value.Variable||name[1].StartsWith("Rune"))continue;
            string header="Rarity: Unique\n"+name[0]+"\n"+name[1]+"\n--------\nItem Level: 82\n--------\n{ Unique Modifier }\n";
            foreach(string template in kv.Value.Lines){
                var p=new Pattern(template);
                if(!p.Limits.Any(e=>e.Variable))continue;
                string test=TextUtil.Bounds.Replace(template,m=>TextUtil.F(double.Parse(m.Groups[1].Value,TextUtil.Inv)*(m.Value.StartsWith('-')?-1:1)));
                try{
                    var item=Parse(header+test);
                    var line=item.Mods.FirstOrDefault()?.Lines.FirstOrDefault();
                    if(line==null||!line.Values.Any(v=>v.Range?.Variable==true)){skip++;issues.Add(name[0]+" / "+test+" / unresolved");continue;}
                    if(!p.Fits(line)){wrong++;issues.Add(name[0]+" / "+test+" / conflicting "+line.Template);continue;}
                    directions.Add(line.Direction+" | "+line.Shape);
                    graded++;
                }catch(FormatException){skip++;issues.Add(name[0]+" / "+test+" / invalid");}
            }
        }
        var totals=$"Single-line unique template endpoint replay: {graded} ranges restored, {skip} unresolved, {wrong} inconsistent.";
        File.WriteAllLines("Verification/Unique directions.txt",directions);
        File.WriteAllLines("Verification/Unique replay.txt",new[]{totals}.Concat(issues));
        Console.WriteLine(totals);
        Check(graded>1400&&wrong==0&&skip==0,"Unique range recovery");
    }
}
