using FacetLink;

namespace Sidekick.Modules.Items.FacetLink;

// Only the item being offered determines similarity. A search minimum can
// include much better rolls than the subject, even with a very large result.
internal static class MapComparison
{
    internal enum Match { Close, Wider, None }
    private static int Danger(MapTarget map){
        bool Has(string id)=>map.Effects.Any(x=>x.Key==id);
        bool hit=Has("MapMonsterDamageAsFire")||Has("MapMonsterDamageAsCold")||Has("MapMonsterDamageAsLightning");
        bool resist=Has("MapPlayerMaximumResists")||Has("MapMonstersElementalPenetration")||Has("MapPlayerElementalWeakness");
        bool burst=Has("MapMonsterDamageIncrease")||Has("MapMonsterCritIncrease")||Has("MapMonsterSpeedIncrease");
        int score=map.Effects.Count(x=>x.Key is "MapPlayerMaximumResists" or "MapPlayerRecoveryRate"
            or "MapMonstersElementalPenetration" or "MapMonsterDamageAsChaos" or "MapPlayerTemporalChains"
            or "MapSpreadShockedGround" or "MapMonsterDamageIncrease" or "MapMonsterCritIncrease");
        if(hit&&resist||Has("MapPlayerMaximumResists")&&Has("MapMonstersElementalPenetration"))score+=2;
        if(burst&&(Has("MapSpreadShockedGround")||Has("MapMonsterSpeedIncrease")&&hit))score++;
        if(Has("MapPlayerRecoveryRate")&&Has("MapPlayerFlaskChargeGain"))score++;
        return score;
    }
    internal static Match Compare(MapTarget subject,MapTarget row,out int distance){
        distance=0;
        if(subject.Base!=row.Base||subject.Rarity!=row.Rarity||subject.Corrupted!=row.Corrupted||
            subject.Remaining!=row.Remaining||subject.Effects.Length!=row.Effects.Length)return Match.None;
        if(subject.Rewards is not {} a){
            if(row.Rewards!=null)return Match.None;
            // Keep the entire combination, including each mechanic-specific suffix.
            // A maximum logbook roll must never inherit the floor of a low one.
            bool close=true;
            for(int j=0;j<subject.Effects.Length;j++){
                var x=subject.Effects[j];var y=row.Effects[j];
                if(x.Key!=y.Key||x.Min!=y.Min||x.Max!=y.Max)return Match.None;
                int gap=Math.Abs(x.Value-y.Value),span=x.Max-x.Min;
                if(gap==0)continue;
                if(span<3||gap*100>40*span)return Match.None;
                distance+=100*gap/span;
                if(gap*100>20*span||x.Value==x.Max||y.Value==y.Max)close=false;
            }
            return close&&distance<=40?Match.Close:Match.Wider;
        }
        if(row.Rewards is not {} b)return Match.None;
        int e=Math.Abs(a.Effectiveness-b.Effectiveness),m=Math.Abs(a.Monsters-b.Monsters),
            i=Math.Abs(a.Items-b.Items),p=Math.Abs(a.Pack-b.Pack),d=Math.Abs(a.Drops-b.Drops);
        // Keep the same reward mix. In particular, never exchange a whole
        // effectiveness affix for an extra pack or a more common T15 roll.
        if(e>6||m>10||i>14||p>8||d>30)return Match.None;
        int risk=Math.Abs(Danger(subject)-Danger(row));
        int score=e*4+m*2+i*2+p*3+d/2;
        if(score>56||risk>4)return Match.None;
        int changed=subject.Effects.Count(x=>!row.Effects.Any(y=>x.Key==y.Key));
        distance=score+risk*6+changed;
        bool premium=(a.Effectiveness>=40)!=(b.Effectiveness>=40)||(a.Items>=55)!=(b.Items>=55)||
            (a.Monsters>=60)!=(b.Monsters>=60)||(a.Pack>=40)!=(b.Pack>=40);
        return e<=4&&m<=6&&i<=8&&p<=4&&d<=20&&score<=34&&risk<=1&&!premium?Match.Close:Match.Wider;
    }
}
