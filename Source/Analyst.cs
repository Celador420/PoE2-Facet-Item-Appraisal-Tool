namespace Facet;
internal enum Verdict { Routine, Level, Review, Base, Investigate, Identify, Reference }
internal sealed class Result(Item item)
{
    internal Item Item=item;
    internal GearReading? Review;
    internal MapReview? Map;
    internal Quote Price=new();
    internal Fit Fit=Fit.Empty;
    internal Combination? Pair;
    internal IndexedPair[] Indexed=[];
    internal PoolLine[] Levels=[];
    internal string ReferenceHint="";
    internal bool ExtraMatch(Affix m){
        if(!Fit.Members.TryGetValue(m,out var weight)||weight<.82)return false;
        // An optional specialisation such as poison duration must not become mandatory
        // solely because a poison character could also use two generic attack rolls.
        if(Item.Jewel&&Pair is {} p&&!p.Members.Any(x=>Combinations.Recognised(true,x.Id,m.Id)))return false;
        return m.Strength>=.68||m.TierCount==1&&!m.IsVariable;
    }
    internal bool HighlightPair=>Pair is {Strong:true} p&&!Fit.Members.Keys.Any(m=>!p.Contains(m)&&ExtraMatch(m));
    internal Verdict Verdict;
    internal string Title="Check manually",Reason="",Quality="Unknown",RollHint="",Synergy="—",SynergyHint="",Topic="";
    internal string Method="";
    internal bool Noteworthy=>Verdict is Verdict.Investigate or Verdict.Base or Verdict.Review;
    internal List<string> Notes=new();
    internal List<string> Craft=new();
    internal int Good,Top,Maxed;
    internal bool StrongForLevel;
    internal string Slots=>Item.Open("Prefix") is int p&&Item.Open("Suffix") is int s? p+s==0?"No open slots":$"Open · {p} prefix / {s} suffix":"Slots unverified";
    public void Set(Verdict v,string title,string why){Verdict=v;Title=title;Reason=why;}
}
internal sealed class Analyst(Catalogue c,Market m)
{
    readonly Parser parser=new(c);
    readonly Resolver resolver=new(c);
    internal Result Read(string raw,Quote? manual=null){
        var it=parser.Parse(raw);resolver.Resolve(it);
        return Analyse(it,manual);
    }
    internal Result Analyse(Item i,Quote? manual=null){
        var result=AnalyseCore(i,manual);
        c.Reference.AddLevels(result);
        MapAssessment.Apply(result);
        EquipmentReview.Apply(c,result);
        if(result.Review==null&&!i.SpecialBase&&!i.Locked&&!i.Fractured&&manual?.Alert!=true&&
           GearComparison.GloveSummary(i,result.Reason) is { } description)result.Reason=description;
        return result;
    }
    Result AnalyseCore(Item i,Quote? manual){
        var fits=Synergy.Candidates(i);
        var a=new Result(i){Fit=fits.FirstOrDefault()??new Fit("",new(),0,i.Explicits.Count()),Price=Pricing.Price(i,m,Market.Now)};
        if(manual?.Ex!=null)a.Price=manual;
        if(!i.Gear){
            if(i.Family is "Augment" or "Currency")Stack(a);
            else if(i.Family=="Support")a.Set(Verdict.Review,"Support gem","Check the skill and its support requirements. This gem has no equipment rolls.");
            else a.Set(Verdict.Review,"Outside scope","No gear rules apply to this item class.");
            return a;
        }
        if(i.Unidentified){
            a.Set(Verdict.Identify,"Identify first",i.UnidTier>0?$"Drop tier {i.UnidTier} improves the starting odds. Identify to see the actual rolls. T1 is strongest on a modifier.":"The hidden modifiers determine most of this item’s value.");
            a.Quality="Hidden";a.RollHint=i.UnidTier>0?"Drop tier "+i.UnidTier:"Identify in town";return a;
        }
        if(i.Variant is {} variant){variant.Apply(a);return a;}
        if(i.Unique){Unique(a);return a;}
        if(i.MapBase){
            a.Set(Verdict.Review,"Check map manually","Open the original item text to compare its effects and restrictions.");
            return a;
        }
        if(i.BaseInfo==null||i.Kind is "Transcendent Limb" or "Prospero's Coin"){
            a.Set(Verdict.Review,"Check manually","This base has no supported pool. No low-value verdict is possible.");return a;
        }
        if(i.Rarity=="Normal"){Base(a);return a;}
        a.Pair=Combinations.Find(i,fits,ref a.Fit);
        c.Reference.Match(a,fits);
        Grade(a);
        if(i.Kind=="Relic"){ReferenceBook.Relic(a);return a;}
        new Highlights(c).Add(a);
        EvaluateRare(a);
        GearComparison.Describe(a);
        Crafting(a);
        if(i.Partial||i.Locked||i.SpecialBase)a.Method="Compare the original properties. Open slots and normal crafting targets are withheld.";
        if(manual?.Alert==true&&a.Verdict!=Verdict.Investigate)a.Set(Verdict.Investigate,"Investigate","Your comparable asking prices make this worth checking.");
        return a;
    }
    static void Stack(Result a){
        var i=a.Item;
        a.Quality="Unknown";
        a.RollHint=i.Family=="Augment"?"Socketable":"Currency";
        a.Synergy=i.Family=="Augment"?"By slot":"—";a.SynergyHint=i.Effects.Count>0?"See socket effects":"";
        var first=i.Effects.FirstOrDefault(e=>e.StartsWith("Martial Weapon"))??i.Effects.FirstOrDefault();
        if(a.Price.Ex!=null){
            a.Set(a.Price.Alert?Verdict.Investigate:Verdict.Reference,a.Price.Alert?"Worth checking":"Exchange reference",a.Price.Evidence);
            var pair=i.Stack>1?a.Price.Ex.Value/i.Stack:a.Price.Ex.Value;
            a.RollHint=a.Price.Unit!=null?a.Price.Unit+" each":Quote.Full(pair)+" Ex each";
        }else if(a.Price.Disputed)a.Set(Verdict.Investigate,"Check the exchange",a.Price.Evidence);
        else if(a.Price.Alert)a.Set(Verdict.Investigate,"Check the exchange","A high price appeared in very few trades. Check current stock and prices in game.");
        else if(i.Rarity=="Gem")a.Set(Verdict.Review,"Lineage support","Too little trade history. Check current offers on the Currency Exchange.");
        else a.Set(Verdict.Review,"Check the exchange",first??a.Price.Evidence);
        if(i.Base=="Aldur's Legacy")a.Set(Verdict.Investigate,"Destructive socket effect","This rune can destroy an eligible unique to create a new rune. Check both items first.");
        a.Notes.AddRange(i.Effects);
    }
    static void Unique(Result a){
        var i=a.Item;
        var rolls=i.Mods.Where(x=>x.Source=="unique").SelectMany(x=>x.Quality).ToArray();
        int max=rolls.Count(x=>x>=.9999);a.Maxed=max;
        int unknown=i.Mods.Where(x=>x.Source=="unique").SelectMany(x=>x.Lines).Count(l=>l.Direction==0&&l.Values.Any(v=>v.Range?.Variable==true));
        a.Quality=rolls.Length==0?unknown>0||i.Uncertain||i.UniqueInfo?.Lines.Length==0?"Unrated":"Fixed / n.a.":
            unknown>0?"Partial":max==rolls.Length?"Max rolls":rolls.All(r=>r>=.65)?"High rolls":rolls.All(r=>r<=.25)?"Low rolls":"Mixed";
        a.RollHint=rolls.Length>0?$"{max}/{rolls.Length} at max":"No scored ranges";
        if(i.IncompleteUnique||i.Uncertain){
            a.Quality="Partial";
            a.RollHint="Verify the version";
        }
        if(unknown>0)a.Notes.Add($"{unknown} variable stat(s) have no clear better direction and are excluded.");
        var curated=i.Name switch{
            "Abyssus"=>("Rage melee","Compare critical chance and attributes. Each point of Rage also increases the physical damage you take."),
            "Doryani's Prototype"=>("Lightning hits","Nearby enemies share your Lightning Resistance. A more negative resistance roll can be the prized one."),
            "Grip of Kulemak"=>("Variable effects","The desecrated effects decide the use. Compare each actual modifier before pricing."),
            "Loreweave"=>("Ring modifiers","Match the three random ring modifiers and maximum resistances. Their interaction can dominate the value."),
            "Serpent's Egg"=>("Hatching","Check incubation and the hatched modifier. Compare at the same stage."),
            "Blood Price"=>("Life-cost attacks","Compare the Life roll and the percentage of attack Life cost added as physical damage. Match the Blood Magic version."),
            "Hateforge"=>("Rage cycling","A shorter charge interval allows more frequent triggers. Compare it separately from Rage on Hit."),
            "Indigon"=>("Mana scaling","The mana cost increase and spell damage roll interact. Match both to the buyer’s mana sustain."),
            "Scold's Bridle"=>("Self-damage","Taking more physical damage per mana spent can help some triggers and harm other builds. Check the exact conversion."),
            "Pledge of Absolution"=>("Armour break","Breaking your own armour changes defence and enables the unique bonus. Match the exact trade-off."),
            "Redemption"=>("Grenade skills","A shorter interval grants Explosive Rhythm more frequently. Check the cooldown penalty too."),
            "The Knight-errant"=>("Hybrid defence","Check the Armour and Evasion roll alongside movement speed. The two defence bonuses alternate."),
            "Headhunter"=>("Fast mapping","Rare monster kills grant temporary modifiers. This effect has little to steal on an isolated boss."),
            "Goldrim"=>("Levelling","The all-elemental resistance roll helps fill three gaps at once. Check that roll first."),
            "Ingenuity"=>("Ring scaling","Compare both ring bonuses individually. One strong side can hide a weak second side."),
            "Temporalis"=>("Cooldown builds","A more negative cooldown adjustment can change trigger thresholds. Check the exact value and base."),
            "Astramentis"=>("Attributes","Check the explicit all-attributes roll separately from the amulet implicit."),
            "Ventor's Gamble"=>("Roll dependent","Negative resistances and rarity can offset other rolls. Match signs, Spirit and rarity separately."),
            "The Adorned"=>("Jewel scaling","The effect roll and game rounding can change which corrupted magic jewels gain an extra point."),
            "Against the Darkness"=>("Tree dependent","Value depends on the two added bonuses and which passives are in range."),
            "Controlled Metamorphosis"=>("Tree dependent","Match the exact ring size and resistance penalty."),
            "Death's Harp"=>("Bow attacks","Compare the extra projectile chance and critical damage, including any 100% breakpoint."),
            "Grand Spectrum"=>("Jewel set","Compare the same jewel colour. Other socketed Grand Spectrums change the effect."),
            "Widowhail"=>("Quiver scaling","The quiver bonus roll matters. A stronger equipped quiver benefits more."),
            "Dream Fragments"=>("Mana scaling","Inspect maximum mana, mana regeneration and cold protection together."),
            "Hand of Wisdom and Action"=>("Attribute stack","Compare damage and speed scaling with the attributes a buyer would stack."),
            _=>("Unique effect","Compare the exact base and variable effects before listing.")
        };
        if(curated.Item1=="Unique effect"&&!i.IncompleteUnique&&!i.Uncertain&&i.UniqueInfo!=null){
            // Show a distinguishing effect alongside actual rolls on ordinary
            // named uniques. Keep the specific advice above on unusual mechanics.
            var effects=i.Mods.Where(x=>x.Source=="unique"&&x.Clear).SelectMany(x=>x.Lines).ToArray();
            var variable=effects.Where(l=>l.Values.Any(v=>v.Range?.Variable==true)).Select(l=>l.Display).ToArray();
            var defining=effects.Where(l=>l.Values.Length==0&&l.Display.Length is >5 and <=62)
                .OrderByDescending(l=>l.Display.Contains("Charge on use")).Select(l=>l.Display).FirstOrDefault();
            if(variable.Length>0){
                var summary=Join(defining,variable[0],defining==null?variable.ElementAtOrDefault(1):null);
                if(summary.Length<=117)curated=(defining?.Contains("Charge on use")==true?"On use":curated.Item1,summary);
            }
        }
        curated=(curated.Item1,Highlights.Unique(i,curated.Item2));
        a.Synergy=curated.Item1;a.SynergyHint="Build dependent";
        a.Notes.Add(curated.Item2);
        if(i.Locked||i.Uncertain||i.SpecialBase){
            var why=i.Corrupted&&!i.Uncertain&&!i.IncompleteUnique&&!i.SpecialBase&&i.UniqueInfo!=null&&curated.Item2.Length<=117
                ?Join("Corrupted",curated.Item2):"Match this exact version and its restrictions before comparing prices.";
            a.Set(a.Price.Alert?Verdict.Investigate:Verdict.Review,"Check variant",why);return;
        }
        if(i.Jewel||i.UniqueInfo?.Variable==true||i.Name is "Indigon" or "Scold's Bridle" or "Pledge of Absolution" or "Ingenuity" or "Ventor's Gamble" or "The Adorned" or "Widowhail" or "Temporalis"){
            a.Set(Verdict.Investigate,"Check exact rolls",curated.Item2);return;
        }
        if(max>0&&rolls.Length>0||a.Price.Alert||rolls.Any(x=>x>.95)){
            a.Set(Verdict.Investigate,"Investigate",max>0?$"{max} maximum roll{(max>1?"s":"")}. "+curated.Item2:curated.Item2);
        }else if(a.Price.Ex==null)a.Set(Verdict.Review,"Compare unique",curated.Item2);
        else a.Set(Verdict.Reference,"Compare rolls",curated.Item2);
    }
    static bool ExtraSockets(Item i){
        var b=i.BaseInfo;
        if(b==null)return false;
        return i.Sockets>b.NormalSockets;
    }
    void Base(Result a){
        var i=a.Item;var b=i.BaseInfo!;
        bool quality=i.Quality>20,sockets=ExtraSockets(i);
        bool notable=c.Premium.Contains(i.Base)&&i.Level>=82;
        string[] targets=m.ChanceTargets(i.Base,Market.Now).Take(3).ToArray();
        bool chance=c.Chance.Contains(i.Base);
        var best=i.Mods.Where(a=>a.Source=="implicit"&&a.Within==1&&a.Clear).SelectMany(a=>a.Lines).Where(l=>l.Values.Any(v=>v.Goodness(l.Direction)==1)).FirstOrDefault();
        a.Quality=quality?i.Quality+"% quality":sockets?i.Sockets+" sockets":i.Level>0?"iLvl "+i.Level:"Unknown";
        a.RollHint=best!=null?"Max implicit":"Uncrafted base";a.Synergy=chance?"Chance base":notable?"Craft base":"Base item";
        a.SynergyHint="Potential only";
        if(!i.EligibleBase||i.Partial){
            a.Synergy="Restricted";a.Set(Verdict.Review,"Check restrictions","Standard chance and crafting assumptions may not apply to this copy.");return;
        }
        Crafting(a);
        if(best!=null)a.Notes.Add("Maximum implicit · "+best.Display+". This property belongs to the base.");
        if(chance)a.Notes.Add("Your filter flags this normal base. Compare its straight sale value before risking an Orb of Chance.");
        if(targets.Length>0)a.Notes.Add("PoE2Scout marks these related uniques as chanceable · "+string.Join(", ",targets)+". No odds or resale value implied.");
        if(notable)a.Notes.Add("Selected by your crafting-base watch list at item level 82+. Demand still needs checking.");
        if(quality||sockets)a.Set(Verdict.Base,"Inspect base",Join(quality?$"Unusual {i.Quality}% quality":null,sockets?$"{i.Sockets} sockets is above the usual count":null)+". Compare the same base before crafting.");
        else if(chance)a.Set(Verdict.Base,"Check chance base","Your filter flagged this base. Check its plain price before using any currency.");
        else if(notable)a.Set(Verdict.Base,"Check crafting base",a.Craft.FirstOrDefault()??"High item level on a base from your crafting watch list.");
        else if(best!=null&&i.Kind is "Ring" or "Amulet" or "Belt" or "Quiver")a.Set(Verdict.Base,"Check base roll",best.Display+". Top of its implicit range. Compare this roll before crafting.");
        else if(i.Jewel||i.Level>=82&&b.Level>=70)a.Set(Verdict.Base,"Inspect base","High-level or specialist base. Check its exact properties with other uncrafted copies.");
        else a.Set(Verdict.Routine,"Ordinary base",a.Craft.FirstOrDefault(x=>x.Contains("Next"))??"No unusual property detected on this uncrafted copy.");
    }
    static void Grade(Result a){
        var i=a.Item;var aff=i.Explicits.ToArray();
        var checkedAff=aff.Where(m=>m.Clear).ToArray();
        a.Top=checkedAff.Count(x=>x.EffectiveTier==1&&x.TierCount!=1);
        a.Good=checkedAff.Count(x=>x.EffectiveTier is 1 or 2&&x.TierCount!=1);
        a.Maxed=checkedAff.Count(x=>x.Perfect);
        int known=checkedAff.Count(x=>x.Strength!=null);
        int variable=checkedAff.Count(x=>x.Within!=null);
        var grades=checkedAff.Where(x=>x.Strength!=null).Select(x=>x.Strength!.Value).ToArray();
        double grade=grades.Length==0?0:grades.Average();
        a.Quality=known==0?"Unrated":i.Jewel&&variable>0&&a.Maxed==variable&&variable==aff.Length?"All max":
            a.Top>0?(a.Good>a.Top?a.Top+" T1 + "+(a.Good-a.Top)+" T2":a.Top+" × T1"):a.Good>=2?a.Good+" × T2":grade>=.8?"Strong":grade>=.45?"Mixed":i.Jewel?"Low rolls":"Lower tiers";
        a.RollHint=known==0?"Check details":Join(variable>0?known>variable?$"{a.Maxed} max · {known-variable} fixed":$"{a.Maxed}/{variable} max":null,known<aff.Length?$"{known}/{aff.Length} rated":null,
            variable==0?"Fixed values":null);
        a.Synergy=i.Partial?"Provisional":a.Fit.Label;a.SynergyHint=a.Fit.Detail;
        if(a.Pair is {} pair&&!i.Partial){
            if(a.HighlightPair){
                a.Synergy="Strong pair";
                a.SynergyHint=pair.Use+" · 2/"+a.Fit.Total;
                if(i.Jewel){
                    a.Quality=pair.Perfect==2&&a.Maxed==aff.Length?"All max":pair.Perfect==2?"Pair at max":pair.Members.All(Combinations.NearTop)?"High rolls":"Good pair";
                    a.RollHint=$"Key rolls · {pair.Perfect}/2 max";
                }
            }
            a.Notes.Add(pair.Why);
        }
        if(i.Partial)a.Notes.Add("Only verified families count towards the tier grade. The build fit is provisional.");
        if(checkedAff.Any(x=>x.TierCount>1&&x.Within==1&&x.EffectiveTier>=4))a.Notes.Add("A maximum roll at a low tier is still a lower-tier stat.");
        if(i.Jewel&&checkedAff.Length>0)a.Notes.Add("Single-range jewel modifiers use their roll within the range. A printed T1 can still be a low roll.");
    }
    static void EvaluateRare(Result a){
        var i=a.Item;var fit=a.Fit;
        var compatible=fit.Members.Keys.Where(m=>m.Clear).ToArray();
        int strong=compatible.Count(m=>m.Strength>=.68);
        int fitCount=compatible.Length;
        var useful=i.Explicits.Where(m=>m.Clear).ToArray();
        var key=useful.SelectMany(x=>x.Lines).OrderByDescending(l=>l.Shape.Contains("level of all")?3:l.Shape.Contains("movement speed")?2:l.Shape.Contains("spirit")?1:0).FirstOrDefault(l=>
            (l.Shape.Contains("level of all")&&l.Values.FirstOrDefault()?.Value>=2)||
            (l.Shape.Contains("surpassing chance to fire")&&l.Values.FirstOrDefault()?.Value>=100)||
            (l.Shape=="#% increased movement speed"&&l.Values.FirstOrDefault()?.Value>=30)||
            (l.Shape=="# to spirit"&&l.Values.FirstOrDefault()?.Value>=40)||
            (l.Shape.Contains("to all elemental resistances")&&l.Values.FirstOrDefault()?.Value>=15)||
            (l.Shape.Contains("bonuses gained from equipped quiver")&&l.Values.FirstOrDefault()?.Value>=6)||
            l.Shape.Contains("maximum")&&l.Shape.Contains("resistance")&&l.Values.FirstOrDefault()?.Value>=1);
        var keyMod=key==null?null:useful.FirstOrDefault(x=>x.Lines.Contains(key));
        // A +2 may be best-in-slot on gloves and the very bottom tier on a two-handed weapon.
        // Tier strength and a useful supporting roll both matter. Preserve dedicated jewel breakpoints.
        bool standAlone=key!=null&&(i.Jewel||keyMod?.EffectiveTier==1||keyMod?.TierCount==1&&keyMod.Strength>=.68||
            key.Shape=="#% increased movement speed"&&key.Values[0].Value>=35);
        bool paired=keyMod!=null&&keyMod.EffectiveTier is 1 or 2&&compatible.Any(m=>m!=keyMod&&m.Strength>=.68);
        string facts=Highlights.Short(a);
        string phrase=fitCount>=2?$"{fitCount} modifiers work together for {fit.Name.ToLowerInvariant()}.":"";
        if(i.Jewel&&i.BaseInfo?.Sub=="Radius"){
            bool standout=!i.Partial&&fitCount>=3&&strong>=2;
            string radius=i.Radius!=""?i.Radius+" radius. ":"";
            a.Set(standout?Verdict.Investigate:Verdict.Review,"Check radius bonuses",radius+
                (standout?phrase+" Count the matching small and notable passives in range.":"Check the passives in reach. Each effect needs the matching passive type."));return;}
        if(i.Fractured||ExtraSockets(i)||i.Quality>20){
            string property=i.Fractured?"Fractured modifier":i.Quality>20?$"{i.Quality}% quality":"Extra socket";
            a.Set(Verdict.Investigate,"Inspect special item",property+". "+(phrase!=""?phrase:"Compare the same special property before pricing."));return;
        }
        if(i.Partial||i.SpecialBase){
            if(standAlone||paired||a.Top>=2||strong>=3&&a.Good>=2){
                a.Set(Verdict.Investigate,"Verify strong item",(key!=null?key.Display+". ":"Strong verified stats. ")+"Other lines need a manual check.");return;}
            a.Set(Verdict.Review,"Check manually",i.Explicits.Any(x=>x.Conflict)?"The copied stats differ from the normal modifier pool. Inspect the flagged lines.":"Some properties are unresolved. Check the original before selling.");return;
        }
        if(a.HighlightPair&&a.Pair is {} p){
            var slots=new List<string>();
            if(i.Open("Prefix") is >0)slots.Add(i.Open("Prefix")==1?"open prefix":"open prefixes");
            if(i.Open("Suffix") is >0)slots.Add(i.Open("Suffix")==1?"open suffix":"open suffixes");
            var next=slots.Count>0?" · "+string.Join(" and ",slots):"";
            var label=p.Summary.Length<=91?p.Summary:p.Use+" · "+p.Why;
            a.Set(Verdict.Investigate,"Keep for a price check",label.TrimEnd('.')+next+".");
            return;
        }
        if(key!=null&&(standAlone||paired)){
            string secondary=facts!=""&&!key.Shape.Contains("surpassing chance")&&!key.Shape.Contains("to spirit")&&!key.Shape.Contains("bonuses gained from equipped quiver")?facts:phrase;
            a.Set(Verdict.Investigate,"Investigate",key.Display+". "+(secondary!=""?secondary:"Compare this property even if the remaining rolls are weak."));return;
        }
        if(i.Jewel){
            if(i.Rarity=="Magic"&&a.Maxed>0&&i.Open("Suffix")+i.Open("Prefix")>0){a.Set(Verdict.Base,"Jewel starting point","A maximum roll and a free magic slot. Check the family before adding another modifier.");return;}
            if(fitCount>=4&&strong>=1||fitCount>=3&&strong>=2||fitCount>=3&&a.Maxed>=2)
                a.Set(Verdict.Investigate,"Investigate",facts!=""?facts:phrase+" Compare matching combinations, including the roll ranges.");
            else if(i.Locked||i.SpecialBase)a.Set(Verdict.Review,"Check restricted jewel","Compare the exact effects and restriction. Corrupted jewels can have special uses.");
            else if(fitCount>=3||fitCount>=2&&strong>=2||a.Pair?.WorthReview==true||a.Maxed>=3||i.Mods.Any(x=>x.Source is "corrupted" or "desecrated")){
                a.Set(Verdict.Review,"Review jewel",a.Maxed>=3&&fitCount<3?"High rolls point to different builds. Compare the useful pair separately.":fitCount>=3&&strong==0?phrase+" Low rolls limit this combination. Compare a similar roll.":a.Pair?.WorthReview==true?a.Pair.Summary+". Check the other rolls and open slots.":phrase+" Compare the useful stats together.");
            }else a.Set(Verdict.Routine,"No standout combo",fitCount<2?"No clear combination in the supported build profiles. Niche demand is possible.":phrase+" The roll quality is modest.");
            return;
        }
        if(strong>=3&&fitCount*5>=fit.Total*3&&(a.Top>=1||a.Good>=2)||a.Top>=2&&fitCount>=2&&fit.Label!="Split"&&strong>=2||a.Good>=3&&fitCount>=3&&fit.Label!="Split"&&strong>=2||i.Pdps>=400&&i.Kind=="Bow"||i.Es>=500&&i.Kind=="Body Armour"){
            a.Set(Verdict.Investigate,"Investigate",facts!=""?facts:phrase!=""?phrase+" Compare the final stats and strongest affixes.":"Several high tiers or a strong final stat deserve a closer look.");return;}
        if(a.Top>=3&&fitCount*5<fit.Total*3){a.Set(Verdict.Review,"Check the combination","Several top tiers, but at most "+fitCount+" verified affixes align with one supported build.");return;}
        if(i.Locked){a.Set(Verdict.Review,"Check restricted item","Compare copies with the same restriction. Ordinary crafting does not apply.");return;}
        if(i.Explicits.Any(x=>x.Special)){
            a.Set(Verdict.Review,"Review special mod","A special source changes the available combinations. Check the specific property.");return;}
        if(key!=null&&keyMod?.EffectiveTier is 1 or 2){
            a.Set(Verdict.Review,"Check the key roll",key.Display+". Compare this tier and the other properties together.");return;}
        bool craftStart=i.Rarity=="Magic"?a.Top>=1:a.Top>=1&&a.Good>=2&&strong>=1&&fitCount>=2;
        if(craftStart&&i.Level>=60&&(i.Open("Prefix")>=1||i.Open("Suffix")>=1)){
            a.Set(Verdict.Base,"Consider crafting","High-tier roll with room for another modifier. Check the open side before spending currency.");return;}
        if(i.Level is >=10 and <65){
            int near=compatible.Count(m=>m.BestAllowed!=null&&m.EffectiveTier==m.BestAllowed&&(m.Within==null||m.Within>=.70));
            if(near>=3||a.StrongForLevel){
                if(near>=3&&near==useful.Length&&a.Top==0)a.Quality="Best at iLvl "+i.Level;
                string line=near>=3?$"{near} matching stats are in their best tiers for iLvl {i.Level}.":a.Notes.FirstOrDefault(x=>x.Contains("high-roll comparison"))??"Strong for this item level.";
                a.Set(Verdict.Review,"Strong for levelling",line+" Compare campaign gear separately.");return;
            }
        }
        if(i.Kind=="Boots"&&i.Level is >0 and <55&&useful.Any(m=>m.Id=="MovementVelocity")){
            var speed=useful.First(m=>m.Id=="MovementVelocity").Lines[0].Display;
            a.Set(Verdict.Level,"Levelling option",speed+". A useful campaign roll. Compare Life and resistances before swapping.");return;}
        if(a.Top==0&&a.Good==0&&useful.Length>0&&useful.All(x=>x.Strength<.35)){
            a.Set(i.Level<55&&fitCount>=2?Verdict.Level:Verdict.Routine,i.Level<55&&fitCount>=2?"Levelling option":"Lower tiers","Even perfect rolls in these tiers offer limited endgame scaling.");return;
        }
        if(fitCount>=3&&strong>=2||a.Top>=2||a.Top>=1&&strong>=1&&fitCount>=2||a.Good>=2&&strong>=1){
            a.Set(Verdict.Review,"Worth a look",facts!=""?facts:phrase!=""?phrase:"One or more strong tiers. Check how useful the rest of the item is.");return;}
        if(i.Level is >0 and <55&&fitCount>=2){
            a.Set(Verdict.Level,"Levelling option",phrase+" Compare against what you have equipped.");return;}
        a.Set(Verdict.Routine,"No standout found","No strong combination in the checked profiles. Niche uses may still exist.");
    }
    void Crafting(Result a){
        var i=a.Item;
        if(i.Locked||i.Unidentified||i.Unique||i.Partial||i.SpecialBase||i.Level<=0||i.Rarity!="Normal"&&!i.Explicits.Any())return;
        if(i.Jewel){
            if(i.BaseInfo is {} jb&&jb.Sub!="Radius"&&i.Rarity=="Rare"&&a.Pair!=null){
                var existing=i.Explicits.Where(m=>m.Def!=null).ToArray();
                var excluded=existing.SelectMany(m=>m.Def!.Exclusions).ToHashSet();
                var tags=existing.SelectMany(m=>m.Def!.Tags).ToHashSet();
                foreach(var option in c.Pool(jb).All.Where(d=>d.Kind=="Jewel"&&d.Level<=i.Level&&i.Open(d.Side)>0&&
                    !d.Exclusions.Any(excluded.Contains)&&!d.Blocked.Any(tags.Contains)&&
                    !existing.Any(m=>m.Def!.Blocked.Intersect(d.Tags).Any())&&Combinations.Supports(a.Pair,d))
                    .OrderByDescending(x=>x.Group is "ProjectileDamage" or "IncreasedBowDamageForJewel")
                    .ThenBy(x=>x.Group,StringComparer.Ordinal).Take(4))
                    a.Craft.Add(option.Side+" · "+string.Join(" / ",option.Lines));
                if(a.Craft.Count>0)a.Method="Your strongest pair leaves room for another compatible roll. An open slot can be valuable as it is.";
            }
            return;
        }
        if(i.Kind is "Charm" or "Flask" or "Transcendent Limb" or "Prospero's Coin")return;
        if(i.Rarity=="Magic")a.Method="Slot count assumes the current magic rarity. Rarity upgrades are separate.";
        string[] focus=i.Kind switch{
            "Boots"=>["MovementVelocity","IncreasedLife","LocalEnergyShield","LocalEvasionRating"],
            "Bow"=>["LocalPhysicalDamagePercent","AdditionalArrowChanceCanExceed100%","GlobalIncreaseProjectileSkillGemLevelWeapon","LocalPhysicalDamage","LocalIncreasedAttackSpeed"],
            "Quiver"=>["AdditionalArrowChanceCanExceed100%","DamageWithBowSkills","ProjectileSpeed","GlobalIncreaseProjectileSkillGemLevel"],
            "Wand" or "Staff" or "Focus"=>["WandMoreSpellDamage","GlobalIncreaseSpellSkillGemLevel","SpellDamage","IncreasedCastSpeed","LocalEnergyShield","SpellCriticalStrikeChance"],
            "Sceptre"=>["GlobalIncreaseMinionSpellSkillGemLevel","BaseSpirit","MinionDamage"],
            "Amulet"=>["BaseSpirit","GlobalIncreaseProjectileSkillGemLevel","AllAttributes","GlobalIncreaseSpellSkillGemLevel","GlobalIncreaseMinionSpellSkillGemLevel"],
            "Body Armour" or "Helmet" or "Gloves" or "Shield"=>["LocalEnergyShield","LocalEvasionRating","LocalPhysicalDamageReductionRating","IncreasedLife","BaseSpirit"],
            _=>["LocalPhysicalDamagePercent","LocalPhysicalDamage","LocalIncreasedAttackSpeed","IncreasedLife","AllAttributes","IncreasedMana"]};
        foreach(var g in focus.Concat(["FireResistance","ChaosResistance","ColdResistance"])){
            var (cur,next)=resolver.Target(i,g);
            if(cur==null&&next==null)continue;
            string txt=cur!=null?$"{cur.Side} · {cur.Lines[0]} available at iLvl {cur.Level}.":"";
            if(next!=null)txt+= $" Next at iLvl {next.Level} · {next.Lines[0]}.";
            a.Craft.Add(txt.Trim());if(a.Craft.Count>=3)break;
        }
    }
}
