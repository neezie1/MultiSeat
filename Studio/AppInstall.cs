using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

// Only publisher downloads or a verified release kit supply files. Nothing in this
// directory is used for MultiSeat updates or requests administrative access.
internal static partial class AppInstall {
    const string RevVersion="v0.9d-hotfix5";
    const string RevHash="57B68CE2B5DEBB6C7B6BB809803AB9621789DD462FEB31842F2D17663F344251";
    const string RevURL="https://github.com/nosyliam/revolution-macro/releases/download/"+RevVersion+"/RevolutionMacro.exe";
    const string RobloxURL="https://www.roblox.com/download/client?os=win";
    internal static string Name(int index)=>index switch{
        0=>"RobloxPlayerInstaller.exe",1=>"RevolutionMacro.exe",_=>throw new ArgumentOutOfRangeException(nameof(index))};
    internal static bool Allowed(int index,Uri uri){
        if(!uri.IsAbsoluteUri||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo!=""||uri.Fragment!="")return false;
        return index switch{
            0=>uri.AbsoluteUri==RobloxURL||uri.Host=="setup.rbxcdn.com"&&
                System.Text.RegularExpressions.Regex.IsMatch(uri.AbsolutePath,@"^/(version-[a-fA-F0-9]+-)?RobloxPlayerInstaller\.exe$"),
            1=>uri.AbsoluteUri==RevURL||uri.Host=="release-assets.githubusercontent.com",
            _=>false
        };
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct TrustFile {
        internal uint Size;
        [MarshalAs(UnmanagedType.LPWStr)]internal string Path;
        internal IntPtr Handle,Subject;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct TrustData {
        internal uint Size;
        internal IntPtr Policy,Client;
        internal uint UI,Revocation,Choice;
        internal IntPtr File;
        internal uint Action;
        internal IntPtr State,URL;
        internal uint Flags,Context;
        internal IntPtr Settings;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern int WinVerifyTrust(IntPtr window,ref Guid policy,ref TrustData data);
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr provider,uint index,bool counterSigner,uint counterIndex);
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern IntPtr WTHelperGetProvCertFromChain(IntPtr signer,uint index);
    [StructLayout(LayoutKind.Sequential)]
    struct ProviderCertificate {internal uint Size;internal IntPtr Context;}
    static bool Trusted(string path,string pin){
        var policy=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        var file=new TrustFile{Size=(uint)Marshal.SizeOf<TrustFile>(),Path=path};
        var ptr=Marshal.AllocHGlobal((int)file.Size);
        try{
            Marshal.StructureToPtr(file,ptr,false);
            // WTD_UI_NONE, WTD_CHOICE_FILE, WTD_STATEACTION_VERIFY, chain except root.
            var data=new TrustData{Size=(uint)Marshal.SizeOf<TrustData>(),UI=2,Choice=1,File=ptr,Action=1,Flags=0x80};
            try{
                if(WinVerifyTrust(new IntPtr(-1),ref policy,ref data)!=0||data.State==IntPtr.Zero)return false;
                // Pin the leaf of the chain that Windows actually validated.
                var provider=WTHelperProvDataFromStateData(data.State);
                if(provider==IntPtr.Zero)return false;
                var signer=WTHelperGetProvSignerFromChain(provider,0,false,0);
                if(signer==IntPtr.Zero)return false;
                var leaf=WTHelperGetProvCertFromChain(signer,0);
                if(leaf==IntPtr.Zero)return false;
                var cert=Marshal.PtrToStructure<ProviderCertificate>(leaf);
                if(cert.Size<Marshal.SizeOf<ProviderCertificate>()||cert.Context==IntPtr.Zero)return false;
                using var verified=new X509Certificate2(cert.Context);
                return verified.GetCertHashString(HashAlgorithmName.SHA256)==pin;
            }
            finally{data.Action=2;WinVerifyTrust(new IntPtr(-1),ref policy,ref data);}
        }finally{Marshal.DestroyStructure<TrustFile>(ptr);Marshal.FreeHGlobal(ptr);}
    }
    internal static void Verify(int index,string path){
        using var locked=File.OpenRead(path);
        if(!Shell.ExecutableFile(path,Name(index))||locked.Length is <=0 or >200000000)throw new InvalidDataException();
        if(index==1&&Convert.ToHexString(SHA256.HashData(locked))!=RevHash)throw new InvalidDataException();
        string pin=index==0?"C647A6E575CF5135E6020975E3407728C13ACBAE354C7F981290A7FFC58140D9":
            "8FB8B63D45354420084152077D18E7D0530944634C8DD10C94E52F9CB3126AD8";
        if(!Trusted(path,pin)||
            index==0&&FileVersionInfo.GetVersionInfo(path).ProductName!="Roblox Bootstrapper")throw new InvalidDataException();
    }
    static string Child(string parent,string name){
        string path=Path.Combine(parent,name);
        Directory.CreateDirectory(path);
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        return path;
    }
    // A display hint only. PrepareCore always verifies before use, including cache hits.
    internal static bool InstallerSaved(string local){
        try{
            var file=Path.Combine(local,"MultiSeat","Installers",Name(0));
            return Shell.ValidLocal(file,Name(0))&&File.GetLastWriteTimeUtc(file)>DateTime.UtcNow.AddDays(-1)
                &&new FileInfo(file).Length is >=512 and <=50000000&&Shell.ExecutableFile(file,Name(0))
                &&FileVersionInfo.GetVersionInfo(file).ProductName=="Roblox Bootstrapper";
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException){return false;}
    }
    internal static Task<string> Prepare(int index,string local,IProgress<long>? progress,CancellationToken token)=>
        PrepareCore(index,local,progress,token,null);
    static async Task<string> PrepareCore(int index,string local,IProgress<long>? progress,CancellationToken token,Stream? source){
        string file=Name(index);
        token.ThrowIfCancellationRequested();
        if(Program.Admin||!Path.IsPathFullyQualified(local)||File.GetAttributes(local).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException();
        var cache=Child(Child(local,"MultiSeat"),"Installers");
        var destination=index==0?cache:Child(Child(Child(local,"Programs"),"RevolutionMacro"),RevVersion);
        string final=Path.Combine(destination,file);
        if(File.Exists(final)&&(index==1||File.GetLastWriteTimeUtc(final)>DateTime.UtcNow.AddDays(-1))){
            try{Verify(index,final);return final;}
            catch(Exception e) when(index==0&&(e is InvalidDataException or CryptographicException)){}
        }
        string scratch=Child(cache,Guid.NewGuid().ToString("N"));
        string tmp=Path.Combine(scratch,file);
        try{
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)){
                if(source!=null)await source.CopyToAsync(output,65536,token).ConfigureAwait(false);
                else await Release.FetchChecked(index==0?RobloxURL:RevURL,output,index==0?50000000:200000000,token,
                    uri=>Allowed(index,uri),progress).ConfigureAwait(false);
                output.Flush(true);
            }
            File.WriteAllText(tmp+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n");
            Verify(index,tmp);
            token.ThrowIfCancellationRequested();
            if(File.GetAttributes(destination).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
            File.Move(tmp,final,index==0);
            return final;
        }finally{
            try{File.Delete(tmp);Directory.Delete(scratch,false);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
