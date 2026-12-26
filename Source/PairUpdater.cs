using System.Net.Http;
using System.Reflection.PortableExecutable;
using System.Reflection.Metadata;
using System.Security.Cryptography;
using System.Diagnostics;

namespace Facet;

internal sealed record PairRelease(Version Version,string Partner,long Size,string Hash,long ZipSize,string ZipHash){
    internal string FileName=>"Facet-Setup-"+Version+".exe";
    internal string Url=>PairUpdater.Repo+"/releases/download/v"+Version+"/"+FileName;
}

// One coordinated Windows release. The two component versions are approved
// together. No stock updater, arbitrary download URL or game credentials.
internal static class PairUpdater {
    const string Slug="Celador420/PoE2-Facet-Item-Appraisal-Tool";
    internal const string Repo="https://github.com/"+Slug;
    internal const string Endpoint="https://api.github.com/repos/"+Slug;
    const long Owner=143838062,Repository=1501269192;
    static readonly HttpClient Client=Connect();
    static HttpClient Connect(){
        var c=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
        c.Timeout=TimeSpan.FromMinutes(12);
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Facet/"+Current);
        return c;
    }
    internal static Version Current=>Version.Parse(FacetLink.Release.App.Split(' ')[1]);
    static void Require(bool ok){if(!ok)throw new InvalidDataException("The publisher or the paired release could not be verified.");}
    static long Number(JsonElement entry,string key)=>entry.GetProperty(key).GetInt64();
    static string Text(JsonElement entry,string key)=>entry.GetProperty(key).GetString()??"";
    internal static PairRelease? Read(JsonElement origin,JsonElement latest,Version installed){
        Require(Number(origin,"id")==Repository&&Number(origin.GetProperty("owner"),"id")==Owner&&Text(origin,"full_name")==Slug&&
            Number(latest.GetProperty("author"),"id")==Owner&&!latest.GetProperty("draft").GetBoolean()&&
            !latest.GetProperty("prerelease").GetBoolean());
        var tag=Text(latest,"tag_name");
        Require(Regex.IsMatch(tag,@"\Av[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}\z"));
        var version=Version.Parse(tag[1..]);
        Require("v"+version==tag);
        if(version<=installed)return null;
        var assets=latest.GetProperty("assets").EnumerateArray().ToArray();
        string stem="Sidekick-Facet-"+version+"-SK";
        var packages=assets.Where(a=>Text(a,"name").StartsWith(stem,StringComparison.Ordinal)).ToArray();
        Require(packages.Length==1);
        var zip=packages[0];
        string zipName=Text(zip,"name");
        var partner=Regex.Match(zipName[stem.Length..],@"\A([0-9]{4}\.[0-9]{1,2}\.[0-9]{1,4})-Windows-x64\.zip\z");
        Require(partner.Success);
        var setup=assets.Where(a=>Text(a,"name")=="Facet-Setup-"+version+".exe").ToArray();
        Require(setup.Length==1);
        (long size,string hash) Inspect(JsonElement asset){
            string digest=Text(asset,"digest");
            long n=Number(asset,"size");
            Require(n is >=10_000_000 and <=800_000_000&&Text(asset,"state")=="uploaded"&&
                Number(asset.GetProperty("uploader"),"id")==Owner&&
                Text(asset,"browser_download_url")==Repo+"/releases/download/"+tag+"/"+Text(asset,"name")&&
                Regex.IsMatch(digest,@"\Asha256:[a-fA-F0-9]{64}\z"));
            return(n,digest[7..].ToUpperInvariant());
        }
        var installer=Inspect(setup[0]);
        var payload=Inspect(zip);
        Require(payload.size<installer.size);
        return new(version,partner.Groups[1].Value,installer.size,installer.hash,payload.size,payload.hash);
    }
    internal static async Task<PairRelease?> Check(CancellationToken cancel,HttpClient? test=null){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(18));
        async Task<JsonDocument> Meta(string endpoint){
            using var res=await (test??Client).GetAsync(endpoint,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            res.EnsureSuccessStatusCode();
            await res.Content.LoadIntoBufferAsync(1_048_576).WaitAsync(timeout.Token);
            return JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(timeout.Token));
        }
        using var repo=await Meta(Endpoint);
        using var release=await Meta(Endpoint+"/releases/latest");
        return Read(repo.RootElement,release.RootElement,Current);
    }
    // Validate both published digests before executing anything. Read the
    // managed resource directory directly, without loading installer code.
    internal static void Verify(FileStream file,PairRelease release){
        Require(file.Length==release.Size&&Convert.ToHexString(SHA256.HashData(file))==release.Hash);
        file.Position=0;
        using var pe=new PEReader(file,PEStreamOptions.LeaveOpen);
        Require(pe.HasMetadata&&pe.PEHeaders.CoffHeader.Machine==Machine.Amd64);
        var meta=pe.GetMetadataReader();
        var header=meta.GetAssemblyDefinition();
        Require(header.Version.ToString(3)==release.Version.ToString()&&header.Version.Revision==0);
        var dir=pe.PEHeaders.CorHeader!.ResourcesDirectory;
        if(!pe.PEHeaders.TryGetDirectoryOffset(dir,out var start))throw new InvalidDataException();
        var resources=meta.ManifestResources.Select(h=>meta.GetManifestResource(h)).ToArray();
        var pairs=resources.Where(x=>meta.GetString(x.Name)=="pair"&&x.Implementation.IsNil).ToArray();
        Require(pairs.Length==1&&pairs[0].Offset>=0&&pairs[0].Offset+4+release.ZipSize<=dir.Size);
        file.Position=checked(start+pairs[0].Offset);
        using var binary=new BinaryReader(file,Encoding.UTF8,leaveOpen:true);
        Require(binary.ReadUInt32()==release.ZipSize);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=new byte[131072];
        long left=release.ZipSize;
        while(left>0){
            int n=file.Read(buffer,0,(int)Math.Min(buffer.Length,left));
            if(n==0)throw new EndOfStreamException();
            hash.AppendData(buffer,0,n);left-=n;
        }
        Require(Convert.ToHexString(hash.GetHashAndReset())==release.ZipHash);
    }
    static void Plain(string folder){
        for(var d=new DirectoryInfo(folder);d!=null;d=d.Parent)
            if(d.Exists)Require(!d.Attributes.HasFlag(FileAttributes.ReparsePoint));
    }
    static async Task<HttpResponseMessage> Get(HttpClient client,PairRelease release,CancellationToken token){
        var url=new Uri(release.Url);
        for(int i=0;i<4;i++){
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            var res=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
            if(res.StatusCode==System.Net.HttpStatusCode.OK)return res;
            using(res){
                var next=res.Headers.Location;
                Require((int)res.StatusCode is 301 or 302 or 303 or 307 or 308&&
                        next is {IsAbsoluteUri:true,Scheme:"https",IsDefaultPort:true,UserInfo:""}&&
                        next.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com");
                url=next!;
            }
        }
        throw new InvalidDataException("Unexpected release redirect.");
    }
    internal static async Task<string> Download(PairRelease release,string folder,IProgress<int> progress,CancellationToken cancel,HttpClient? test=null){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromMinutes(12));
        var token=timeout.Token;
        Plain(folder);
        Directory.CreateDirectory(folder);Plain(folder);
        string path=Path.Combine(folder,release.FileName);
        if(File.Exists(path)){
            Require(!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint));
            try{
                using var cached=File.OpenRead(path);
                Verify(cached,release);
                return path;
            }catch(InvalidDataException){ /* Fetch a verified replacement. */ }
        }
        var partial=Path.Combine(folder,"download-"+Guid.NewGuid().ToString("N")+".part");
        using var result=await Get(test??Client,release,token);
        Require(result.Content.Headers.ContentLength is not {} size||size==release.Size);
        try{
            await using(var output=new FileStream(partial,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,131072,true)){
                await using var input=await result.Content.ReadAsStreamAsync(token);
                var buf=new byte[131072];int last=-1;
                while(true){
                    int n=await input.ReadAsync(buf,token);
                    if(n==0)break;
                    Require(output.Position+n<=release.Size);
                    await output.WriteAsync(buf.AsMemory(0,n),token);
                    int value=(int)(output.Position*100/release.Size);
                    if(last!=value){progress.Report(value);last=value;}
                }
                await output.FlushAsync(token);
                output.Position=0;
                Verify(output,release);
            }
            token.ThrowIfCancellationRequested();
            File.Move(partial,path,true);
            return path;
        }finally{if(File.Exists(partial))File.Delete(partial);}
    }
    internal static string DirectoryName=>Path.Combine(Settings.Local,"Updates");
    internal static ProcessStartInfo Authorize(PairRelease release,string file){
        Require(release.Version>Current&&string.Equals(file,Path.Combine(DirectoryName,release.FileName),StringComparison.OrdinalIgnoreCase));
        Plain(DirectoryName);
        var token=Guid.NewGuid().ToString("N");
        var marker=Path.Combine(DirectoryName,"apply-"+token+".txt");
        using(var output=new FileStream(marker,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            output.Write(Encoding.ASCII.GetBytes(release.Hash));
        return new ProcessStartInfo(file){WorkingDirectory=DirectoryName,UseShellExecute=false,ArgumentList={"--apply",token}};
    }
}
