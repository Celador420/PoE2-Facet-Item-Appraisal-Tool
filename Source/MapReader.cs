using FacetLink;
namespace Facet;

internal sealed partial class ReferenceBook
{
    readonly System.Collections.Concurrent.ConcurrentDictionary<int,MapPool> mapPools=new();
    MapRule MapDefinition(string key){
        var m=Mods[key];
        return new(key,m.Family,m.Side,m.Name,m.Text,m.Excludes);
    }
    internal MapCopy? ReadMap(Item item,BaseReference basis,string[][] parts){
        if(item.Rarity is not ("Rare" or "Magic")||item.Unidentified||item.Partial||item.Russian||
           !item.MapBase||item.Kind=="Waystone"&&item.Base is not ("Waystone (Tier 15)" or "Waystone (Tier 16)"))return null;
        var pool=mapPools.GetOrAdd(basis.Pool,id=>new MapPool(Ids[id].Select(MapDefinition)));
        // A T15 can be corrupted up to T16 while retaining the original rolls.
        var lower=item.Base=="Waystone (Tier 16)"&&item.Corrupted
            ?mapPools.GetOrAdd(Bases["Waystone (Tier 15)"].Pool,id=>new MapPool(Ids[id].Select(MapDefinition))):null;
        var copy=pool.Read(new(item.Base,item.Rarity,item.Corrupted),parts,lower);
        item.Advanced=copy.Advanced;
        return copy;
    }
}
