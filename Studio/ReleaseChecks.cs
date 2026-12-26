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
        return true;
    }
    internal static int Run(string dir){
        if(!CheckUpdates())return 150;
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
