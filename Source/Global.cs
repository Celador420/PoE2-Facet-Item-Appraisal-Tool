global using System.IO;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Text.RegularExpressions;
global using System.Globalization;
global using static System.Math;
global using static Facet.TextUtil;
namespace Facet;
internal static class Settings {
    public const string League="Conquerors of Wraeclast";
    public static string Home=>AppContext.BaseDirectory;
    public static string Data(string name)=>Path.Combine(Home,"Data",name);
    public static string Local=>Path.GetFullPath(Path.Combine(Home,"..","Local"));
    public static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true};
    public static void AtomicWrite(string file, string data) {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(tmp,data,new UTF8Encoding(false)); File.Move(tmp,file,true);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
