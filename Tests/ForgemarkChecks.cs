using Facet;
using FacetLink;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

internal static partial class QA
{
    static void RequireForge(bool valid,string reason){
        if(!valid)throw new InvalidDataException("Forgemarks: "+reason);
    }
    static string ForgeCopy(string name,int count=1)=>
        $"Item Class: Stackable Currency\nRarity: Currency\n{name}\n--------\nStack Size: {count}/20\nMinimum Modifier Level: 35";
    static List<Observation> ReadForge(string raw){
        using var doc=JsonDocument.Parse(raw);
        return Market.ReadForgemarks(doc.RootElement);
    }
    static void ForgeChecks(){
        const string raw="""
            {"core":{"primary":"divine","rates":{"exalted":350}},
             "items":[{"id":"auric-gold","name":"Auric Gold","category":"Forgemarks"},
                      {"id":"incurable-hide","name":"Incurable Hide","category":"Forgemarks"},
                      {"id":"crimson-leather","name":"Sanguar Thread","category":"Forgemarks"}],
             "lines":[{"id":"auric-gold","primaryValue":1.9,"volumePrimaryValue":500},
                      {"id":"incurable-hide","primaryValue":0.32,"volumePrimaryValue":300},
                      {"id":"crimson-leather","primaryValue":0.01,"volumePrimaryValue":100}]}
            """;
        var rows=ReadForge(raw);
        RequireForge(rows.Count==3&&rows.All(x=>x.Count==0&&x.Pairs==null),"volume cannot be counted as trades");
        long now=Market.Now;
        var m=new Market("",false);
        var snap=new Snapshot(Settings.League,Market.ForgeSource,now-20,rows);
        m.Put(snap,false);
        var analyst=new Analyst(C,m);
        Brief Card(string name,int count=1)=>Cards.Paired(analyst.Read(ForgeCopy(name,count)),"new build");
        var gold=Card("Auric Gold");
        RequireForge(gold.ExchangeEx==null&&gold.Market is {ForgeUnit:665m,Hour:0,Rates.Length:0}&&
            gold.Metrics[0].Value=="1.9 Div"&&gold.Metrics[2].Value=="Low"&&gold.Metrics[3].Value=="≈665 Ex"&&
            gold.Reason.Contains("poe.ninja")&&gold.Caution==null,"gold reference on a paired card");
        RequireForge(Card("Incurable Hide",3).Metrics[3].Value=="≈336 Ex"&&Card("Auric Gold",3).Metrics[3].Value=="≈5.7 Div","stack conversion");
        RequireForge(Card("Sanguar Thread").Market?.ForgeUnit==3.5m&&
            Card("Crimson Leather").Market?.ForgeUnit==null&&Card("Gold").Market?.ForgeUnit==null,"exact names only");
        var item=Parse(ForgeCopy("Auric Gold"));
        RequireForge(Pricing.Price(item,m,now+Market.ForgeLifetime).Ex==null,"stale estimate");
        m.UpdateLeague(false);
        RequireForge(Pricing.Price(item,m,now).Ex==null,"inactive league");
        m.UpdateLeague(true);
        foreach(var bad in new[]{snap with{League="Other"},snap with{At=now+1000},snap with{Source="Exchange"},
                snap with{Rows=[rows[0],rows[0]]},snap with{Rows=[rows[0] with{Ex=3}]},
                snap with{Rows=[rows[0] with{Key="Incurable Hide"}]},snap with{Rows=[rows[0] with{Count=10}]}}){
            var temp=new Market("",false);
            temp.Put(bad,false);
            RequireForge(Pricing.Price(item,temp,now).Ex==null,"invalid cached observation");
        }
        void Bad(Action<JsonNode> alter){
            JsonNode d=JsonNode.Parse(raw)!;
            alter(d);
            RequireForge(!ReadForge(d.ToJsonString()).Any(x=>x.Key=="Auric Gold"),"unverified source row");
        }
        Bad(d=>d["items"]!.AsArray().Add(d["items"]![0]!.DeepClone()));
        Bad(d=>d["lines"]!.AsArray().Add(d["lines"]![0]!.DeepClone()));
        Bad(d=>d["lines"]![0]!["volumePrimaryValue"]=0);
        Bad(d=>d["lines"]![0]!["primaryValue"]=-5);
        Bad(d=>d["items"]![0]!["category"]="Currency");
        Bad(d=>d["items"]![0]!["name"]="Gold");
        Bad(d=>d["items"]![0]!["id"]="vermilion-gold");
        foreach(var bad in new[]{raw.Replace("divine","unsupported"),raw.Replace("350","0")}){
            bool rejected=false;
            try{ReadForge(bad);}catch(InvalidDataException){rejected=true;}
            RequireForge(rejected,"unknown conversion");
        }
        RequireForge(ReadForge(raw.Replace("divine","exalted"))[0].Ex==1.9,"native Ex reference");
        void Trades(double amount,int count)=>m.Put(new Snapshot(Settings.League,"Exchange",now-4000,
            [new Observation("Auric Gold",amount,count,Pairs:[new("Ex",count,amount,amount)])]),false);
        Trades(660,150);
        RequireForge(Card("Auric Gold").ExchangeEx==660m&&Card("Auric Gold").Market?.ForgeUnit==null,"direct history first");
        Trades(60,150);
        gold=Card("Auric Gold");
        RequireForge(gold.ExchangeEx==null&&gold.Market is {Conflict:true,ForgeConflict:true}
            &&gold.Metrics[0].Value=="665 Ex"&&gold.Metrics[1].Value=="60 Ex","disagreement keeps both rates separate");
        Trades(25,1);
        RequireForge(Card("Auric Gold").ExchangeEx==null,"thin history");
        Console.WriteLine("Forgemarks checks passed with stacks, source conflicts, invalid rows, expiry and league guards.");
    }
    static void ForgeReplay(string file){
        var rows=ReadForge(File.ReadAllText(file));
        var market=new Market("",false);
        market.Put(new Snapshot(Settings.League,Market.ForgeSource,Market.Now,rows),false);
        var analyst=new Analyst(C,market);
        RequireForge(rows.Count==Market.ForgeNames.Count,"expected full captured feed");
        foreach(var name in Market.ForgeNames.Values){
            var card=Cards.Paired(analyst.Read(ForgeCopy(name)),null);
            RequireForge(card.Market?.ForgeUnit>0&&card.ExchangeEx==null&&card.Metrics[2].Value=="Low",name);
            Console.WriteLine($"{name} | {card.Metrics[0].Value} | {card.Metrics[3].Value} | {card.Reason}");
        }
    }
}
