namespace Facet;
internal sealed class Parser(Catalogue c)
{
    static readonly Regex Delimiter=Rx(@"(?m)^[ \t]*-{5,}[ \t]*$");
    static readonly Regex Rarity=Rx(@"^(?:Rarity|Редкость):\s*(.+)$");
    static readonly Regex ClassLabel=Rx(@"^(?:Item Class|Класс предмета):\s*(.+)$");
    static readonly Regex Damage=Rx(@"(\d+(?:\.\d+)?)\s*-\s*(\d+(?:\.\d+)?)");
    static readonly Regex Flag=Rx(@"^(?:Unidentified|Неопознано)(?: \((?:Tier|Ранг) (\d+)\))?$",RegexOptions.IgnoreCase);
    static readonly Regex Header=Rx(@"^\{ (.+?) \}$");
    static readonly Regex Tier=Rx(@"\((?:Tier|Уровень):\s*(\d+)\)");
    static readonly Regex Rank=Rx(@"\((?:Rank|Ранг):\s*(\d+)\)");
    static readonly Regex Quotation=Rx("[\"«]([^\"»]+)[\"»]");
    static readonly Regex Ignore=Rx(@"^(?:Place into |Place in |Place this item |Can only be equipped|Used automatically when|Right click|Shift click|Click to |Travel to |Right-click|Can be inserted|Limited to:|Sockets? into|Поместите|ПКМ |Нажмите |Вставьте |Используйте |Помещается|Вставляется|Ограничение:|Правый щелчок|Stack Size:|Note:|Requirements:|Radius:|Item Level:|Requires:|Corrupted$|Mirrored$|Fractured Item$|Sanctified$|Unmodifiable$|Doubly Corrupted$|Twice Corrupted$|Double Corrupted$|Неопознано|Unidentified|You cannot use this item|Вы не можете использовать|Cannot use this item)");
    public static bool LooksLike(string? raw)
    {
        if(raw==null||raw.Length>24000||raw.Length<14||raw.Contains('\0'))return false;
        string s=raw.TrimStart('\ufeff',' ','\r','\n','\t');
        return s.StartsWith("Item Class:")||s.StartsWith("Класс предмета:")||s.StartsWith("Rarity:")||s.StartsWith("Редкость:");
    }
    static string[] Lines(string s)=>s.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Select(Clean).Where(x=>x!="").ToArray();
    string Translate(string line)
    {
        if(line=="Дважды осквернено")return "Doubly Corrupted";
        foreach(var (ru,en) in c.Translations){
            if(line==ru)return en;
            if(ru.EndsWith(':')&&line.StartsWith(ru,StringComparison.Ordinal))return en+line[ru.Length..];
        }
        return line;
    }
    public Item Parse(string input)
    {
        if(!LooksLike(input))throw new FormatException("Hover a PoE 2 item and use Ctrl + C or Ctrl + Alt + C. Paste one item at a time.");
        string raw=input.Trim().TrimStart('\ufeff').Replace("\r\n","\n").Replace('\r','\n').Trim();
        if(raw.Count(ch=>ch=='\n')>200||raw.Split('\n').Any(x=>x.Length>1200))throw new FormatException("The copied text is too long to be one item.");
        var blocks=Delimiter.Split(raw).Select(Lines).Where(x=>x.Length>0).ToArray();
        if(blocks.Length>1&&blocks[0].Any(x=>x.StartsWith("You cannot use this item")||x.StartsWith("Вы не можете использовать"))){
            var header=blocks[0].Where(x=>ClassLabel.IsMatch(x)||Rarity.IsMatch(x));
            blocks=[header.Concat(blocks[1]).ToArray(),..blocks.Skip(2)];
        }
        if(blocks.Length<2||blocks.SelectMany(x=>x).Count(s=>Rarity.IsMatch(s))!=1)throw new FormatException("Copy one complete item, including the rarity and modifiers.");
        var it=new Item{Original=raw,Russian=raw.StartsWith("Класс")||raw.StartsWith("Редкость")};
        var head=blocks[0];
        it.Class=ClassLabel.Match(head[0]).Groups[1].Value;
        int idx=Array.FindIndex(head,Rarity.IsMatch);
        if(idx<0||idx>1||head.Length<=idx+1||head.Length>idx+3)throw new FormatException("The item header is incomplete.");
        var rarity=Rarity.Match(head[idx]).Groups[1].Value;
        it.Rarity=c.Headers.GetValueOrDefault(rarity,rarity);
        if(it.Rarity is not ("Rare" or "Magic" or "Normal" or "Unique" or "Currency" or "Gem" or "Quest" or "Divination Card"))
            throw new FormatException("Unsupported rarity. Use an English or Russian item copy.");
        it.RawBase=head[^1];it.Name=idx+2<head.Length?head[idx+1]:"";
        if(it.Name!=""&&it.Unique)it.Name=c.Alias.GetValueOrDefault(it.Name,it.Name);
        it.Base=c.BaseOf(it.RawBase,it.Rarity is "Magic" or "Normal")??c.Alias.GetValueOrDefault(it.RawBase,it.RawBase);
        it.BaseInfo=c.GetBase(it.Base);
        it.SpecialBase=it.Base.StartsWith("Runemastered ")||it.Base.StartsWith("Runeforged ")||it.BaseInfo?.Tags.Contains("runeforged")==true;
        if(it.SpecialBase)it.Warn("Transformed base. Verify the exact version and socket rules.");
        it.UniqueInfo=it.Unique?c.Uniques.GetValueOrDefault(it.Name+"|"+it.Base):null;
        it.Family=c.Runes.ContainsKey(it.Base)&&!it.Unique?"Augment":it.Unique?"Unique":it.Jewel?"Jewel":it.Rarity=="Normal"?"Base":it.Rarity;
        if(it.Rarity=="Gem"&&c.Lineage.Contains(it.Base))it.Family="Currency";
        var parts=blocks.Skip(1).Select(a=>it.Russian?a.Select(Translate).ToArray():a).ToArray();
        double phys=0,ele=0,chaos=0,elementLines=0;
        var propBlocks=new HashSet<int>();
        for(int i=0;i<parts.Length;i++){
            foreach(var l in parts[i]){
                string v=l[(l.IndexOf(':')+1)..].Trim();
                double Average()=>Damage.Matches(Numeric(v)).Sum(m=>(N(m.Groups[1].Value)+N(m.Groups[2].Value))*.5);
                double FirstFloat()=>N(Number.Match(Numeric(v)).Value);
                if(Flag.Match(l) is {Success:true} flag){it.Unidentified=true;it.UnidTier=Int(flag.Groups[1].Value);continue;}
                if(!it.Gear&&!l.StartsWith("Stack Size:")&&!l.StartsWith("Note:"))continue;
                switch(l.Split(':')[0]){
                    case "Item Level":it.Level=First(v);break;
                    case "Requires":case "Requires Level":case "Requirements":
                        it.Requires=First(Regex.Match(v,@"(?:Level|Уровень|Уровень героя)\s*:?\s*(\d+)",RegexOptions.IgnoreCase).Groups[1].Value);break;
                    case "Level" when it.Gear:it.Requires=First(v);break;
                    case "Quality":it.Quality=First(v);break;
                    case "Sockets":it.Sockets=v.Split(' ',StringSplitOptions.RemoveEmptyEntries).Count(s=>s.Length==1&&char.IsLetter(s[0]));break;
                    case "Charm Slots":it.CharmSlots=First(v);break;
                    case "Stack Size":it.Stack=First(v);it.MaximumStack=First(v.Split('/').Last());break;
                    case "Armour":it.Armour=First(v);break;
                    case "Evasion Rating":it.Evasion=First(v);break;
                    case "Energy Shield":it.Es=First(v);break;
                    case "Runic Ward":it.Ward=First(v);break;
                    case "Physical Damage":phys=Average();break;
                    case "Elemental Damage":ele=Average();break;
                    case "Fire Damage":case "Cold Damage":case "Lightning Damage":elementLines+=Average();break;
                    case "Chaos Damage":chaos=Average();break;
                    case "Attacks per Second":it.Aps=FirstFloat();break;
                    case "Critical Hit Chance":it.Crit=FirstFloat();break;
                    case "Radius":it.Radius=v;break;
                    case "Note":it.Note=v;continue;
                    case "Corrupted":case "Twice Corrupted":case "Doubly Corrupted":case "Double Corrupted":it.Corrupted=true;continue;
                    case "Mirrored":it.Mirrored=true;continue;
                    case "Sanctified":it.Sanctified=true;continue;
                    case "Fractured Item":it.Fractured=true;continue;
                    case "Unmodifiable":it.Unmodifiable=true;continue;
                    default:
                        if(l.StartsWith("Quality (")||l.StartsWith("Качество (")){it.Quality=First(v);it.Augmented=true;break;}
                        if(l is "Split" or "Birthed" or "Synthesised Item" or "Duplicated"){
                            it.SpecialBase=true;it.Warn("Special item state. Check its crafting restrictions.",true);
                        }
                        continue;
                }
                propBlocks.Add(i);
            }
        }
        it.Pdps=phys*it.Aps;it.Edps=(ele>0?ele:elementLines)*it.Aps;it.ChaosDps=chaos*it.Aps;
        if(it.Stack<=0||it.MaximumStack<it.Stack||it.Stack>1000000||it.Level>100||it.Quality>200)throw new FormatException("Invalid item level, quality or stack size.");
        if(it.Family=="Augment"){
            it.Socketable=c.AugmentDetails.GetValueOrDefault(it.Base);
            it.Requires=it.Socketable?.Required??0;
            it.Effects.AddRange(c.Runes[it.Base]);
            if(it.Effects.Count==0)it.Warn("This socketable has no confirmed slot effects.");
            return it;
        }
        if(it.Rarity=="Gem"&&c.OrdinarySupports.Contains(it.Base)){it.Family="Support";return it;}
        if(!it.Gear){if(it.Family!="Currency")it.Warn("This item type is outside the equipment catalogue.",true);return it;}
        if(it.BaseInfo?.ExceptionalOnly==true&&!it.Unique)it.Warn("This base has no confirmed ordinary pool in the current data.",true);
        if(it.BaseInfo?.RingPool==true)it.Warn("Grasping Mail can also roll ring modifiers. Verify the base before crafting.");
        if(it.BaseInfo==null)it.Warn("Base unrecognised. The modifier pool and available slots cannot be verified.",true);
        if(it.Level==0&&!it.Unique)it.Warn("Item level is missing. Copy the full item.",true);
        if(it.Unidentified)it.Warn("Hidden modifiers cannot be appraised. Identify first.",true);
        if(it.Locked)it.Warn("Restricted item. Ordinary crafting suggestions are disabled.");
        if(it.Unique&&it.UniqueInfo==null&&!it.Unidentified)it.Warn("Check the unique name and base. This combination is absent from the local data.",true);
        if(c.Reference.Prepare(it,parts,c))return it;
        int levelBlock=Array.FindIndex(parts,a=>a.Any(l=>l.StartsWith("Item Level:")));
        bool afterUnique=false;
        for(int i=0;i<parts.Length;i++){
            var block=parts[i];bool hasHeader=block.Any(l=>Header.IsMatch(l));
            if(!hasHeader&&(propBlocks.Contains(i)||i<levelBlock||Ignore.IsMatch(block[0])))continue;
            if(!hasHeader&&block[0].StartsWith("Grants Skill:")){it.Effects.AddRange(block);continue;}
            if(it.Unique&&!hasHeader&&afterUnique&&!block.Any(l=>l.EndsWith("(rune)")))continue;
            if(it.Unique&&!hasHeader&&!block.Any(l=>l.Contains('%')||l.Any(char.IsDigit)||l.EndsWith("(implicit)"))&&block.Length>1)continue;
            Affix? current=null;
            foreach(string l in block){
                var match=Header.Match(l);
                if(match.Success){
                    it.Advanced=true;
                    current=ReadHeader(match.Groups[1].Value);
                    it.Mods.Add(current);
                    if(current.Source=="unique")afterUnique=true;
                    continue;
                }
                if(Ignore.IsMatch(l)||l.StartsWith('(')&&l.EndsWith(')'))continue;
                var line=new StatLine(it.Kind=="Relic"?ReferenceBook.RelicLine(l):l,c,it.Russian);
                if(it.Kind=="Belt"&&line.Shape=="has # charm slot"&&line.Values.Length==1)it.CharmSlots=(int)line.Values[0].Value;
                Affix mod=current??new Affix{Source=it.Unique?"unique":it.Rarity=="Normal"?"implicit":"explicit"};
                if(line.Tag is "rune" or "implicit" or "enchant" or "corrupted" or "fractured" or "crafted" or "desecrated")mod.Source=line.Tag;
                if(current==null)it.Mods.Add(mod);
                if(mod.Source=="unique")afterUnique=true;
                mod.Lines.Add(line);
                if(mod.Source=="fractured")it.Fractured=true;
            }
        }
        if(it.Rarity=="Normal"&&it.Mods.Any(x=>x.Source=="implicit"&&x.Header==""&&x.Lines.Any(l=>l.Tag!="implicit")))
            it.Warn("Unexpected text on an uncrafted item. Check the original.",true);
        if(it.Mods.Any(x=>x.Lines.Count==0)){
            it.Warn("A modifier header is missing its text.",true);it.Mods.RemoveAll(x=>x.Lines.Count==0);
        }
        if(it.Rarity=="Rare"&&it.Name==""&&!it.Unidentified)it.Warn("The rare name is missing. Check for an incomplete copy.",true);
        if(it.Gear&&it.Level>0&&it.BaseInfo!=null&&!it.Unique&&it.Level<it.BaseInfo.DropLevel)
            it.Warn("The item is below its usual base drop level. Verify the copied level and base.");
        if(it.Mods.Count>32)throw new FormatException("Too many lines for one equipment item.");
        if(it.Rarity is "Magic" or "Rare"&&!it.Unidentified&&!it.Explicits.Any())it.Warn("No explicit modifiers found. Check the copy.",true);
        if(it.Unique&&!it.Unidentified&&!it.Mods.Any(m=>m.Source=="unique"))it.Warn("Unique properties are incomplete.",true);
        if(it.Explicits.Any()&&!it.Advanced)it.Warn("Plain copy. Tiers marked * are inferred. Use Ctrl + Alt + C to separate hybrid modifiers.");
        if(it.Russian)it.Warn("Russian copy. The English catalogue checks translated lines where possible.");
        return it;
    }
    static Affix ReadHeader(string s)
    {
        string main=Quotation.Replace(s.Split('—')[0],"");
        string side=main.Has("prefix")||main.Has("префикс")?"Prefix":main.Has("suffix")||main.Has("суффикс")?"Suffix":"";
        var type=main.Has("unique")||main.Has("уникальн")?"unique":
          main.Has("corrupt")||main.Has("осквернен")||main.Has("осквернён")?"corrupted":
          main.Has("implicit")||main.Has("собствен")?"implicit":
          main.Has("rune modifier")||main.Has("руна")?"rune":
          main.Has("enhancement")||main.Has("enchant")||main.Has("улучшение")?"enchant":
          main.Has("fractured")||main.Has("расколот")?"fractured":
          main.Has("desecrated")||main.Has("очерн")?"desecrated":
          main.Has("crafted")||main.Has("ремеслен")?"crafted":"explicit";
        int t=Int(Tier.Match(main).Groups[1].Value);int rank=Int(Rank.Match(main).Groups[1].Value);
        return new Affix{Header=s,Source=type,Side=side,Name=Quotation.Match(s).Groups[1].Value,PrintedTier=t>0?t:null,Rank=rank>0?rank:null};
    }
}
