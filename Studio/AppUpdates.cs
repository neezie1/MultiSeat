using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Studio;

// Program Files remains the entry point. Only regular, unelevated UI launches
// can hand off to a signed per-user build. Never use the cache as a UAC target.
internal static class AppUpdates {
    internal const string Domain="MultiSeat.App.v1";
    static readonly string Parent=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MultiSeat");
    static readonly string Root=Path.Combine(Parent,"Updates");
    static readonly string InstalledExe=Locate();
    static string Locate(){
        try{
            using var machine=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);
            using var key=machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion");
            if(key?.GetValue("ProgramFilesDir") is string path&&Path.IsPathFullyQualified(path))
                return Path.Combine(path,"MultiSeat","MultiSeat.exe");
        }catch{}
        return "";
    }
    static bool IsHere(string path)=>string.Equals(path,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase);
    static string Folder(string version)=>Path.Combine(Root,"app-"+version);
    static string Executable(string version)=>Path.Combine(Folder(version),"MultiSeat.exe");
    static bool Cached=>IsHere(Executable(Release.Current.ToString()));
    internal static bool Managed=>IsHere(InstalledExe)||Cached&&File.Exists(InstalledExe);
    internal static string StablePath=>Cached?InstalledExe:Environment.ProcessPath!;
    static void Plain(string path){
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
    }
    static void Prepare(string path){
        Directory.CreateDirectory(path);
        Plain(path);
    }
    internal static ProcessStartInfo Start(string exe,string[] args){
        var start=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)!};
        foreach(var arg in args)start.ArgumentList.Add(arg);
        return start;
    }
    static Release ReadCurrent(){
        Plain(Parent);Plain(Root);
        string path=Path.Combine(Root,"current.json");
        Plain(path);
        using var stream=File.OpenRead(path);
        if(stream.Length is <=0 or >4096)throw new InvalidDataException();
        var bytes=new byte[stream.Length];
        stream.ReadExactly(bytes);
        return Release.Parse(bytes,domain:Domain);
    }
    static FileStream Verified(Release app){
        Plain(Folder(app.Version));
        var path=Executable(app.Version);
        Plain(path);
        var stream=File.OpenRead(path);
        try{
            if(stream.Length!=app.Size||Convert.ToHexString(SHA256.HashData(stream))!=app.Sha256)
                throw new InvalidDataException();
            return stream;
        }catch{stream.Dispose();throw;}
    }
    internal static bool Redirect(string[] args){
        if(!IsHere(InstalledExe)||Program.Admin||!File.Exists(Path.Combine(Root,"current.json")))return false;
        try{
            var app=ReadCurrent();
            if(!app.Newer)return false;
            using var file=Verified(app);
            using var child=Process.Start(Start(file.Name,args));
            return child!=null&&(!child.WaitForExit(750)||child.ExitCode==0);
        }catch{return false;}
    }
    static FileStream Scratch(string directory)=>new(Path.Combine(directory,Path.GetRandomFileName()),
        FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.Asynchronous|FileOptions.DeleteOnClose);
    static async Task Fetch(string version,Stream package,CancellationToken token,IProgress<long>? progress=null){
        await Release.Fetch($"{Release.Repository}/download/v{version}/MultiSeat-{version}.update",
            package,210000000,token,progress).ConfigureAwait(false);
        package.Position=0;
    }
    // No archive paths. The signed length caps expansion even for a hostile download.
    internal static async Task<byte[]> Unpack(Stream package,Stream output,string version,CancellationToken token,string key=Release.PublicKey){
        var prefix=new byte[4];
        await package.ReadExactlyAsync(prefix,token).ConfigureAwait(false);
        int length=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if(length is <=0 or >4096)throw new InvalidDataException();
        var header=new byte[length];
        await package.ReadExactlyAsync(header,token).ConfigureAwait(false);
        var app=Release.Parse(header,key,Domain);
        if(app.Version!=version)throw new InvalidDataException();
        using var gzip=new GZipStream(package,CompressionMode.Decompress,true);
        var buffer=new byte[65536];
        long remaining=app.Size;
        int n;
        while((n=await gzip.ReadAsync(buffer,token).ConfigureAwait(false))>0){
            if((remaining-=n)<0)throw new InvalidDataException();
            await output.WriteAsync(buffer.AsMemory(0,n),token).ConfigureAwait(false);
        }
        await app.Verify(output,token).ConfigureAwait(false);
        return header;
    }
    internal static async Task Probe(string version,CancellationToken token){
        using var package=Scratch(Path.GetTempPath());
        using var output=Scratch(Path.GetTempPath());
        await Fetch(version,package,token);
        var header=await Unpack(package,output,version,token);
        using var self=File.OpenRead(Environment.ProcessPath!);
        await Release.Parse(header,domain:Domain).Verify(self,token);
    }
    internal static async Task Stage(Release release,CancellationToken token,IProgress<long>? progress=null){
        if(!Managed||Program.Admin||Program.Remote||!release.Newer)throw new InvalidOperationException();
        Prepare(Parent);Prepare(Root);
        using var gate=new FileStream(Path.Combine(Root,"staging.lock"),FileMode.CreateNew,FileAccess.Write,
            FileShare.None,1,FileOptions.DeleteOnClose);
        Release? previous=null;
        try{previous=ReadCurrent();}
        catch(Exception e) when(e is IOException or InvalidDataException or FormatException or System.Text.Json.JsonException or CryptographicException){}
        if(previous!=null){
            var comparison=Version.Parse(previous.Version).CompareTo(Version.Parse(release.Version));
            if(comparison>0)throw new InvalidDataException();
            if(comparison==0){
                try{using var verified=Verified(previous);return;}
                catch(Exception e) when(e is InvalidDataException or IOException){}
            }
        }
        using var package=Scratch(Root);
        await Fetch(release.Version,package,token,progress).ConfigureAwait(false);
        var folder=Folder(release.Version);
        Prepare(folder);
        string? temp=null,marker=null;
        try{
            byte[] header;
            using(var file=new FileStream(Path.Combine(folder,Path.GetRandomFileName()),FileMode.CreateNew,
                FileAccess.ReadWrite,FileShare.None,65536,true)){
                temp=file.Name;
                header=await Unpack(package,file,release.Version,token).ConfigureAwait(false);
                file.Flush(true);
            }
            using(var meta=new FileStream(Path.Combine(Root,Path.GetRandomFileName()),FileMode.CreateNew,FileAccess.Write)){
                marker=meta.Name;
                meta.Write(header);
                meta.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            Plain(Parent);Plain(Root);Plain(folder);
            File.Move(temp,Executable(release.Version),true);
            temp=null;
            File.Move(marker,Path.Combine(Root,"current.json"),true);
            marker=null;
        }finally{
            if(temp!=null)File.Delete(temp);
            if(marker!=null)File.Delete(marker);
        }
    }
    internal static void Clean(){
        if(!Managed||Program.Remote||!Directory.Exists(Root))return;
        try{
            Plain(Parent);Plain(Root);
            foreach(var dir in Directory.EnumerateDirectories(Root,"app-*")){
                string suffix=Path.GetFileName(dir)[4..];
                if(!Version.TryParse(suffix,out var v)||v.Revision>=0||v.Build<0||v.ToString()!=suffix||v>=Release.Current)continue;
                try{
                    Plain(dir);
                    string path=Executable(suffix);
                    if(File.Exists(path)){Plain(path);File.Delete(path);}
                    Directory.Delete(dir,false);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch{}
    }
}
