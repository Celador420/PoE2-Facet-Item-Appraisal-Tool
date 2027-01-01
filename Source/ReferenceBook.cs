using System.Security.Cryptography;

namespace Facet;

// Plain data compiled into the same binary as Analyst. No working directory,
// browser, installed preview, game path or network connection is involved.
internal sealed record BaseReference(string Slot,int Pool,string Implicit,string? Size,string? Kind);
internal sealed record ReferenceMod(string Family,string Side,int Level,string Name,string Text,string[] Excludes)
{
    internal string Id="";
    internal string SideName=>Side=="prefix"?"Prefix":"Suffix";
    internal string Display=>Text.Replace("\n"," / ");
    internal ModDef Relic(){
        var lines=Text.Split('\n').Select(Clean).ToArray();
        return new(){Id=Id,Group=Family,Side=SideName,Kind="Relic",Level=Level,Name=Clean(Name),
            Lines=lines,Hashes=lines.Select(_=>"").ToArray(),Patterns=lines.Select(l=>new Pattern(l)).ToArray(),Exclusions=Excludes};
    }
}
internal sealed record ReferenceRule(string Title,string[] Slots,int[] Pools,string[][] Need,string Why,string Watch);
internal sealed record ReferenceOption(int Option,string[]? Effects,bool ReleasedGem);
internal sealed record ReferenceIndex(string Stat,Dictionary<string,ReferenceOption[]> Entries)
{
    internal Dictionary<string,ReferenceOption[]> Lookup=null!;
    internal void Prepare()=>Lookup=Entries.ToDictionary(x=>Clean(x.Key),x=>x.Value,StringComparer.OrdinalIgnoreCase);
}
internal sealed record ReferenceOptions(ReferenceIndex Notables,ReferenceIndex Radius,ReferenceIndex Skills,string[] Keystones);
internal sealed record ReferenceExample(string Label,string Group,string Text);
internal sealed record PoolLine(ReferenceMod Top,ReferenceMod? Here,ReferenceMod? Next,int Count,int Rank)
{
    internal string Group=>Top.Family;
    internal string Current=>Here==null?"Locked until iLvl "+Next!.Level:Here.Display;
    internal string Hint=>Next==null?"Highest ordinary range available":$"Next at iLvl {Next.Level} · {Next.Display}";
    internal string Compact=>Here==null?$"At iLvl {Next!.Level} · {Next.Display}":
        Next==null?$"{Here.Display} · highest ordinary range":$"{Here.Display} · next at iLvl {Next.Level} · {Next.Display}";
}

internal sealed partial class ReferenceBook
{
    sealed record Manifest(string Version,Dictionary<string,string> SourcePins,Dictionary<string,string> Catalogues);
    sealed record Tables(string Version,Dictionary<string,BaseReference> Bases,Dictionary<string,ReferenceMod> Mods,string[][] Pools);
    sealed record Patterns(ReferenceRule[] Rules);
    internal Dictionary<string,BaseReference> Bases=null!;
    internal Dictionary<string,ReferenceMod> Mods=null!;
    internal Dictionary<string,JewelDefinition> Jewels=null!;
    internal ReferenceOptions Options=null!;
    internal ReferenceExample[] Examples=[];
    internal ReferenceRule[] Rules=[];
    internal Dictionary<string,BaseInfo> Additions=new(StringComparer.Ordinal);
    internal Dictionary<int,ModPool> AddedPools=[];
    internal ReferenceMod[][][] Families=[];
    internal HashSet<string>[] Ids=[];
    internal int IndexSize=>Options.Notables.Entries.Count+Options.Radius.Entries.Count+Options.Skills.Entries.Count;
    internal const string Digest="5F419FB26081A298917BDBB58CA008EB5F047370DD2770944DC08B23EB77F862";
    static T Asset<T>(string name,string digest){
        using var s=typeof(ReferenceBook).Assembly.GetManifestResourceStream("Facet.Reference."+name)
            ??throw new InvalidDataException("This Facet build is missing "+name+".");
        if(!Convert.ToHexString(SHA256.HashData(s)).Is(digest))throw new InvalidDataException("Catalogue checksum mismatch for "+name+".");
        s.Position=0;
        return JsonSerializer.Deserialize<T>(s,Settings.Json)??throw new InvalidDataException("Empty "+name);
    }
    internal static ReferenceBook Load(Catalogue c,byte[] original){
        var manifest=Asset<Manifest>("manifest.json",Digest);
        if(c.Build!=manifest.Version||!Convert.ToHexString(SHA256.HashData(original)).Is(manifest.SourcePins["Data/catalogue.json"]))
            throw new InvalidDataException("The core catalogue does not match this Facet release. Restore its original Data folder.");
        T Read<T>(string file)=>Asset<T>(file,manifest.Catalogues[file]);
        var t=Read<Tables>("crafting.json");
        var book=new ReferenceBook{
            Bases=t.Bases,Mods=t.Mods,Rules=Read<Patterns>("patterns.json").Rules,
            Jewels=Read<Dictionary<string,JewelDefinition>>("variants.json"),
            Options=Read<ReferenceOptions>("options.json"), Examples=Read<ReferenceExample[]>("examples.json")
        };
        if(t.Version!=manifest.Version||t.Pools.Length!=98||t.Bases.Count!=1107||t.Mods.Count!=2061||
            book.Rules.Length!=23||book.Jewels.Count!=12||book.Examples.Length!=27)
            throw new InvalidDataException("Incomplete reference catalogue.");
        foreach(var (id,m) in t.Mods)m.Id=id;
        book.Families=t.Pools.Select(ids=>ids.Select(id=>t.Mods[id]).GroupBy(m=>(m.Family,m.Side))
            .Select(g=>g.OrderByDescending(m=>m.Level).ToArray()).ToArray()).ToArray();
        book.Ids=t.Pools.Select(ids=>ids.ToHashSet(StringComparer.Ordinal)).ToArray();
        foreach(var (key,b) in t.Bases){
            if(c.Bases.TryGetValue(key,out var existing)){
                if(existing.Type!=b.Slot)throw new InvalidDataException("Base mismatch for "+key);
                continue;
            }
            if(b.Slot is not ("Relic" or "Waystone" or "Tablet"))throw new InvalidDataException("No resolver for "+key);
            book.Additions.Add(key,new(){Type=b.Slot,Sub=b.Kind??"",Pool=~b.Pool,Implicit=b.Implicit});
            if(!book.AddedPools.ContainsKey(b.Pool))
                book.AddedPools.Add(b.Pool,new ModPool(b.Slot=="Relic"?t.Pools[b.Pool].Select(k=>t.Mods[k].Relic()).ToArray():[]));
        }
        foreach(var index in new[]{book.Options.Skills,book.Options.Notables,book.Options.Radius})index.Prepare();
        foreach(var detail in book.Jewels.Values)detail.Prepare();
        return book;
    }

    static readonly string[] Priority=(
        "SanctumRelicQuantity SanctumMovementSpeed SanctumMerchantExtraOptions SanctumMerchantReducedCosts "+
        "SanctumRevealExtraRoomEachFloor SanctumHonourResistance SanctumMaximumHonourResistance SanctumTrapDamage "+
        "SanctumMonstersReducedDamage SanctumAdditionalKeyChance SanctumMaximumHonour MovementVelocity "+
        "LocalPhysicalDamagePercent AdditionalArrowChanceCanExceed100% GlobalIncreaseProjectileSkillGemLevelWeapon "+
        "GlobalIncreaseChaosSpellSkillGemLevelWeapon GlobalIncreaseLightningSpellSkillGemLevelWeapon GlobalIncreaseSpellSkillGemLevelWeapon "+
        "GlobalIncreaseFireSpellSkillGemLevelWeapon GlobalIncreaseColdSpellSkillGemLevelWeapon GlobalIncreaseMinionSpellSkillGemLevelWeapon "+
        "LocalIncreasedSpiritPercent WandMoreSpellDamage GlobalIncreaseProjectileSkillGemLevel GlobalIncreaseSpellSkillGemLevel "+
        "GlobalIncreaseMinionSpellSkillGemLevel GlobalIncreaseMeleeSkillGemLevel BaseSpirit IncreasedLife LocalPhysicalDamage "+
        "LocalIncreasedAttackSpeed IncreasedAttackSpeed AttackDamage IncreasedCastSpeed DamageWithBowSkills ProjectileDamage "+
        "QuiverModifierEffect PhysicalDamage ColdDamage IncreasedChaosDamage MinionDamage MinionAttackSpeedAndCastSpeed "+
        "LocalPhysicalDamageReductionRatingPercent LocalPhysicalDamageReductionRating LocalEvasionRating LocalEnergyShield FocusMoreSpellDamage ChaosResistance").Split(' ');
    // Results describe an independent copy of the exact base. This deliberately
    // does not change a player's crafting eligibility, open sides or exclusions.
    internal PoolLine[] Thresholds(BaseReference b,int level,HashSet<string>? pin=null){
        if(level is <1 or >100)return [];
        return Families[b.Pool].Select(list=>{
            var top=list[0];int rank=Array.IndexOf(Priority,top.Family);
            int k=Array.FindIndex(list,m=>m.Level<=level);
            return new PoolLine(top,k<0?null:list[k],k==0?null:k<0?list[^1]:list[k-1],list.Length,
                pin?.Contains(top.Family)==true?-1:rank>=0?rank:999);
        }).OrderBy(x=>x.Rank).ThenBy(x=>x.Next?.Level??999).ThenByDescending(x=>x.Top.Level)
          .ThenBy(x=>x.Top.Text,StringComparer.Ordinal).ToArray();
    }

    static string KindKey(string s)=>s.ToLowerInvariant().Replace(" ","").Replace("-","").Replace("handed","hand");
    internal static bool MatchesClass(string cls,string kind){
        if(cls=="")return true;
        var k=KindKey(kind);var name=KindKey(cls);
        if(name==k||name==k+"s"||name==k+"es")return true;
        return k switch{
            "shield"=>name is "towershields" or "crestshields" or "bucklers" or "targes",
            "focus"=>name=="foci","staff"=>name=="staves","quarterstaff"=>name=="quarterstaves",
            "flask"=>name is "lifeflasks" or "manaflasks","relic"=>name is "sanctumrelics" or "trialrelics",
            "tablet"=>name is "precursortablet" or "precursortablets","waystone"=>name=="maps",
            _=>false
        };
    }
    // A true return means the copy was fully routed here. Otherwise keep
    // Facet's regular hybrid, implicit, special-source and rune resolution.
    internal bool Prepare(Item it,string[][] parts,Catalogue c){
        if(it.Unique){
            if(it.Unidentified||!Jewels.TryGetValue(it.Name,out var def))return false;
            it.Variant=ReadJewel(it,def,parts,c);
            return true;
        }
        if(!Bases.TryGetValue(it.Base,out var b))return false;
        if(!it.Russian&&!MatchesClass(it.Class,b.Slot)){
            it.Warn("Item class and base disagree. Check this copy before comparing.",true);
            return it.MapBase;
        }
        it.Reference=b;
        if(it.MapBase)it.Map=ReadMap(it,b,parts);
        if(it.Kind=="Relic"&&it.Rarity is not ("Magic" or "Normal"))
            it.Warn("This relic rarity is outside the checked magic pools.",true);
        return it.MapBase;
    }
    internal static string RelicLine(string s)=>s switch{
        "The Merchant has 1 additional Choice" or "The Merchant has 1 additional Choices"=>"The Merchant has an additional Choice",
        "1 additional Room is revealed on the Trial Map" or "1 additional Rooms are revealed on the Trial Map"=>"An additional Room is revealed on the Trial Map",
        _=>s
    };
    internal static bool MagicNameFits(Item it,ModDef m){
        var s=it.RawBase;int at=s.IndexOf(it.Base,StringComparison.Ordinal);
        return at>=0&&Clean(m.Side=="Prefix"?s[..at]:s[(at+it.Base.Length)..]).Is(m.Name);
    }
    internal static void ResolveRelic(StatLine l,ModDef def){
        // Each magnitude in these ordinary relic families is beneficial,
        // even on "reduced Merchant Prices" or "Monsters deal ... reduced".
        // The signed form in the trade form is handled separately by Trade.
        if(def.Group.StartsWith("Sanctum",StringComparison.Ordinal))l.Direction=1;
        if(Bindings.TryGetValue("relic/"+def.Group,out var rule)){
            l.TradeId=rule.Id;l.TradeSign=rule.Factor;
        }
    }
    internal static void CheckRelic(Item it){
        if(it.Rarity=="Magic"&&!it.Russian&&it.RawBase!=it.Base){
            var aff=it.Explicits.ToArray();
            string expected=string.Join(' ',new[]{aff.FirstOrDefault(x=>x.Side=="Prefix")?.Def?.Name,it.Base,
                aff.FirstOrDefault(x=>x.Side=="Suffix")?.Def?.Name}.Where(x=>!string.IsNullOrEmpty(x)));
            if(!it.RawBase.Is(expected))it.Warn("Relic name and copied affixes disagree. Copy the full item again.",true);
        }
        if(it.Explicits.Any(m=>m.Source!="explicit"||m.Header!=""&&m.Side==""))
            it.Warn("Nonstandard relic modifiers need a manual check.",true);
    }
}
