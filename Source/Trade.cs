namespace Facet;
internal sealed record SearchStat(string Id,string Label,double? Min,double? Max,double Weight,Affix? From=null)
{
    internal string Threshold=>Min.HasValue&&Min==Max?"Exact "+F(Min.Value):Min.HasValue?"Min "+F(Min.Value):Max.HasValue?"Max "+F(Max.Value):"Has stat";
}
internal sealed record TradeLink(string Url,string Caption,List<SearchStat> Filters,List<string> Properties)
{
    internal List<FacetLink.GearMinimum> Totals {get;init;}=[];
    internal bool Includes(Affix m)=>Filters.Any(x=>x.From==m);
}
// Kept per item in memory. An empty set means an intentional search without affix filters.
internal sealed class SearchChoice
{
    internal HashSet<string>? Ids;
    internal bool Tight,OpenSlots;
    internal void Reset(){Ids=null;Tight=OpenSlots=false;}
    internal bool Changed=>Ids!=null||Tight||OpenSlots;
}
internal static class Trade
{
    static string Category(string kind)=>kind switch {
        "Bow"=>"weapon.bow","Crossbow"=>"weapon.crossbow","Quiver"=>"armour.quiver","Body Armour"=>"armour.chest",
        "Helmet"=>"armour.helmet","Gloves"=>"armour.gloves","Boots"=>"armour.boots","Shield"=>"armour.shield","Focus"=>"armour.focus",
        "Wand"=>"weapon.wand","Sceptre"=>"weapon.sceptre","Dagger"=>"weapon.dagger","Staff"=>"weapon.staff","Quarterstaff"=>"weapon.warstaff",
        "Spear"=>"weapon.spear","Talisman"=>"weapon.talisman","Trap"=>"weapon.trap","One Hand Sword"=>"weapon.onesword","Two Hand Sword"=>"weapon.twosword",
        "One Hand Mace"=>"weapon.onemace","Two Hand Mace"=>"weapon.twomace","Belt"=>"accessory.belt","Ring"=>"accessory.ring","Amulet"=>"accessory.amulet",_=>""
    };
    internal const string Prefix="https://www.pathofexile.com/trade2/search/poe2/Conquerors%20of%20Wraeclast?q=";
    public static TradeLink? Make(Result a,bool broad=false,bool similar=false,SearchChoice? choice=null)
    {
        var i=a.Item;
        if(!i.Gear&&i.Family!="Augment"||i.Family!="Augment"&&i.BaseInfo==null||i.Unique&&(i.UniqueInfo==null||i.Name==""))return null;
        if(i.MapBase)return null;
        var q=new Dictionary<string,object>{{"status",new{option="available"}},{"type",i.Base}};
        if(i.Unique)q["name"]=i.Name;
        var sections=new Dictionary<string,object>();
        var type=new Dictionary<string,object>();var misc=new Dictionary<string,object>();
        var gear=new Dictionary<string,object>();var props=new List<string>();var totals=new List<FacetLink.GearMinimum>();
        var category=Category(i.Kind);
        if(similar){
            if(broad||i.Rarity!="Rare"||category==""||i.Jewel||i.Unidentified||i.SpecialBase||i.Partial||i.Locked)return null;
            q.Remove("type");type["category"]=new{option=category};
        }
        void Threshold(string id,string label,double value){
            int cut=(int)Floor((similar?.83:.90)*value);
            if(cut>0){gear[id]=new{min=cut};props.Add(label+" ≥ "+cut);totals.Add(new(id,cut));}
        }
        if(!broad&&i.Rarity=="Rare"&&!i.Unidentified&&!i.SpecialBase){
            if(i.Pdps>=125&&i.Pdps>=.5*i.Edps)Threshold("pdps","Physical DPS",i.Pdps);
            if(i.Edps>=125&&i.Edps>=.5*i.Pdps)Threshold("edps","Elemental DPS",i.Edps);
            if(i.Armour>=500)Threshold("ar","Armour",i.Armour);
            if(i.Evasion>=500)Threshold("ev","Evasion",i.Evasion);
            if(i.Es>=140)Threshold("es","Energy shield",i.Es);
        }
        if(i.Gear){
            type["rarity"]=new{option=i.Rarity.ToLowerInvariant()};
            misc["corrupted"]=new{option=i.Corrupted?"true":"false"};
            if(i.Unidentified){
                misc["identified"]=new{option="false"};
                if(i.UnidTier>0)misc["unidentified_tier"]=new{min=i.UnidTier};
            }
            if(i.Sanctified){misc.Remove("corrupted");misc["sanctified"]=new{option="true"};}
            if(i.Mirrored)misc["mirrored"]=new{option="true"};
            // A selected fractured modifier already carries its origin. Avoid
            // requiring a fracture just to browse the same usable base.
            if(i.Rarity=="Normal"&&i.Level>0)type["ilvl"]=new{min=i.Level};
            if(i.Quality>20)type["quality"]=new{min=i.Quality};
            if(i.BaseInfo!=null&&i.Sockets>i.BaseInfo.NormalSockets)gear["rune_sockets"]=new{min=i.Sockets};
        }
        if(type.Count>0)sections["type_filters"]=new{filters=type};
        if(misc.Count>0)sections["misc_filters"]=new{filters=misc};
        if(gear.Count>0)sections["equipment_filters"]=new{filters=gear};
        if(sections.Count>0)q["filters"]=sections;
        var stats=new List<SearchStat>();
        if(!broad){
            var options=Choices(a,choice?.Tight==true,similar);
            stats=choice?.Ids is {} chosen&&!similar
                ?options.Where(s=>chosen.Contains(s.Id)).ToList()
                :Useful(a,options,similar,gear);
            if(choice?.OpenSlots==true&&!similar&&i.Rarity=="Rare")
                foreach(string side in new[]{"Prefix","Suffix"})if(i.Open(side) is int left&&left>0)
                    stats.Add(new("pseudo.pseudo_number_of_empty_"+side.ToLowerInvariant()+"_mods","Empty "+side.ToLowerInvariant()+" slots",left,null,0));
        }
        if(similar&&stats.Count==0&&props.Count==0)return null;
        if(stats.Count>0){
            var filters=new List<object>();
            foreach(var s in stats){
                var value=new Dictionary<string,double>();
                if(s.Min!=null)value["min"]=s.Min.Value;
                if(s.Max!=null)value["max"]=s.Max.Value;
                filters.Add(new{id=s.Id,value,disabled=false});
            }
            q["stats"]=new[]{new{type="and",filters}};
        }
        sections["trade_filters"]=new{filters=new{collapse=new{option="true"}}};
        q["filters"]=sections;
        var body=new{query=q,sort=new{price="asc"}};
        return new(Prefix+Uri.EscapeDataString(JsonSerializer.Serialize(body)),
            i.Variant!=null?stats.Count>0?"Compare variant":"Browse by name":similar?"Similar gear":props.Count>0?"Compare gear":stats.Count>0?$"Compare · {stats.Count} stat{(stats.Count==1?"":"s")}":i.Unique?"Compare unique":i.Family=="Augment"?"View listings":"Compare base",stats,props){Totals=totals};
    }

    internal static List<SearchStat> Choices(Result a,bool tight=false,bool similar=false)
    {
        var i=a.Item;
        var stats=new List<SearchStat>();
        if(i.Variant is {} jewel){
            if(jewel.CanFilter&&!i.Partial&&!i.Unidentified&&!i.SpecialBase)
                foreach(var k in jewel.Keys)stats.Add(new(k.OptionId,k.Display,k.Exact,k.Exact,1,k.Affix));
            return stats;
        }
        if(i.Kind=="Relic"&&(i.Partial||i.Rarity!="Magic"))return stats;
        if(!i.Unidentified&&!i.SpecialBase&&!i.Augmented){
            foreach(var mod in i.Mods.Where(x=>x.Clear&&(x.Explicit||x.Source=="unique"||i.Rarity=="Normal"&&x.Source=="implicit"&&x.Within>=.8))){
                if(i.Unique&&mod.Issue!="")continue;
                var possible=mod.Lines.Where(l=>Regex.IsMatch(l.TradeId,i.Kind=="Relic"?@"^sanctum\.stat_\d+$":@"^(?:explicit|fractured|desecrated|crafted|implicit)\.stat_\d+$")&&(!l.Conditional||l.RadiusGroup!=""&&i.BaseInfo?.Sub=="Radius"&&!i.Partial)&&!l.OutOfRange).ToArray();
                var line=possible.OrderByDescending(x=>x.Values.Length==1&&x.Direction!=0).FirstOrDefault();
                if(line==null||i.Unique&&!line.Values.Any(v=>v.Range?.Variable==true))continue;
                double? min=null,max=null;
                if(line.Values.Length==1&&line.Direction!=0){
                    var val=line.Values[0];
                    var term=(line.Conditional?line.ScopeTerms:line.Terms).FirstOrDefault(t=>t.Trade.Values.Any(ids=>ids.Contains(line.TradeId)));
                    double sign=FacetLink.Reduction.Sign(line.Shape,line.TradeId,line.TradeSign??(term?.Negate==true?-1:1));
                    if(sign==0)continue;
                    double v=val.Value*sign;
                    int dir=line.Direction*(int)sign;
                    double slack=!tight&&val.Range is {} r? (r.Hi-r.Lo)*(similar?.80:i.Jewel?.25:i.Unique?.12:.35):0;
                    double unit=v%1==0?1:.01;
                    double cut=Floor(slack/unit)*unit;
                    if(FacetLink.Reduction.Is(line.Shape)){
                        // Relic comparisons ask for the copied reduction or better.
                        // A broad tolerance must never cross zero into an increase.
                        cut=i.Kind=="Relic"?0:Min(cut,Max(0,Abs(v)-unit));
                    }
                    if(dir>0){
                        min=Round(v-cut,2);
                        if(!tight&&i is {Kind:"Charm",Rarity:"Magic",Advanced:true,Partial:false}&&
                           mod is {Clear:true,Special:false,Legacy:false,Def.Kind:"Charm"}&&
                           line.TradeId is "explicit.stat_1873752457" or "explicit.stat_2541588185")
                            min=Round(v*.90,v<1?2:0);
                        if(line.Shape.Contains("surpassing chance to fire")&&v>=100)min=Max(min.Value,Floor(v/100)*100);
                    }else max=Round(v+cut,2);
                }
                var weight=a.Fit.Members.GetValueOrDefault(mod)+(mod.Strength??0)+(line.Shape.Has("level of all")||line.Shape.Has("movement speed")||line.Shape.Has("surpassing")||mod.Source=="fractured"?1.5:0);
                if(i.Unique)weight=(mod.Within??0)+.2;
                if(min!=null||max!=null)weight+=.1;
                if(a.Pair?.Contains(mod)==true)weight+=4;
                if(IsKey(mod))weight+=2;
                stats.Add(new(line.TradeId,line.Shown,min,max,weight,mod));
            }
        }
        return stats.OrderByDescending(s=>s.Weight).ThenBy(s=>s.Id,StringComparer.Ordinal).DistinctBy(x=>x.Id).ToList();
    }
    internal static bool IsKey(Affix m)=>m.Source=="fractured"||m.Lines.Any(l=>
        l.Shape.Contains("level of all")||l.Shape.Contains("surpassing chance to fire")||
        l.Shape=="#% increased movement speed"&&l.Values[0].Value>=25||
        l.Shape=="# to spirit"&&l.Values[0].Value>=40||
        l.Shape.Contains("to maximum")&&l.Shape.Contains("resistance")||
        l.Shape.Contains("bonuses gained from equipped quiver")&&l.Values[0].Value>=6);
    static List<SearchStat> Useful(Result a,List<SearchStat> stats,bool similar,Dictionary<string,object> gear)
    {
        var i=a.Item;
        if(i.Variant!=null)return stats;
        if(i is {Kind:"Charm",Rarity:"Magic",Advanced:true,Partial:false,SpecialBase:false}&&
           stats.Count==2&&stats.All(s=>s.From is {Clear:true,Special:false,Legacy:false,Def.Kind:"Charm"}
                &&(s.Min>0||s.Max!=null)))return stats;
        if(i.Kind=="Relic"||i.Unique||i.Rarity=="Normal")return stats.Take(2).ToList();
        if(i.BaseInfo?.Sub=="Radius"){
            var scoped=stats.Where(s=>a.Fit.Members.ContainsKey(s.From!)).ToList();
            return (scoped.Count>=2?scoped:stats).Take(4).ToList();
        }
        bool Covered(Affix m)=>m.Id switch{
            "LocalPhysicalDamage" or "LocalPhysicalDamagePercent" or "LocalIncreasedPhysicalDamagePercentAndAccuracyRating"=>gear.ContainsKey("pdps"),
            "LocalFireDamage" or "LocalColdDamage" or "LocalLightningDamage"=>gear.ContainsKey("edps"),
            "LocalIncreasedAttackSpeed"=>gear.ContainsKey("pdps")||gear.ContainsKey("edps"),
            "LocalEnergyShield" or "LocalEnergyShieldPercent" or "LocalEnergyShieldAndStunThreshold"=>gear.ContainsKey("es"),
            "LocalEvasionRating" or "LocalEvasionRatingPercent" or "LocalEvasionRatingAndStunThreshold"=>gear.ContainsKey("ev"),
            "LocalPhysicalDamageReductionRating" or "LocalPhysicalDamageReductionRatingPercent" or "LocalIncreasedArmourAndBase"=>gear.ContainsKey("ar"),
            _=>false
        };
        // A final defensive/DPS total already covers local rolls. Keep independently valuable stats.
        var relevant=stats.Where(s=>!Covered(s.From!)).ToList();
        bool InGroup(Affix m){
            if(a.Pair?.Contains(m)==true||m.Source=="fractured")return true;
            if(a.Pair==null)return IsKey(m)||a.Fit.Members.ContainsKey(m);
            if(!a.Fit.Members.ContainsKey(m))return false;
            return a.ExtraMatch(m)||!i.Jewel&&IsKey(m)&&Combinations.NearTop(m);
        }
        var matched=relevant.Where(s=>InGroup(s.From!)).ToList();
        // Never fill spare places with random unrelated lines. A lone useful stat is a valid comparison.
        if(a.Fit.Count<2&&a.Pair==null){
            var keys=matched.Where(x=>IsKey(x.From!)).ToList();
            if(keys.Count>0)return keys.Take(2).ToList();
            if(gear.Count>0)return [];
            return (matched.Count>0?matched:relevant).Take(1).ToList();
        }
        int max=similar?2:i.Jewel?(a.Fit.Count==4?4:3):gear.Count>0?2:3;
        return matched.Take(max).ToList();
    }
}
