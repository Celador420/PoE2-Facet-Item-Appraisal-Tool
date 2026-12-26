using System.Diagnostics;
using System.Security.Cryptography;

namespace Facet;

// Optional publisher workstation only. No GitHub write access, commands, URLs or
// developer paths come from a player package, settings file or network response.
internal static class PublisherBridge {
    internal enum Mode { Startup, Manual, Review }
    internal sealed record Enrollment(string Home,string Python,string PythonHash,string PackageHash,string ConfigHash);
    internal static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Facet","Publisher");
    static string Ticket=>Path.Combine(Folder,"enrolled.bin");
    internal static Enrollment? Read(byte[] blob,string home){
        var raw=ProtectedData.Unprotect(blob,Encoding.UTF8.GetBytes("Facet.Publisher.1"),DataProtectionScope.CurrentUser);
        var e=JsonSerializer.Deserialize<Enrollment>(raw);
        if(e is null||!string.Equals(e.Home,Path.TrimEndingDirectorySeparator(home),StringComparison.OrdinalIgnoreCase)
            ||!Path.IsPathFullyQualified(e.Python)||e.Python.StartsWith(@"\\")
            ||!string.Equals(Path.GetFileName(e.Python),"pythonw.exe",StringComparison.OrdinalIgnoreCase)
            ||new[]{e.PythonHash,e.PackageHash,e.ConfigHash}.Any(s=>s==null||!Regex.IsMatch(s,@"\A[A-F0-9]{64}\z")))return null;
        return e;
    }
    static Enrollment? Get(){
        try{
            if(!File.Exists(Ticket)||new FileInfo(Ticket).Length>16384)return null;
            return Read(File.ReadAllBytes(Ticket),Settings.Home);
        }catch(Exception e) when(e is not OutOfMemoryException){return null;}
    }
    internal static bool Enabled=>Get()!=null;
    internal static string Caption {
        get {
            try{
                var file=Path.Combine(Folder,"status.json");
                if(!File.Exists(file)||new FileInfo(file).Length>32768)return "Sidekick release checks";
                using var doc=JsonDocument.Parse(File.ReadAllBytes(file));
                return doc.RootElement.GetProperty("state").GetString() switch{
                    "ready"=>"Review release for approval",
                    "building"=>"Preparing Sidekick update…",
                    "blocked"=>"Review Sidekick update issue",
                    "publishing"=>"Publishing approved update…",
                    _=>"Sidekick release checks"
                };
            }catch(Exception e) when(e is not OutOfMemoryException){return "Sidekick release checks";}
        }
    }
    internal static FileStream Lock(string path,string expected){
        for(var d=new DirectoryInfo(Path.GetDirectoryName(path)!);d!=null;d=d.Parent)
            if(d.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
        var stream=File.OpenRead(path);
        try{
            if(Convert.ToHexString(SHA256.HashData(stream))!=expected)throw new InvalidDataException();
            return stream;
        }catch{stream.Dispose();throw;}
    }
    internal static bool Run(Mode mode){
        try{
            var e=Get();
            if(e==null)return false;
            string pyz=Path.Combine(Folder,"Publisher.pyz");
            using var interpreter=Lock(e.Python,e.PythonHash);
            using var package=Lock(pyz,e.PackageHash);
            using var config=Lock(Path.Combine(Folder,"machine.json"),e.ConfigHash);
            string flag=mode switch{Mode.Manual=>"manual",Mode.Startup=>"startup",Mode.Review=>"review",_=>throw new ArgumentException()};
            using var p=Process.Start(new ProcessStartInfo(e.Python){
                WorkingDirectory=Folder,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                ArgumentList={"-I","-B","-X","utf8",pyz,flag}
            });
            return p!=null;
        }catch(Exception e) when(e is not OutOfMemoryException){return false;}
    }
    internal static async void Review(){
        if(!await Task.Run(()=>Run(Mode.Review)))
            MessageBox.Show("Check the publisher installation on this PC. Facet and Sidekick are unchanged.","Facet release checks");
    }
}
