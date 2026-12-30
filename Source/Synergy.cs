namespace Facet;

internal sealed record Fit(string Name,Dictionary<Affix,double> Members,double Score,int Total)
{
    public int Count=>Members.Count;
    public string Label=>Total==0?"—":Count<2?"Limited":Count>=4&&Count*5>=Total*4?"Excellent":Count>=3&&Count*3>=Total*2?"Strong":Count==2&&Total==2?"Pair":Count*5<Total*3?"Split":"Partial";
    public string Detail=>Count<2?"No clear combination":Name+" · "+Count+"/"+Total;
    public static Fit Empty=>new("",new(),0,0);
}
internal static class Synergy
{
    // One vote per affix, including hybrid affixes. A vote needs a plausible common user.
    sealed record Profile(string Id,string Label,string? Element=null);
    static readonly Profile[] Profiles=[
        new("bow","Bow attacks"),new("xbow","Crossbow attacks"),
        new("caster","Cold spells","cold"),new("caster","Lightning spells","lightning"),
        new("caster","Fire spells","fire"),new("caster","Chaos spells","chaos"),new("caster","Spellcaster"),
        new("minion","Minion builds"),new("totem","Totems"),new("companion","Companions"),new("trap","Traps"),
        new("spear","Spear attacks"),new("dagger","Dagger attacks"),new("staff","Quarterstaff attacks"),new("mace","Mace attacks"),
        new("sword","Sword attacks"),new("melee","Melee attacks"),new("attack","Attack builds"),
        new("poison","Poison attacks"),new("bleed","Bleed attacks"),new("ignite","Ignite"),
        new("def","Life & defence"),new("es","Energy shield"),new("block","Shield defence"),new("attributes","Attributes"),
        new("flask","Flask sustain"),new("charm","Charm sustain"),new("spirit","Spirit & skills"),
        new("ailment","Damaging ailments"),new("shock","Shock"),new("freeze","Freeze & chill"),
        new("trigger","Triggered spells"),new("curse","Curse support"),new("mark","Mark skills"),
        new("rage","Rage attacks"),new("impale","Impale attacks"),new("parry","Parry"),
        new("banner","Banner support"),new("warcry","Warcries"),new("stun","Heavy stun"),
        new("break","Armour break"),new("shade","Shade skills"),new("shape","Shapeshifting"),
        new("thorns","Thorns"),new("rare","Item rarity"),new("mana","Mana defence"),new("talisman","Talisman attacks")
    ];
    static readonly Dictionary<string,string> WeaponLocks=new(){
        ["Bow"]="bow",["Quiver"]="bow",["Crossbow"]="xbow",["Spear"]="spear",["Quarterstaff"]="staff",["Dagger"]="dagger",
        ["One Hand Mace"]="mace",["Two Hand Mace"]="mace",["One Hand Sword"]="sword",["Two Hand Sword"]="sword",
        ["Talisman"]="talisman",["Wand"]="caster",["Staff"]="caster",["Focus"]="caster",["Sceptre"]="minion",["Trap"]="trap"
    };
    public static Fit Find(Item i)=>Candidates(i).FirstOrDefault()??new Fit("",new(),0,i.Explicits.Count());
    public static List<Fit> Candidates(Item i)
    {
        if(i.Unique||i.Unidentified)return [];
        var xs=i.Explicits.ToArray();
        if(xs.Length==0)return [];
        var pool=new List<Fit>();
        var prefer=WeaponLocks.GetValueOrDefault(i.Kind);
        foreach(var p in Profiles){
            if(prefer!=null&&p.Id!=prefer&&!(prefer=="minion"&&p.Id=="caster")&&!(prefer=="caster"&&p.Id=="minion")&&
                !(p.Id is "poison" or "bleed"&&prefer is "bow" or "dagger" or "spear" or "sword"))continue;
            var members=new Dictionary<Affix,double>();
            bool anchor=prefer==p.Id;
            foreach(var m in xs){
                if(!m.Clear||m.Lines.Any(x=>x.Conditional&&(i.BaseInfo?.Sub!="Radius"||x.ScopeTerms.Count==0)))continue;
                double w=m.Lines.Select(x=>Weight(x,p,i,prefer)).DefaultIfEmpty().Max();
                if(w<.52)continue;
                if(w>=.94)anchor=true;
                members[m]=w;
            }
            if(!anchor)continue;
            double score=members.Sum(k=>k.Value*(.72+.28*(k.Key.Strength??.4)));
            if(prefer==p.Id)score+=.16;
            if(p.Element!=null&&!members.Keys.Any(m=>m.Lines.Any(l=>l.Shape.Contains(p.Element)&&
                (!l.Shape.Contains("resistance")||l.Shape.Contains("penetrat")||l.Shape.Contains("exposure")))))continue;
            pool.Add(new Fit(p.Label,members,score,xs.Length));
        }
        // Unrestricted attack stats should not arbitrarily claim a single weapon.
        return pool.OrderByDescending(x=>x.Score).ThenByDescending(x=>x.Count).ToList();
    }
    static double Weight(StatLine l,Profile p,Item i,string? preferred)
    {
        string s=l.Shape;string id=p.Id;
        bool HasAny(params string[] a)=>a.Any(s.Contains);
        bool atk=id is "bow" or "xbow" or "staff" or "mace" or "sword" or "spear" or "dagger" or "melee" or "attack" or "poison" or "bleed" or "talisman";
        bool spell=id=="caster";bool elem=HasAny("fire damage","cold damage","lightning damage");
        bool def=id is "def" or "es" or "block";
        // "Leech ... of Physical Attack Damage as Life/Mana" describes recovery.
        // It neither adds attack damage nor works from the elemental part of a hit.
        if(l.OutOfRange||s.Contains("leech")||s.Contains("light radius")||s.Contains("reduced attribute requirements"))return 0;
        if(HasAny("recently","past eight","while stationary"," if ","during ","against enemies with")&&!HasAny("fully broken armour"))return 0;
        // Defensive ailment protection does not scale ailments inflicted by the player.
        if((s.EndsWith(" on you")||s.Contains(" on you ")||s.Contains("against you"))&&!HasAny("arcane surge")){
            if(HasAny("reduced ","debuffs on you expire"))return def?.64:0;
            return 0;
        }
        if(HasAny("rarity of items found"))return id=="rare"?1:0;
        if(HasAny("damage is taken from mana"))return id=="mana"?1:0;
        if(HasAny("warcry","warcries"))return id=="warcry"?1:0;
        if(HasAny("banner "))return id=="banner"?1:0;
        if(HasAny("impale"))return id=="impale"?1:0;
        if(HasAny("parry","parried"))return id=="parry"?1:0;
        if(HasAny("thorns"))return id=="thorns"?1:0;
        if(HasAny("shade ","shades "))return id=="shade"?1:0;
        if(HasAny("shapeshift"))return id is "shape" or "talisman"?1:0;
        if(HasAny("triggered spells","meta skills"))return id=="trigger"?1:0;
        if(HasAny("curse ","curses"))return id=="curse"?1:0;
        if(HasAny("mark skill","marks ","your mark"))return id=="mark"?1:0;
        if(HasAny(" rage")&&!s.Contains("rage of"))return id=="rage"?1:0;
        if(HasAny("armour break","fully broken armour","break #","breaks #"))return id=="break"?1:0;
        if(HasAny("stun buildup"))return id=="stun"?1:id=="mace"&&s.Contains("maces")?1:0;
        if(s.Contains("stun threshold")&&!s.Contains("energy shield"))return id=="def"?.77:0;
        if(s.Contains("from equipped shield"))return id=="block"?1:0;
        if(HasAny("minion","allies in your presence","offering"))return id=="minion"?1:0;
        if(HasAny("item rarity","rarity of items"))return id=="rare"?1:0;
        if(HasAny("companion","tame beast"))return id=="companion"?1:0;
        if(HasAny("totem"))return id=="totem"?1:0;
        if(HasAny("traps","trap ","hazard"))return id=="trap"?1:0;
        if(HasAny("charm "))return id=="charm"?1:0;
        if(HasAny("flask","charges gained","charges used"))return id=="flask"?1:0;
        if(HasAny("with crossbows","crossbow ","reload speed","additional bolt","grenade skills"))return id=="xbow"?1:0;
        if(HasAny("with bows","bow attacks","quiver","bow skill"))return id=="bow"?1:0;
        if(HasAny("quarterstav","quarterstaff"))return id=="staff"?1:0;
        if(HasAny("with daggers","dagger attacks"))return id=="dagger"?1:0;
        if(HasAny("with spears","spear attacks"))return id=="spear"?1:0;
        if(HasAny("with maces","mace attacks"))return id=="mace"?1:0;
        if(HasAny("with swords","sword attacks"))return id=="sword"?1:0;
        if(HasAny("poison duration","of poison","poison damage","chance to poison"))return id=="poison"?1:0;
        if(HasAny("bleeding you","bleed you","chance to bleed","magnitude of bleeding","increased bleeding duration"))return id=="bleed"?1:0;
        if(HasAny("ignite chance","magnitude of ignite","chance to ignite","ignite magnitude","flammability magnitude"))return id=="ignite"?1:0;
        if(HasAny("magnitude of shock","increased shock duration","chance to shock"))return id=="shock"?1:spell&&p.Element=="lightning"?.72:0;
        if(HasAny("freeze threshold"))return id=="def"?.77:0;
        if(HasAny("freeze buildup","chill duration on enemies"))return id=="freeze"?1:spell&&p.Element=="cold"?.82:0;
        if(HasAny("duration of ignite, shock and chill"))return id is "shock" or "freeze" or "ignite"?.88:0;
        if(HasAny("damaging ailment","ailments you inflict","chance to inflict ailments")){
            if(id=="ailment")return 1;
            if(id is "poison" or "bleed" or "ignite")return .90;
            if(!s.Contains("damaging")&&id is "shock" or "freeze")return .88;
            return 0;
        }
        if(HasAny("damage with hits against rare and unique enemies"))return atk||spell||id=="trigger"?.88:0;
        if(id=="trigger"&&HasAny("spell damage","spell critical","critical damage bonus","elemental damage","maximum mana"))return .87;
        if(id=="ignite"&&HasAny("increased fire damage","increased elemental damage"))return .89;
        if(id=="shock"&&HasAny("increased lightning damage","increased elemental damage"))return .89;
        if(id=="freeze"&&HasAny("increased cold damage","increased elemental damage"))return .89;
        if(id=="mana"&&HasAny("mana regeneration","maximum mana"))return .92;
        if(id=="rare"&&!i.Jewel&&HasAny("to maximum life","movement speed","to all elemental resistances"))return .68;
        if(id is "rage" or "impale" or "stun" or "break"&&HasAny("increased physical damage","increased attack damage","increased attack speed"))return .84;
        if(s.Contains(" to level of ")){
            if(s.Contains("projectile"))return id is "bow" or "xbow"?1:0;
            if(s.Contains("spell"))return spell?1:0;
            if(s.Contains("melee"))return id is "spear" or "sword" or "mace" or "melee" or "staff" or "dagger"?1:0;
            if(HasAny("fire","cold","lightning","chaos"))return spell&&p.Element!=null&&s.Contains(p.Element)?1:0;
            return id=="spirit"?1:(spell||atk?.85:0);
        }
        if(s.Contains("spell")||s.Contains("cast speed")||s.Contains("arcane surge")){
            if(!spell||s.Contains("when you cast")||s.Contains("triggered"))return 0;
            if(elem||s.Contains("chaos damage"))return p.Element!=null&&s.Contains(p.Element)?1:0;
            return 1;
        }

        if(s.Contains("projectile")||s.Contains("pierce")||s.Contains("forking"))return id is "bow" or "xbow"?1:0;
        if(HasAny("spell critical","critical")&&!HasAny("against you","taken","ailment")){
            if(s.Contains("for attacks")||s.Contains("for attack"))return atk?.88:0;
            return id is "poison" or "bleed"?0:atk||spell?.88:0;
        }
        if(s.Contains("block chance")||s.Contains("deflect"))return id=="block"?1:0;
        if(s.Contains("penetrat")||s.Contains("exposure")){
            if(spell&&p.Element!=null&&s.Contains(p.Element))return .98;
            return atk&&preferred!=null?.6:0;
        }
        if(HasAny("resistance")&&!HasAny("enemy","penetrat","per ","against ")){
            if(def)return id=="def"?.97:.84;
            return !i.Jewel&&id is not ("attributes" or "charm" or "flask" or "spirit")?.61:0;
        }
        if(s.Contains("attack speed")||s.Contains("damage with attacks")||s.Contains("attack damage")||s.Contains("damage to attacks")){
            return id=="attack"?1:atk?.92:0;
        }
        if(s.Contains("accuracy rating"))return atk?.67:0;
        if(s.Contains("physical damage")&&!HasAny("taken","thorns","leech","as extra","reduction")){
            return id=="attack"?1:atk?.96:0;
        }
        if(s.Contains("melee"))return id=="melee"?1:id is "mace" or "sword" or "staff" or "dagger" or "spear"?.88:0;
        if(HasAny("damage taken","thorns damage","reduced duration","on you","light radius","leech"))return 0;
        if(s.Contains("elemental damage")||elem||s.Contains("chaos damage")){
            if(s.StartsWith("adds ")&&i.BaseInfo?.Weapon==true&&preferred!="caster")return atk?1:0;
            // Generic increases also scale the same element added to attacks on jewellery.
            // A resistance or an unrelated flat element alone is not an attack anchor.
            if(id=="attack"&&i.Kind is "Ring" or "Amulet" or "Belt"&&s.StartsWith("#% increased ")&&
               new[]{"lightning","fire","cold","chaos"}.Any(e=>s=="#% increased "+e+" damage"&&
                   i.Explicits.Any(m=>m.Clear&&m.Lines.Any(t=>!t.OutOfRange&&t.Shape=="adds # to # "+e+" damage to attacks"))))
                return .98;
            if(spell&&p.Element!=null&&(s.Contains(p.Element)||s.Contains("elemental")&&p.Element!="chaos"))return .98;
            if(s.Contains("chaos damage"))return id=="poison"?.94:0;
            return id=="attack"&&!elem?.96:atk&&preferred!=null?.8:0;
        }
        if(s.Contains("maximum life")&&!s.Contains("regenerate")&&!s.Contains("leech"))return id=="def"?1:id=="block"?.9:!i.Jewel&&id is not ("es" or "attributes" or "flask" or "charm")?.63:0;
        if(s.Contains("energy shield")&&!s.Contains("evasion")&&!s.Contains("armour"))return id=="es"?1:spell?.63:0;
        if(HasAny("armour","evasion")&&!s.Contains("break"))return id=="def"?1: id=="block"?.8:id=="es"&&s.Contains("energy shield")?.9:0;
        if(s.Contains("movement speed")&&!s.Contains("penalty"))return def?.92:!i.Jewel&&id!="attributes"?.62:0;
        if(s.Contains("increased spirit"))return id is "minion" or "spirit"?.95:0;
        if(s.Contains("to spirit"))return id=="spirit"?1:id is "minion" or "caster"?.86:def?.7:0;
        if(HasAny("to strength","to intelligence","to dexterity","to all attributes"))return id=="attributes"?1:0;
        if(HasAny("mana regeneration","maximum mana"))return spell?.6:0;

        return 0;
    }
}
