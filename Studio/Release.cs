using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal sealed record Release(string Version,long Size,string Sha256,string Signature){
    internal static readonly Version Current=new(typeof(Release).Assembly.GetName().Version!.ToString(3));
    internal const string Repository="https://github.com/neezie1/MultiSeat/releases";
    internal const string PublicKey="MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEglZ11FN2/eATfh182s2iH7iCOvH0kw1K0/8IG6YXmB4MgGiAU275X2DEn0izh1ueRfYNTsY/KjuAp0UJtitl8A==";
    internal string FileName=>$"MultiSeat-{Version}-beta-x64.msi";
    internal bool Newer=>System.Version.Parse(Version)>Current;
    internal byte[] Payload(string domain="MultiSeat")=>Encoding.UTF8.GetBytes(FormattableString.Invariant($"{domain}\n{Version}\n{Size}\n{Sha256}\n"));
    internal static Release Parse(byte[] json,string verificationKey=PublicKey,string domain="MultiSeat"){
        if(json.Length is 0 or >4096)throw new InvalidDataException();
        var data=JsonSerializer.Deserialize<Release>(json,new JsonSerializerOptions{
            AllowDuplicateProperties=false,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,MaxDepth=2});
        if(data==null||!System.Version.TryParse(data.Version,out var v)||v.Build<0||v.Revision>=0||
           v.ToString()!=data.Version||data.Size is <=0 or >209715200||data.Sha256.Length!=64||
           Convert.ToHexString(Convert.FromHexString(data.Sha256))!=data.Sha256)throw new InvalidDataException();
        using var key=ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(verificationKey),out _);
        if(!key.VerifyData(data.Payload(domain),Convert.FromBase64String(data.Signature),HashAlgorithmName.SHA256))
            throw new InvalidDataException();
        return data;
    }
    static readonly HttpClient Client=new(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false});
    internal static bool Allowed(Uri uri)=>uri.IsAbsoluteUri&&uri.Scheme=="https"&&uri.IsDefaultPort&&uri.UserInfo==""&&
        (uri.Host=="release-assets.githubusercontent.com"||
         uri.Host=="github.com"&&uri.AbsolutePath.StartsWith("/neezie1/MultiSeat/releases/",StringComparison.OrdinalIgnoreCase));
    internal static Task Fetch(string address,Stream destination,long limit,CancellationToken token,IProgress<long>? progress=null)=>
        FetchChecked(address,destination,limit,token,Allowed,progress);
    internal static async Task FetchChecked(string address,Stream destination,long limit,CancellationToken token,
        Func<Uri,bool> allowed,IProgress<long>? bytes=null){
        long received=0,last=0;
        Uri uri=new(address);
        for(int hop=0;hop<5;hop++){
            if(!allowed(uri))throw new InvalidDataException();
            using var request=new HttpRequestMessage(HttpMethod.Get,uri);
            request.Headers.UserAgent.ParseAdd("MultiSeat/"+Current);
            request.Headers.CacheControl=new(){NoCache=true};
            using var response=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is Uri location){
                uri=new Uri(uri,location);continue;
            }
            if(response.StatusCode!=HttpStatusCode.OK)throw new HttpRequestException();
            if(response.Content.Headers.ContentLength>limit)throw new InvalidDataException();
            await using var source=await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            byte[] buffer=new byte[65536];
            int count;
            while((count=await source.ReadAsync(buffer,token).ConfigureAwait(false))>0){
                if((limit-=count)<0)throw new InvalidDataException();
                await destination.WriteAsync(buffer.AsMemory(0,count),token).ConfigureAwait(false);
                received+=count;
                if(received-last>=1048576){bytes?.Report(received);last=received;}
            }
            return;
        }
        throw new InvalidDataException();
    }
    internal static async Task<Release> Latest(CancellationToken token){
        using var data=new MemoryStream();
        await Fetch(Repository+"/latest/download/MultiSeat.json",data,4096,token).ConfigureAwait(false);
        return Parse(data.ToArray());
    }
    internal async Task Verify(Stream file,CancellationToken token){
        if(file.Length!=Size)throw new InvalidDataException();
        file.Position=0;
        if(Convert.ToHexString(await SHA256.HashDataAsync(file,token).ConfigureAwait(false))!=Sha256)
            throw new InvalidDataException();
    }
    internal async Task Download(Stream file,CancellationToken token){
        await Fetch($"{Repository}/download/v{Version}/{FileName}",file,Size,token).ConfigureAwait(false);
        await Verify(file,token).ConfigureAwait(false);
    }
    internal static async Task<int> Probe(){
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(4));
            var release=await Latest(timeout.Token);
            if(release.Version!=Current.ToString())return 151;
            using var stream=new FileStream(Path.Combine(Path.GetTempPath(),Path.GetRandomFileName()),FileMode.CreateNew,
                FileAccess.ReadWrite,FileShare.None,65536,FileOptions.Asynchronous|FileOptions.DeleteOnClose);
            await release.Download(stream,timeout.Token);
            await AppUpdates.Probe(release.Version,timeout.Token);
            return 0;
        }catch{return 152;}
    }
}
