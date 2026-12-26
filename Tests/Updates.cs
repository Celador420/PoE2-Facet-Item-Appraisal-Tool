using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Facet;

internal static partial class QA {
    sealed class UpdateTest(Func<Uri,HttpResponseMessage> handler):HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
            token.ThrowIfCancellationRequested();
            Check(req.Method==HttpMethod.Get&&!req.Headers.Contains("Authorization"),"Public release metadata only");
            return Task.FromResult(handler(req.RequestUri!));
        }
    }
    static void TestUpdatePolicy(){
        const int owner=143838062;
        var origin=new {id=1501269192, owner=new {id=owner},full_name="Celador420/PoE2-Facet-Item-Appraisal-Tool"};
        object Asset(string name,long size)=>new {name,size,state="uploaded",uploader=new{id=owner},
            digest="sha256:"+new string('a',64),browser_download_url=PairUpdater.Repo+"/releases/download/v1.2.3/"+name};
        var released=new {tag_name="v1.2.3",author=new{id=owner},draft=false,prerelease=false,assets=new[]{
            Asset("Facet-Setup-1.2.3.exe",13000000),Asset("Sidekick-Facet-1.2.3-SK2026.12.8-Windows-x64.zip",12500000)}};
        var metadata=JsonSerializer.Serialize(released);
        var repo=JsonSerializer.SerializeToElement(origin);
        PairRelease? Parse(string text,Version? version=null)=>PairUpdater.Read(repo,JsonDocument.Parse(text).RootElement,version??new Version(0,9,0));
        var valid=Parse(metadata)!;
        Check(valid.Partner=="2026.12.8"&&valid.Version==new Version(1,2,3),"Single coordinated Windows update");
        Check(Parse(metadata,valid.Version)==null&&Parse(metadata,new Version(1,2,4))==null,"Current and newer installs kept");
        foreach(var bad in new[]{metadata.Replace("143838062","123"),metadata.Replace("github.com","example.org"),
            metadata.Replace("sha256:","missing:"),metadata.Replace("false","true"),metadata.Replace("x64","arm64"),
            metadata.Replace("1.2.3","1.2.3-beta"),metadata.Replace("uploaded","failed"),metadata.Replace("1.2.3-SK","1.2.4-SK")}){
            try{Parse(bad);Check(false,"Invalid release accepted");}catch(InvalidDataException){Check(true,"Invalid release refused");}
        }
        using var mock=new HttpClient(new UpdateTest(uri=>new HttpResponseMessage(HttpStatusCode.OK){
            Content=new StringContent(uri.AbsoluteUri==PairUpdater.Endpoint?repo.GetRawText():metadata)}));
        Check(PairUpdater.Check(default,mock).GetAwaiter().GetResult()==valid,"Published metadata verified through expected endpoints");
        using var offline=new HttpClient(new UpdateTest(_=>throw new HttpRequestException()));
        try{PairUpdater.Check(default,offline).GetAwaiter().GetResult();Check(false,"Offline");}
        catch(HttpRequestException){Check(true,"Offline state is not treated as current");}
        var scratch=Path.GetFullPath("Verification/DownloadChecks");
        foreach(var issue in new[]{"redirect","size","hash","cancel"}){
            using var test=new HttpClient(new UpdateTest(_=>issue=="redirect"?
                new(HttpStatusCode.Redirect){Headers={Location=new Uri("https://example.org/file")}}:new(HttpStatusCode.OK){Content=new ByteArrayContent([1,2,3])}));
            try{
                var input=issue=="hash"?valid with {Size=3}:valid;
                PairUpdater.Download(input,scratch,new Progress<int>(),new CancellationToken(issue=="cancel"),test).GetAwaiter().GetResult();
                Check(false,"Invalid update accepted");
            }catch(Exception ex)when(ex is InvalidDataException or OperationCanceledException){
                Check(!Directory.EnumerateFiles(scratch).Any(),"No partial update left after "+issue);
            }
        }
        Check(!new Preferences().CheckOnStart,"Startup checks are opt in");
    }
    // Optional package test. Reads public metadata and a local publisher asset.
    // No invocation of the file, private installation or network transport.
    static int AuditRelease(string folder){
        var repo=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder,"publisher.json"))).RootElement;
        var release=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder,"release.json"))).RootElement;
        var info=PairUpdater.Read(repo,release,new Version(0,0,0))!;
        var input=Path.Combine(folder,info.FileName);
        using var file=File.OpenRead(input);
        PairUpdater.Verify(file,info);
        file.Position=0;
        try{PairUpdater.Verify(file,info with {ZipHash=new string('0',64)});return 5;}
        catch(InvalidDataException){}
        using var fake=new HttpClient(new UpdateTest(_=>new(HttpStatusCode.OK){Content=new StreamContent(File.OpenRead(input))}));
        string path=PairUpdater.Download(info,Path.Combine(folder,"Recheck"),new Progress<int>(),default,fake).GetAwaiter().GetResult();
        using var finished=File.OpenRead(path);
        PairUpdater.Verify(finished,info);
        Console.WriteLine($"Verified {info.FileName} and embedded Sidekick {info.Partner} pair, rejected wrong ZIP hash, replayed download");
        return 0;
    }
}
