using FacetLink;
namespace Facet;

// Both views consume this local farming verdict. The separate ask line uses
// only listings the player already loaded. A sale price cannot change a grade.
internal sealed record MapReview(Reading[] Fields,GearInfo Details,string Context);

internal static partial class MapAssessment
{
    internal static void Apply(Result a){
        if(a.Item.Map is not {} copy)return;
        if(copy.Issue!=""){Incomplete(a,copy,copy.Issue);return;}
        if(a.Item.Kind=="Tablet")Tablet(a,copy);
        else Waystone(a,copy);
    }
    static void Show(Result a,Verdict v,string title,string why,string context,string section,string guide,
                     RollInfo[] rows,Reading quality,Reading combo,Reading third,Reading fourth){
        a.Set(v,title,why);
        a.Quality=quality.Value;a.RollHint=quality.Hint;
        a.Synergy=combo.Value;a.SynergyHint=combo.Hint;
        a.Method=guide;
        a.Map=new([quality,combo,third,fourth],new(section,guide,rows),context);
    }

    static Reading Uses(Item i,MapCopy copy)=>new("Uses left",copy.Uses?.ToString(Inv)??"Unknown",
        i.Base.Replace(" Tablet","")+(i.Corrupted?" · locked":""));
    static Reading Revives(Item i,MapCopy copy)=>new("Revives",
        copy.Header.TryGetValue("Revives Available",out int n)?(n==0?"None":n.ToString(Inv)):"Unknown",
        i.Corrupted?"Corrupted":"As copied");
    static void Incomplete(Result a,MapCopy copy,string problem){
        bool tablet=a.Item.Kind=="Tablet";
        string reason=problem+". Check the complete copy before sorting.";
        string detail=tablet?"Check the implicit, explicit rolls and remaining uses.":"Check the reward totals and each danger line.";
        Show(a,Verdict.Review,tablet?"Check tablet":"Check Waystone",reason,detail,"Check copy",detail,[],
            new("Roll quality","Unverified","Check copy"),new("Combination","Unverified","No rating"),
            new("Recognised",copy.Rolls.Count.ToString(Inv),"Modifiers"),tablet?Uses(a.Item,copy):Revives(a.Item,copy));
    }

    const string Remnant="TowerExpeditionChanceForVerisiumRemnant", Runic="TowerExpedition2RunicModPassoverChance",
        Extra="TowerMapAdditionalModifier",Effect="TowerMonsterEffectiveness1",Rare="TowerRarePackIncrease1",
        Items="TowerDroppedItemRarityIncrease1",Monsters="TowerMonsterRarityIncrease1",Rogue="TowerAdditionalExile1",
        Wisp="TowerAdditionalAzmeriWisp1",Boxes="TowerExpeditionBuriedStrongboxes",Markers="TowerExpeditionRunicMonsters",
        Ore="TowerExpeditionIncreasedVerisium",Books="TowerExpeditionLogbookIncrease",Duplicate="TowerExpeditionChanceForTwinnedElites",
        Ice="TowerExpeditionFrozenBosses",Sentries="TowerExpeditionAdditionalSentinels",Xp="TowerExperienceGainIncrease1",
        BossQty="TowerMapBossQuantity",BossRarity="TowerMapBossRarity",ExpRarity="TowerExpeditionIncreasedMonsterRarity";

    static string Band(double x)=>x switch{>=.9=>"Excellent",>=.7=>"High",>=.35=>"Mixed",_=>"Low"};
    static void Tablet(Result a,MapCopy copy){
        var r=copy.Rolls.ToDictionary(t=>t.Mod.Id);
        bool has(string key)=>r.ContainsKey(key);
        int n(string key)=>r[key].Value;
        bool expedition=a.Item.Base=="Expedition Tablet",boss=a.Item.Base=="Overseer Tablet";
        var variables=r.Values.Where(t=>t.Variable).ToArray();
        int max=variables.Count(t=>t.Value==t.High);
        double mean=variables.Length==0?0:variables.Average(t=>t.Fraction);
        var quality=new Reading("Roll quality",variables.Length==0?"Fixed":max==variables.Length?"Max":Band(mean),
            variables.Length==0?"No ranges":$"{Pct(mean)} · {max}/{variables.Length} max",mean>=.7);
        // Keep shape, variable rolls and remaining uses independent. A minimum
        // Remnant is more interesting than four maxed secondary affixes.
        bool rem=expedition&&has(Remnant),runic=expedition&&has(Runic),extra=has(Extra);
        int core=(rem?1:0)+(runic?1:0)+(extra?1:0);
        bool dense=has(Effect)&&has(Rare);
        bool supports=has(Effect)&&(has(Items)||has(Monsters)||has(Rogue))||
            has(Rare)&&(has(Monsters)||has(Items));
        bool peak=rem&&core==2&&dense;
        bool specialist=expedition&&(has(Boxes)&&has(Wisp)||has(Ice)&&has(Sentries)||has(Books)&&(has(Duplicate)||has(Markers)));
        bool strong=core==2||rem||extra||expedition&&has(Rogue)&&has(Runic);
        var top=copy.Rolls.OrderByDescending(x=>Priority(x.Mod.Id)).ThenByDescending(x=>x.Fraction).ToList();
        string what(string id)=>id switch{
            Remnant=>$"{n(id)}% extra Verisium Remnant",Runic=>$"{n(id)}% extra Runic modifier",Extra=>"+1 random map modifier",
            Effect=>$"{n(id)}% effectiveness",Rare=>$"{n(id)}% rare count",Monsters=>$"{n(id)}% monster rarity",
            Items=>$"{n(id)}% item rarity",Rogue=>"+1 Rogue Exile",Wisp=>"+1 Azmeri Spirit",
            Boxes=>n(id)==1?"1 buried Strongbox":$"{n(id)} buried Strongboxes",
            Markers=>$"{n(id)}% Runic markers",Ore=>$"{n(id)}% Verisium drops",
            Sentries=>n(id)==1?"1 Verisium Sentry":$"{n(id)} Verisium Sentries",Ice=>"+1 frozen boss",
            Books=>$"{n(id)}% logbooks",Duplicate=>$"{n(id)}% duplicate Runics",Xp=>$"{n(id)}% XP",
            BossQty=>$"{n(id)}% boss quantity",BossRarity=>$"{n(id)}% boss rarity",ExpRarity=>$"{n(id)}% Expedition monster rarity",
            _=>r[id].Text
        };
        string pair(string first,string second){
            string tail=what(second);
            return what(first)+(tail.StartsWith('+')?" ":" + ")+tail;
        }
        string headline=what(top[0].Mod.Id);
        if(top.Count>1&&Priority(top[1].Mod.Id)>0&&pair(top[0].Mod.Id,top[1].Mod.Id).Length<=80)
            headline=pair(top[0].Mod.Id,top[1].Mod.Id);
        string note="";
        string combo=dense?"Effect + rares":supports?"Loot pairing":"General";
        string title=expedition?"Use normally":"Check rolls";
        Verdict v=Verdict.Reference;
        if(strong){
            title=peak?"Top combo · check price":"Check price first";
            v=Verdict.Investigate;
            combo=rem?(extra?"Remnant + map":runic?"Remnant + Runic":"Extra Remnant"):
                extra?(runic?"Map + Runic":"+1 map mod"):"Exile + Runic";
            if(core==2){
                headline=rem?pair(Remnant,extra?Extra:Runic):pair(Extra,Runic);
                if(!dense)note=string.Join(" + ",top.Where(t=>t.Mod.Side=="prefix").Select(t=>what(t.Mod.Id)));
            }
            if(note=="")note="Compare the same effects and remaining uses.";
        }else if(specialist){
            v=Verdict.Review;title="Keep for specialist use";
            if(has(Boxes)&&has(Wisp)){combo="Boxes + spirit";headline=pair(Boxes,Wisp);}
            else if(has(Ice)&&has(Sentries)){combo="Boss + sentry";headline=pair(Ice,Sentries);}
            else{combo="Logbooks";headline=pair(Books,has(Duplicate)?Duplicate:Markers);}
            note="Targeted farm. Check comparable listings before selling.";
        }else if(boss&&(has(BossQty)||has(BossRarity))){
            bool both=has(BossQty)&&has(BossRarity);
            title=both?"Keep for boss loot":"Use for bosses";combo=both?"Qty + rarity":"Boss loot";
            headline=both?pair(BossQty,BossRarity):what(has(BossQty)?BossQty:BossRarity);
            if(!both&&has(Xp))headline+=" + "+what(Xp);
            if(both)v=Verdict.Investigate;
        }else if(runic||has(Rogue)){
            v=Verdict.Review;title="Worth checking";combo=runic?"Extra Runic":"+1 Rogue";
            if(runic)note="Extra Runic modifier chance applies to Verisium Remnants.";
        }else if(dense||supports){
            title="Keep for farming";v=Verdict.Review;
            headline=pair(dense||has(Effect)?Effect:Rare,dense?Rare:has(Monsters)?Monsters:Items);
        }else if(expedition){
            if(has(Books)){title="Use for logbooks";combo="Logbooks";headline=what(Books);}
            else if(has(Xp)){title="Use for XP";combo=has(Monsters)?"XP + rarity":"Experience";}
            else if(has(Ore)&&has(Markers))combo="Markers + ore";
            else if(has(Effect))combo="Effectiveness";
            else if(has(Rare))combo="Rare monsters";
            if(has(Ore)||has(Markers))note="No additional Remnant or extra Runic modifier.";
            if(has(Ore)&&has(Markers)&&!has(Books))headline=pair(Markers,Ore);
        }
        if(copy.Uses==0){v=Verdict.Review;title="No uses left";note="Check the original item before using it.";}
        else if(copy.Uses==null)note=Join(note,"Uses missing from copy");
        var secondary=top.Where(t=>t.Mod.Side=="prefix"&&Priority(t.Mod.Id)>0).ToArray();
        string sub=dense?$"{n(Effect)}% eff · {n(Rare)}% rares":
            has(Xp)&&has(Monsters)?$"{n(Xp)}% XP · {n(Monsters)}% MR":
            secondary.Length>0?what(secondary[0].Mod.Id).Replace("effectiveness","effect").Replace("monster rarity","monster rar."):copy.Rolls.Count+" mods";
        var focus=expedition?new Reading("Key suffixes",core switch{2=>"2 of 2",1=>"1",_=>"None"},
                rem?"Extra Remnant":extra?"Extra map mod":runic?"Runic modifier":"No extra map mod",core>0):
            boss&&(has(BossQty)||has(BossRarity))?
                new Reading("Boss roll",has(BossQty)?$"{n(BossQty)} / {r[BossQty].High}%":$"{n(BossRarity)} / {r[BossRarity].High}%",
                    has(BossQty)?"Item quantity":"Item rarity"):
            new Reading("Modifiers",copy.Rolls.Count.ToString(Inv),$"{variables.Length} variable");
        string explanation="The percentage averages positions within variable ranges. Fixed effects and uses are separate.";
        if(expedition)explanation+=" The key suffixes are extra Verisium Remnant, extra random map modifier and extra Runic modifier. Only two fit.";
        var rows=top.Select(t=>new RollInfo(t.Text,t.Mod.SideName+" · "+t.Mod.Name,
            t.Mod.Id is Remnant or Runic or Extra?"Core":t.Mod.Id is Effect or Rare or Rogue?"Useful":"",
            t.Variable?$"{t.Low}–{t.High}":"",t.Position)).ToArray();
        Show(a,v,title,headline,note,a.Item.Base,explanation,rows,
            quality,new("Combination",combo,sub,peak||dense||core==2),focus,Uses(a.Item,copy));
    }

    static int Priority(string id)=>id switch{
        Remnant=>12,Extra=>11,Runic=>10,Rogue=>9,Effect=>8,Rare=>7,BossQty or BossRarity=>6,
        Items or Monsters or ExpRarity=>5,Xp or Wisp=>4,Books or Duplicate=>3,Boxes or Sentries or Ice=>2,
        Markers or Ore=>1,_=>0
    };
}
