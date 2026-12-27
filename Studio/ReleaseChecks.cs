using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
namespace Studio;

static class ReleaseChecks {
    static bool CheckUpdates(){
        if(!AppInstall.Allowed(0,new Uri("https://setup.rbxcdn.com/version-1234-RobloxPlayerInstaller.exe"))||
            !AppInstall.Allowed(1,new Uri("https://github.com/nosyliam/revolution-macro/releases/download/v0.9d-hotfix5/RevolutionMacro.exe")))return false;
        foreach(var wrong in new[]{"https://setup.rbxcdn.com.invalid/RobloxPlayerInstaller.exe",
            "https://setup.rbxcdn.com/other.exe","https://github.com/other/releases/download/x/RevolutionMacro.exe",
            "http://setup.rbxcdn.com/RobloxPlayerInstaller.exe","https://user@setup.rbxcdn.com/RobloxPlayerInstaller.exe",
            "https://setup.rbxcdn.com:8000/RobloxPlayerInstaller.exe","https://www.roblox.com/download/client?os=other"}){
            if(AppInstall.Allowed(0,new Uri(wrong))||AppInstall.Allowed(1,new Uri(wrong)))return false;
        }
        using var key=System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        string testKey=Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        byte[] bytes=[1,2,3];
        var release=new Release("65535.9.1",bytes.Length,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),"");
        release=release with{Signature=Convert.ToBase64String(key.SignData(release.Payload(),System.Security.Cryptography.HashAlgorithmName.SHA256))};
        byte[] Json(Release item)=>JsonSerializer.SerializeToUtf8Bytes(item);
        if(!Release.Parse(Json(release),testKey).Newer||(release with{Version=Release.Current.ToString()}).Newer)return false;
        if(Release.Allowed(new Uri("https://github.com.invalid/"))||Release.Allowed(new Uri("https://github.com/other/releases/"))||
           Release.Allowed(new Uri("http://release-assets.githubusercontent.com/"))||!Release.Allowed(new Uri(Release.Repository+"/latest")))return false;
        foreach(var invalid in new[]{release with{Version="1.1.3"},release with{Version="../x"},release with{Size=5},
            release with{Sha256=new string('0',64)},release with{Signature=""}}){
            try{Release.Parse(Json(invalid),testKey);return false;}
            catch(InvalidDataException){}
            catch(System.Security.Cryptography.CryptographicException){}
        }
        try{Release.Parse(Json(release));return false;}catch(InvalidDataException){}
        release.Verify(new MemoryStream(bytes),default).GetAwaiter().GetResult();
        foreach(var wrong in new byte[][]{[1,2],[1,2,4]}){
            try{release.Verify(new MemoryStream(wrong),default).GetAwaiter().GetResult();return false;}
            catch(InvalidDataException){}
        }
        var app=release with{Signature=Convert.ToBase64String(key.SignData(release.Payload(AppUpdates.Domain),System.Security.Cryptography.HashAlgorithmName.SHA256))};
        MemoryStream Package(Release item,byte[] body){
            var package=new MemoryStream();
            byte[] header=Json(item);
            package.Write(BitConverter.GetBytes(header.Length));
            package.Write(header);
            using(var gzip=new System.IO.Compression.GZipStream(package,System.IO.Compression.CompressionMode.Compress,true))
                gzip.Write(body);
            package.Position=0;
            return package;
        }
        using var valid=Package(app,bytes);
        using var output=new MemoryStream();
        var signed=AppUpdates.Unpack(valid,output,app.Version,default,testKey).GetAwaiter().GetResult();
        if(!output.ToArray().SequenceEqual(bytes)||!signed.SequenceEqual(Json(app)))return false;
        bool Reject(Stream package,string version){
            try{AppUpdates.Unpack(package,new MemoryStream(),version,default,testKey).GetAwaiter().GetResult();return false;}
            catch(Exception e) when(e is InvalidDataException or EndOfStreamException){return true;}
        }
        foreach(var bad in new[]{Package(release,bytes),Package(app,[1,2,4]),Package(app,[1,2]),
            Package(app,[1,2,3,4]),new MemoryStream([1,2]),new MemoryStream(BitConverter.GetBytes(4097))})
            if(!Reject(bad,app.Version))return false;
        if(!Reject(Package(app,bytes),"1.0.0"))return false;
        var start=AppUpdates.Start(Environment.ProcessPath!,["--signed-in-apps","3"]);
        return !start.UseShellExecute&&start.ArgumentList.SequenceEqual(new[]{"--signed-in-apps","3"});
    }
    static bool CheckLaunchWait(){
        bool Simulate(Shell.Availability[] states,int cancelAfter,int expectedCalls,bool expected){
            int calls=0,waits=0;
            var result=Shell.WaitForGame(
                ()=>System.Threading.Tasks.Task.FromResult(states[Math.Min(calls++,states.Length-1)]),
                ms=>{waits++;return System.Threading.Tasks.Task.CompletedTask;},
                ()=>waits<cancelAfter).GetAwaiter().GetResult();
            return result==expected&&calls==expectedCalls;
        }
        const Shell.Availability open=Shell.Availability.Open,loading=Shell.Availability.Background;
        return Simulate([open],99,2,true)&&Simulate([loading,open,loading,open,open],99,5,true)&&
            Simulate([open,Shell.Availability.OtherUser],99,2,false)&&Simulate([loading],99,10,false)&&
            Simulate([Shell.Availability.Unknown],99,10,false)&&Simulate([open],2,1,false)&&
            Simulate([open],0,0,false);
    }
    internal static int Run(string dir){
        if(!CheckLaunchWait())return 203;
        if(!CheckUpdates())return 150;
        string broken=Path.Combine(dir,"incomplete-kit.zip");
        try{
            File.WriteAllText(broken,"truncated");
            try{AppInstall.ImportZip(broken,dir,[],new System.Threading.CancellationToken(true),3).GetAwaiter().GetResult();return 199;}
            catch(OperationCanceledException){}
            if(!Program.Admin&&Shell.ValidLocal(broken,"incomplete-kit.zip")){
                try{AppInstall.ImportZip(broken,dir,[],default,3).GetAwaiter().GetResult();return 199;}
                catch(InvalidDataException){}
            }
        }finally{File.Delete(broken);}
        var watch=new AppWatch();
        for(int initial=0;initial<4;initial++)
        for(int next=0;next<4;next++){
            int missing=initial&~next;
            watch.Reset();
            if(watch.Sample(5,initial)!=0||watch.Sample(5,next)!=0||
                watch.Sample(5,next)!=missing||watch.Sample(5,next)!=0)return 70;
            if(watch.Sample(5,initial)!=0||watch.Sample(5,next)!=0||
                watch.Sample(5,next)!=missing)return 71;
            watch.Reset();
            if(watch.Sample(2,initial)!=0||watch.Sample(2,next)!=0||
                watch.Sample(2,null)!=0||watch.Sample(2,next)!=0||
                watch.Sample(4,next)!=0||watch.Sample(4,next)!=0)return 72;
        }
        if(watch.Sample(0,3)!=0||watch.Sample(5,0)!=0||watch.Sample(5,0)!=0)return 73;
        var prefs=new WindowPreferences(true,false,false,true);
        prefs.Save(dir);
        if(WindowPreferences.Load(dir)!=prefs)return 74;
        File.WriteAllText(WindowPreferences.PathFor(dir),"{\"MinimiseToTray\":false,\"OptimizeHidden\":true,\"SaveFrames\":true}");
        if(WindowPreferences.Load(dir)!=new WindowPreferences(false,true,true,false))return 75;
        var old=WindowPreferences.Load(dir);
        WindowPreferences.Change(dir,p=>p with{MacroMode=true,SilentDesktop=true});
        var updated=WindowPreferences.Change(dir,p=>p with{CloseLauncher=false});
        if(updated!=old with{MacroMode=true,SilentDesktop=true,CloseLauncher=false})return 200;
        using(var blocked=WindowPreferences.Lock(dir)){
            try{WindowPreferences.Change(dir,p=>p with{SaveFrames=false});return 201;}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        }
        if(WindowPreferences.Load(dir)!=updated)return 201;
        File.WriteAllText(WindowPreferences.PathFor(dir),"{");
        try{WindowPreferences.Change(dir,p=>p with{MacroMode=true});return 202;}
        catch(JsonException){}
        if(File.ReadAllText(WindowPreferences.PathFor(dir))!="{")return 202;
        old.Save(dir);
        static SeatProfile Parse(string text)=>SeatTemplate.Read(new MemoryStream(Encoding.UTF8.GetBytes(text)));
        foreach(int width in Options.Sizes)
        foreach(bool gpu in new[]{true,false})
        for(int color=0;color<6;color++)
        for(int mask=1;mask<=3;mask++){
            var p=new SeatProfile("Private","Local_Player",color,width,gpu,mask,true);
            string json=SeatTemplate.Encode(p);
            if(json.Contains("Private")||json.Contains("Local_Player")||json.Contains("Clipboard")||json.Contains("Account"))return 76;
            var copy=Parse(json);
            if(copy!=p with{Name="Imported profile",Account="",ShareClipboard=false})return 77;
        }
        var good=SeatTemplate.Encode(Profiles.Default(new()).Active);
        foreach(string input in new[]{"","null","{}",good+good,good+new string(' ',2049),
            good.Replace("1280","1921"),good.Replace("\"Format\":1","\"Format\":9"),
            good.Replace("\"Apps\":3","\"Apps\":4"),good.Replace("\"Color\":0","\"Color\":6"),
            good.Replace("\"Hardware\":true,",""),good.Replace("{","{\"Width\":1280,"),
            good.Replace("{","{\"Account\":\"Someone\","),good.Replace("{","{\"ShareClipboard\":true,"),
            good.Replace("{","{\"Path\":\"app.exe\",")}){
            try{Parse(input);return 78;}catch(Exception e) when(e is JsonException or InvalidDataException){}
        }
        return 0;
    }
}
