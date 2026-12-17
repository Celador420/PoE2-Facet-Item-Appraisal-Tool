namespace Facet;

internal sealed record JewelRow(string Id,string Part,string Text)
{
    internal Pattern Pattern=null!;
    internal string Scope=>Part is "Small" or "Notable"?Part:"";
    internal void Prepare(){
        var x=Clean(Text);
        if(Scope!="")x=x[(x.IndexOf("also grant",StringComparison.Ordinal)+"also grant".Length)..].TrimStart(' ',':');
        Pattern=new Pattern(x);
    }
    internal bool Fits(StatLine l)=>l.RadiusGroup==Scope&&Pattern.Fits(l,wholeSteps:ReferenceBook.IntegerSteps.Contains(Id));
}
internal sealed class JewelDefinition
{
    public string Kind{get;set;}="";
    public string Base{get;set;}="";
    public string Why{get;set;}="";
    public string Goal{get;set;}="";
    public string Trap{get;set;}="";
    public string Source{get;set;}="";
    public int[] Seed{get;set;}=[];
    public string[] Names{get;set;}=[];
    public string[] Rings{get;set;}=[];
    public JewelRow[] Rows{get;set;}=[];
    internal void Prepare(){foreach(var r in Rows)r.Prepare();}
}
internal sealed record JewelKey(string Label,string Display,string Hint,Affix Affix,string Identity,string OptionId="",double? Exact=null);
internal sealed class JewelReport(JewelDefinition def)
{
    internal readonly JewelDefinition Definition=def;
    internal readonly List<JewelKey> Keys=[];
    internal readonly List<string> Unknown=[];
    internal bool Review;
    internal string KeyText=>string.Join("  ·  ",Keys.Select(k=>k.Display));
    internal string Kind=>Definition.Kind;
    internal bool CanFilter=>!Review&&Keys.Count>0&&Keys.All(k=>k.OptionId!="")&&Keys.DistinctBy(k=>k.OptionId).Count()==Keys.Count;
    internal string Topic=>Kind switch{
        "prism"=>"Skill levels","radius"=>"Tree radius","notables"=>"Notables","timeless"=>"Tree seed",
        "heart"=>"Revealed mods","dark"=>"Radius bonuses","voices"=>"Sockets","flesh"=>"Trade-off",
        "adorn"=>"Magic jewels","ring"=>"Tree ring","affinity"=>"Affinities",_=>"Variant"
    };
    internal static string Short(string text,int limit)=>text.Length<=limit?text:text[..(limit-1)].TrimEnd()+"…";
    internal string Summary=>Keys.Count==0?"No verified variant. Check the original text.":Short(KeyText,154);
    internal string Compare=>Kind switch{
        "prism"=>"Compare the exact skill and level","radius"=>"Match the centre and radius","notables"=>"Compare these passives together",
        "timeless"=>"Match the name, seed and socket","dark"=>"Match both passive bonuses","heart"=>"Match the revealed effects",
        "flesh"=>"Match the keystone and penalty","adorn"=>"Check jewel effect","ring"=>"Match ring size and penalty",
        "voices"=>"Match the socket count","affinity"=>"Check equipped tags",_=>"Compare exact variant"
    };
    internal void Apply(Result a){
        var it=a.Item;
        var rolls=Keys.SelectMany(k=>k.Affix.Quality).ToArray();
        a.Maxed=rolls.Count(q=>q>=.9999);
        a.Quality=Review?"Check copy":rolls.Length>0?
            a.Maxed==rolls.Length?"Max roll":rolls.Average()>=.75?"High roll":rolls.Average()>=.4?"Mid range":"Low roll":
            Kind=="timeless"?"Exact seed":Kind=="prism"&&Keys.Count==1?Keys[0].Exact==1?"+1 level":$"+{Keys[0].Exact} levels":Kind=="voices"&&Keys.Count==1?$"{Keys[0].Affix.Lines[0].Display.Split(' ').ElementAtOrDefault(1)} sockets":"By variant";
        a.RollHint=Review?"Check details":Kind=="timeless"?"No quality rank":Kind=="prism"?"Match the skill":
            Kind is "flesh" or "ring"?"Less loss is better":rolls.Length>0?$"{a.Maxed}/{rolls.Length} best rolls":"No numeric grade";
        a.Synergy=Topic;
        a.SynergyHint=Kind switch{
            "radius" or "ring" or "timeless" or "dark"=>"Socket dependent","adorn"=>"Corrupted magic",
            "affinity"=>"Gear dependent","prism"=>"Skill specific","notables"=>"Build dependent",
            "voices"=>"Match the count","flesh"=>"Check the cost",_=>"Build dependent"
        };
        a.Set(Review?Verdict.Review:Verdict.Investigate,Review?"Check jewel variant":Compare,Summary);
        a.Notes.Add(Definition.Why);
        a.Method=Definition.Goal;
        if(!string.IsNullOrEmpty(Definition.Trap))a.Notes.Add(Definition.Trap.Replace("The preview copies","Facet copies"));
        if(canGiveExample())a.Notes.Add("The extra hit damage and attack speed can work together. Compare both effects on an attack build.");
        bool canGiveExample()=>Kind=="heart"&&!Review&&Keys.Any(x=>x.Display.Has("of Damage as Extra"))&&Keys.Any(x=>x.Display.Has("increased Attack Speed")&&!x.Display.Has("Minions"));
    }
}

internal sealed partial class ReferenceBook
{
    static readonly Regex Meta=Rx(@"^(?:Item Level:|Limited to:|Radius:|Note:|Corrupted$|Mirrored$|Quality:|Requirements:|Requires:|Requires Level:|Level:|Place into |Place in |Right click |Right-click |Historic$|Unidentified|Only one |Desecration makes this item unstable|Sanctified$|Unmodifiable$|Double Corrupted$|Twice Corrupted$|Doubly Corrupted$|You cannot use this item)",RegexOptions.IgnoreCase);
    static readonly Regex SkillValue=Rx(@"^\+(\d+) to Level of all (.{1,120}) Skills$",RegexOptions.IgnoreCase);
    static readonly Regex Centre=Rx(@"^Passives in Radius of (.{1,120}?) can be Allocated without being connected to your tree$",RegexOptions.IgnoreCase);
    static readonly Regex Allocated=Rx(@"^Allocates (.{1,120})$",RegexOptions.IgnoreCase);
    static readonly Regex AuraGrade=Rx(@"^Grants (Lesser|Moderate|Greater) (.{1,66}?) Affinity$",RegexOptions.IgnoreCase);
    static readonly Regex Abyssal=Rx(@"^Glorifying the defilement of (\d+) souls in tribute to (.{1,60})$",RegexOptions.IgnoreCase);
    static readonly Regex Kalguur=Rx(@"^Remembrancing (\d+) songworthy deeds by the line of (.{1,60})$",RegexOptions.IgnoreCase);
    static readonly Regex RingLoss=Rx(@"^-\d+% to all Elemental Resistances$",RegexOptions.IgnoreCase);
    static readonly Regex PassiveHeader=Rx(@"^(Small|Notable) Passive Skills in Radius also grant:?\s*",RegexOptions.IgnoreCase);
    static readonly Regex KeyHeader=Rx(@"^(?:Allocates |Grants |Keystone: )",RegexOptions.IgnoreCase);
    static readonly Regex LeadingTag=Rx(@"^\{(.+)\}$");
    static readonly Pattern RingRange=new("-(20-5)% to all Elemental Resistances");
    static readonly Pattern AdornFirst=new("(13-127)% increased Effect of Jewel Socket Passive Skills");

    static IEnumerable<(string source,string line)> JewelLines(Item it,string[][] parts){
        foreach(var part in parts){
            // Ignore only a complete, verified lore paragraph for this particular jewel.
            if(ReferenceBook.LoreFingerprints.TryGetValue(it.Name,out var expected)&&
               Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join(" ",part))))==expected)continue;
            string src="unique";
            for(int n=0;n<part.Length;n++){
                var line=part[n];var header=LeadingTag.Match(line);
                if(header.Success){
                    it.Advanced=true;
                    src=line.Has("implicit")?"implicit":line.Has("corrupt")?"corrupted":line.Has("enchant")?"enchant":"unique";
                    continue;
                }
                if(Meta.IsMatch(line)||line.StartsWith('(')&&line.EndsWith(')'))continue;
                // Keep scope. Wrapped effects may not be joined across an affix header or delimiter.
                if(n+1<part.Length){
                    var next=part[n+1];
                    if((line.EndsWith("can be Allocated",StringComparison.OrdinalIgnoreCase)&&next.StartsWith("without being connected",StringComparison.OrdinalIgnoreCase))||
                        (line.EndsWith("Socket Passive Skills",StringComparison.OrdinalIgnoreCase)&&next.StartsWith("containing Corrupted Magic Jewels",StringComparison.OrdinalIgnoreCase))||
                        (PassiveHeader.IsMatch(line)&&PassiveHeader.Replace(line,"")==""&&!next.StartsWith('{')&&!PassiveHeader.IsMatch(next)&&!Meta.IsMatch(next)))
                        line+=" "+part[++n];
                }
                line=PassiveHeader.Replace(line,m=>Inv.TextInfo.ToTitleCase(m.Groups[1].Value.ToLowerInvariant())+" Passive Skills in Radius also grant ");
                yield return (src,line);
            }
        }
    }

    JewelReport ReadJewel(Item it,JewelDefinition def,string[][] parts,Catalogue c){
        var report=new JewelReport(def);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int Count(string part)=>report.Keys.Count(k=>k.Label==part);
        void Warn(string message){report.Review=true;it.Warn(message,true);}
        if(it.Base!=def.Base||!it.Jewel||!MatchesClass(it.Class,"Jewel")||it.UniqueInfo==null){
            Warn("Jewel name, class and base do not agree. Verify the original copy.");return report;
        }
        if(it.SpecialBase||it.Augmented||it.Sanctified||it.Russian)
            Warn("The variant index expects unmodified English effect text. Check the original.");
        if(it.Uncertain)report.Review=true;
        foreach(var (src,raw) in JewelLines(it,parts)){
            var line=new StatLine(raw,c,it.Russian);
            var plain=line.Display;
            if(def.Kind=="timeless"&&plain.Is("Passives in radius are Conquered by the "+(def.Source.EndsWith("Kalguur",StringComparison.Ordinal)?"Kalguur":"Abyssals")))continue;
            if(def.Kind=="ring"&&plain.Is("Passives in Radius can be Allocated without being connected to your tree"))continue;
            var aff=new Affix{Source=src,Lines=[line]};
            if(line.Tag is "rune" or "implicit" or "corrupted" or "enchant")aff.Source=line.Tag;
            it.Mods.Add(aff);
            if(it.Mods.Count>36)throw new FormatException("Too many lines for one jewel.");
            void Unknown(string message){
                report.Unknown.Add(raw);aff.Unknown=true;aff.Issue=message;
                Warn("Some jewel text is unverified. Compare the original lines separately.");
            }
            void Put(string label,string text,string hint="",string? id=null,string option="",double? exact=null){
                string key=id??(label+" "+text);
                if(!seen.Add(key)){Unknown("Repeated jewel effect");return;}
                aff.Name=label;
                if(option==""&&id!=null&&Bindings.TryGetValue(id,out var binding)){
                    option=binding.Id;
                    if(exact==null&&!option.Contains('|')){
                        if(line.Values.Length==1)exact=binding.Factor*line.Values[0].Value;
                        else if(line.Values.Length>1)option="";
                    }
                }
                report.Keys.Add(new(label,text,hint,aff,key,option,exact));
            }
            void Indexed(ReferenceIndex index,string name,string label,int? lvl=null){
                var entries=index.Lookup.GetValueOrDefault(Clean(name));
                var text=lvl.HasValue?"+"+lvl+" "+name:name;
                if(entries==null||entries.Length!=1){
                    string info=entries==null?"Unrecognised name. Compare the original text.":"More than one trade entry shares this name.";
                    Warn(info);Put(label,text,info);return;
                }
                var e=entries[0];
                var hint=index==Options.Notables?string.Join(" · ",e.Effects??[]):
                    index==Options.Radius?"The centre identifies nearby passives. It does not allocate the keystone.":
                    e.ReleasedGem?"Matches a skill gem in this patch.":"Trade label only. Verify this skill in game.";
                if(index==Options.Skills&&!e.ReleasedGem)Warn(hint);
                // The PoE 2 stat option is part of the id. Never use an ambiguous name or a guessed number.
                string option=index.Stat+"|"+e.Option.ToString(Inv);
                Put(label,text,hint,option,option,lvl);
            }
            if(aff.Source!="unique"){Unknown("Additional effect · compare separately");continue;}
            if(line.OutOfRange){Unknown("Outside copied bounds");continue;}
            if(def.Kind=="prism"&&SkillValue.Match(plain) is {Success:true} skill){
                int plus=Int(skill.Groups[1].Value);
                if(plus is <1 or >3||line.Values.Length==0||line.Values[0].Range is {} r&&(r.Lo<1||r.Hi>3)){
                    Unknown("Check the skill bonus. Expected +1 through +3.");continue;
                }
                Indexed(Options.Skills,skill.Groups[2].Value,"Skill and level",plus);continue;
            }
            if(def.Kind=="notables"&&Allocated.Match(plain) is {Success:true} notable){
                Indexed(Options.Notables,notable.Groups[1].Value,"Notable");continue;
            }
            if(def.Kind=="radius"&&Centre.Match(plain) is {Success:true} radius){
                Indexed(Options.Radius,radius.Groups[1].Value,"Keystone centre");continue;
            }
            if(def.Kind=="flesh"){
                var name=KeyHeader.Replace(plain,"");
                if(Bindings.TryGetValue("advanced/"+name,out var known))
                    name=Options.Keystones.FirstOrDefault(k=>Bindings.TryGetValue("stone/"+k,out var entry)&&entry==known)??name;
                if(Options.Keystones.FirstOrDefault(k=>Clean(k).Is(name)) is string keystone){
                    Put("Keystone",keystone,"Verify the keystone's conditions on the target build.","stone/"+keystone);continue;
                }
            }
            if(def.Kind=="affinity"&&AuraGrade.Match(plain) is {Success:true} grade){
                Put("Affinity",grade.Groups[1].Value+" "+grade.Groups[2].Value,"Copied grade. Check matching equipped item tags.");
                report.Review=true;continue;
            }
            if(def.Kind=="timeless"&&(def.Source.EndsWith("Kalguur",StringComparison.Ordinal)?Kalguur:Abyssal).Match(plain) is {Success:true} seed){
                int n=Int(seed.Groups[1].Value);
                var whom=def.Names.FirstOrDefault(s=>s.Is(seed.Groups[2].Value));
                if(whom==null||n<def.Seed[0]||n>def.Seed[1]){Unknown("Unverified seed or name");continue;}
                line.Direction=0;
                // An advanced copy may include the seed limits. They never enter the roll score.
                Put("Name and seed",whom+" · seed "+n,"Use the same socket when comparing trees.","seed/"+whom,"",n);
                continue;
            }
            if(def.Kind=="ring"){
                if(def.Rings.Any(s=>Clean(s).Is(plain))){Put("Affected ring",plain["Only affects Passives in ".Length..],"","ring/"+plain);continue;}
                if(RingLoss.IsMatch(plain)&&RingRange.Fits(line,wholeSteps:true)){
                    SetBounds(line,RingRange,1);
                    Put("Penalty",plain,"A smaller resistance loss is better.","ring/loss");continue;
                }
            }
            if(def.Kind=="adorn"&&AdornFirst.Fits(line,wholeSteps:true)){
                SetBounds(line,AdornFirst,1);
                Put("Effect",plain,"Verify the continuation about corrupted magic jewels.");
                Warn("Copied only the first line. Check that the sockets contain corrupted magic jewels.");continue;
            }
            var matches=def.Rows.Where(row=>row.Fits(line)).ToArray();
            if(matches.Length==1){
                var row=matches[0];
                int direction=row.Part switch{
                    "Penalty"=>-1,"Sockets"=>0,
                    _ when plain.Has("Costs Converted")||plain.Has("Mana before Life")||plain.Has("Skill Effect Duration")=>0,
                    _=>1
                };
                SetBounds(line,row.Pattern,direction);
                string text=row.Scope!=""?row.Scope+" · "+plain:row.Part=="Sockets"?plain.Replace("Allocates ",""):plain;
                string hint=row.Part=="Penalty"?"A smaller loss is better.":row.Part=="Sockets"?"Match this exact count.":
                    row.Scope!=""?"Only affects "+row.Scope.ToLowerInvariant()+" passives in radius.":"";
                Put(row.Part,text,hint,row.Id);continue;
            }
            Unknown(matches.Length>1?"Ambiguous effect":"Check line or roll range");
        }
        var keys=report.Keys;
        bool complete=def.Kind switch{
            "timeless" or "prism" or "radius" or "voices" or "adorn"=>keys.Count==1,
            "notables"=>keys.Count is 2 or 3,
            "flesh"=>Count("Keystone")==1&&Count("Penalty")>=1,
            "dark"=>keys.Count==2,
            "heart"=>keys.Count>=2,
            "ring"=>Count("Affected ring")==1&&Count("Penalty")==1,
            "affinity"=>keys.Count>0,
            _=>false
        };
        if(!complete)Warn("Missing or conflicting variant details. Copy all the jewel's effects.");
        return report;
    }
    static void SetBounds(StatLine line,Pattern p,int direction){
        line.Direction=direction;line.Template=p.Raw;
        for(int n=0;n<line.Values.Length;n++)if(p.Limits[n].Variable)line.Values[n]=line.Values[n] with{Range=p.Limits[n]};
    }
}
