using FacetLink;
namespace Facet;

internal sealed record Roll(double Value,SpanValue? Range)
{
    public double? Goodness(int direction){
        if(Range is not { Variable:true } r || !r.Fits(Value)||direction==0)return null;
        return Clamp01((direction>0?Value-r.Lo:r.Hi-Value)/(r.Hi-r.Lo));
    }
}
internal sealed class StatLine
{
    static readonly Regex Trailing=Rx(@"\s*\((implicit|rune|enchant|desecrated|fractured|crafted|augmented|corrupted|собственное|зачарование|руна|расколотое|очернённое|ремесленное|усилено)\)\s*$",RegexOptions.IgnoreCase);
    public string Raw;
    public string Text;
    public string Shape;
    public string Tag="";
    public Roll[] Values;
    public int Direction;
    public List<Term> Terms;
    public string TradeId="";
    public int? TradeSign;
    public string Template="";
    public bool Conditional;
    public string RadiusGroup="";
    public List<Term> ScopeTerms=[];
    public string Shown=>RadiusGroup==""?Display:RadiusGroup+" passive · "+Display;
    public string Display=>Rolled.Replace(Text,"$1");
    public bool OutOfRange=>Values.Any(v=>v.Range is {} r&&!r.Fits(v.Value));
    public StatLine(string line,Catalogue cat,bool russian)
    {
        Raw=line;
        var marker=Trailing.Match(line);
        if(marker.Success){
            Tag=marker.Groups[1].Value.ToLowerInvariant() switch{
                "собственное"=>"implicit","руна"=>"rune","расколотое"=>"fractured","очернённое"=>"desecrated","ремесленное"=>"crafted","зачарование"=>"enchant",var v=>v };
            line=line[..marker.Index];
        }
        line=Numeric(Clean(line)).Replace(" — Unscalable Value","").Replace(" — Неизменяемое значение","");
        if(line.StartsWith("Small Passive Skills in Radius also grant ",StringComparison.OrdinalIgnoreCase)||
           line.StartsWith("Notable Passive Skills in Radius also grant ",StringComparison.OrdinalIgnoreCase)){
            RadiusGroup=line.StartsWith("Small",StringComparison.OrdinalIgnoreCase)?"Small":"Notable";
            ScopeTerms=cat.Terms.GetValueOrDefault(Key(Singular(line)))??[];
            Conditional=true;line=Regex.Replace(line,@"^.*?also grant:?\s+","",RegexOptions.IgnoreCase);
        }
        if(russian && line.Contains("в радиусе также дают")){Conditional=true; line=Regex.Replace(line,@"^.*?также дают:?\s+","");}
        var nums=Rolled.Matches(line);
        Values=nums.Select(m=>{
            double val=N(m.Groups[1].Value);
            if(!m.Groups[2].Success)return new Roll(val,null);
            double a=N(m.Groups[2].Value),b=N(m.Groups[3].Value);
            if(m.Groups[1].Value.StartsWith('-')&&a>=0&&b>=0){a=-a;b=-b;}
            return new Roll(val,new SpanValue(a,b,a!=b));
        }).ToArray();
        Text=line;
        Shape=Key(Singular(line));
        Terms=cat.Terms.GetValueOrDefault(Shape)??[];
        if(russian){
            var display=Terms.Select(t=>t.Display).Where(t=>t.Count(c=>c=='#')==Values.Length).Distinct().ToArray();
            if(display.Length==1){int i=0;Text=Regex.Replace(display[0],"#",_=>nums[i++].Value);Shape=Key(Singular(Text));}
        }
        Direction=Terms.Select(x=>x.Better).Distinct().Count()==1?Terms.First().Better:0;
        if(ScopeTerms.Count>0&&ScopeTerms.Select(t=>t.Better).Distinct().Count()==1&&ScopeTerms[0].Better!=0)Direction=ScopeTerms[0].Better;
        // Trade identifiers often describe "increased" while the copied stat says "reduced".
        // Rate the actual player-facing benefit separately from the sign in a trade request.
        Direction=Shape switch{
            "#% increased effect of jewel socket passive skills" or
            "#% reduced poison duration on you" or
            "#% reduced effect of curses on you" or
            "#% reduced slowing potency of debuffs on you if you've used a charm recently" or
            "equipment and skill gems have #% reduced attribute requirements" or
            "hits have #% reduced critical hit chance against you" or
            "hits against you have #% reduced critical hit chance while you are chilled" or
            "#% reduced additional life loss from corrupted blood" or
            "melee skills have #% reduced detonation time" or
            "consumes all charges when used to grant bloodwell for # seconds" or
            "gain # cold surges or # fire surges" or
            "gains # charges when you use a skill per #% of maximum life in that skill's upfront cost" or
            "#% chance to count as being boosted by chilled ground" or
            "#% chance to count as being boosted by ignited ground," or
            "#% chance to count as being boosted by shocked ground," or
            "#% chance when collecting an elemental infusion to gain an" => 1,
            "#% less life regeneration rate" or
            "skills have # seconds to cooldown" or
            "#% increased poison duration on you" or
            "#% increased effect of curses on you" or
            "hits have #% increased critical hit chance against you" or
            "you take #% of damage from blocked hits while blocking" or
            "gain # explosive rhythm every # time you use a grenade skill" or
            "gain a random charge on reaching maximum rage, no more than once every # seconds" => -1,
            // The buyer may want either end of these ranges. Show the numbers without a grade.
            "hits against you break armour equal to #% of physical damage" or
            "ice crystals have #% reduced maximum life per #% cold resistance you have" or
            "ice crystals have #% increased maximum life per #% cold resistance you have" or
            "#% of damage taken from hits bypasses energy shield if energy shield is below half" or
            "#% increased cost of skills for each # total mana spent recently" or
            "take #% of mana costs you pay for skills as physical damage" => 0,
            _=>Direction
        };
        int preference=FacetLink.Reduction.Preference(Shape);
        if(preference!=0)Direction=preference;
        if(Direction==0&&Regex.IsMatch(Shape,@"(?:resistance$|maximum (life|mana|energy shield)$|^adds # to # |increased (?:damage|attack speed|cast speed|critical|energy shield|armour|evasion)|to level of all|to (?:dexterity|intelligence|strength)$)"))Direction=1;
    }
}
internal sealed class Affix
{
    public string Header="",Side="",Name="",Source="explicit";
    public int? PrintedTier,Rank;
    public List<StatLine> Lines=new();
    public ModDef? Def;
    public int? Tier,TierCount,BestAllowed;
    public bool Special,Conflict,Inferred,Unknown;
    public string Issue="";
    public bool Legacy;
    public string Id=>Def?.Group??string.Join("|",Lines.Select(x=>x.Shape));
    public bool Explicit=>Source is "explicit" or "fractured" or "crafted" or "desecrated" or "genesis";
    public bool IsVariable=>Lines.Any(l=>l.Values.Any(v=>v.Range?.Variable==true));
    public double[] Quality=>Lines.SelectMany(l=>l.Values.Select(v=>v.Goodness(l.Direction))).OfType<double>().ToArray();
    public bool Perfect=>Within>=.9999&&Lines.All(l=>l.Values.All(r=>r.Range is not {Variable:true}||r.Goodness(l.Direction)>=.9999));
    public double? Within=>Quality.Length>0?Quality.Average():null;
    public int? EffectiveTier=>PrintedTier??Tier;
    public bool Clear=>!Conflict&&!Unknown&&Lines.Count>0;
    public string Label=>Join(Side==""?null:Side,Source=="explicit"?null:Inv.TextInfo.ToTitleCase(Source),Name);
    public string TLabel=>EffectiveTier is int t?"T"+t+(TierCount is >1&&TierCount>=t&&!Conflict?" / "+TierCount:"")+(Inferred?"*":""):Rank is int r?"Rank "+r:"";
    public double? Strength {
        get{
            if(!Clear)return null;
            if(EffectiveTier is int t && TierCount!=1) {
                double baseScore=TierCount is >1 ? Clamp01(1d-(t-1d)/(TierCount.Value-1)) : 1d/Max(1d,1d+.40*(t-1));
                return Within is double w?.84*baseScore+.16*w:baseScore;
            }
            return Within is double x?.25+.75*x:Def!=null?.65:null;
        }
    }
}
internal sealed class Item
{
    public string Original="",Class="",Rarity="",Name="",Base="",Family="",RawBase="",Note="",Radius="";
    public BaseInfo? BaseInfo;
    public UniqueInfo? UniqueInfo;
    public JewelReport? Variant;
    public BaseReference? Reference;
    internal MapCopy? Map;
    internal PoolLine[]? OrdinaryLevels;
    public bool MapBase=>Kind is "Tablet" or "Waystone";
    public AugmentInfo? Socketable;
    public int Level,Requires,Quality,Sockets,Stack=1,MaximumStack=1,UnidTier,CharmSlots;
    public int Armour,Evasion,Es,Ward;
    public double Pdps,Edps,Aps,Crit,ChaosDps;
    public bool IncompleteUnique;
    public bool Advanced,Russian,Unidentified,Corrupted,Mirrored,Sanctified,Unmodifiable,Fractured,Augmented,SpecialBase,Uncertain;
    public string Identity=>Name.Length>0?Name:Base;
    public string Kind=>BaseInfo?.Type??Class;
    public List<Affix> Mods=new();
    public List<string> Warnings=new();
    public List<string> Effects=new();
    public IEnumerable<Affix> Explicits=>Mods.Where(m=>m.Explicit);
    public bool Jewel=>Kind=="Jewel"||Class is "Jewels" or "Jewel" or "Самоцветы";
    public bool Unique=>Rarity=="Unique";
    public bool Gear=>Rarity is "Normal" or "Magic" or "Rare" or "Unique";
    public bool Locked=>Corrupted||Mirrored||Sanctified||Unmodifiable;
    internal bool Runeforged=>SpecialBase&&Base.StartsWith("Runeforged ",StringComparison.Ordinal)&&Ward>0&&BaseInfo!=null;
    public bool EligibleBase=>Rarity=="Normal"&&!Locked&&!Fractured&&!Unidentified&&!SpecialBase&&BaseInfo!=null;
    public bool Partial=>Uncertain||Mods.Any(m=>m.Explicit&&(!m.Clear||m.Side==""));
    public int Capacity=>MapBase?0:Rarity=="Magic"?1:Rarity!="Rare"||Kind=="Relic"?0:Jewel?2:3;
    // Some jewellery trades a prefix for suffixes, or simply loses a slot.
    // Never use the ordinary three-per-side limit to advertise a craft on it.
    internal bool CustomSlots=>BaseInfo?.Implicit.Contains("Modifier allowed",StringComparison.OrdinalIgnoreCase)==true||
        BaseInfo?.Implicit.Contains("Modifiers allowed",StringComparison.OrdinalIgnoreCase)==true||
        Mods.Any(m=>m.Source=="implicit"&&m.Lines.Any(l=>l.Shape.Contains("modifier allowed")||l.Shape.Contains("modifiers allowed")));
    public int? Open(string side)=>Capacity<1||BaseInfo==null||Unidentified||Locked||Partial||SpecialBase||CustomSlots||!Advanced&&Explicits.Any(m=>!m.Clear)||Kind is "Charm" or "Flask" or "Prospero's Coin" or "Transcendent Limb"?null:Max(0,Capacity-Explicits.Count(m=>m.Side==side));
    public void Warn(string message,bool uncertain=false){
        if(!Warnings.Contains(message))Warnings.Add(message);
        Uncertain|=uncertain;
    }
    public string Defences=>Join(Armour>0?$"{Armour:N0} Armour":null,Evasion>0?$"{Evasion:N0} Evasion":null,Es>0?$"{Es:N0} ES":null,Ward>0?$"{Ward:N0} Ward":null);
    public string Dps=>Join(Pdps>0?$"{Pdps:0.#} physical DPS":null,Edps>0?$"{Edps:0.#} ele DPS":null,ChaosDps>0?$"{ChaosDps:0.#} chaos DPS":null);
    public string Flags=>Join(Unidentified?"Unidentified":null,Corrupted?"Corrupted":null,Mirrored?"Mirrored":null,Sanctified?"Sanctified":null,Fractured?"Fractured":null,Unmodifiable?"Locked":null);
}
