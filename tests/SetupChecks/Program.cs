using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

// Run against a trusted, unpackaged MultiSeat build. No account or network setup.
internal static class SetupChecks {
    static void Log(string message)=>Console.WriteLine(message);
    // The release directory contains the MSI, manifest, .update and Portable/MultiSeat.exe.
    // Use each supported client build's own parser, pinned key and unpacker. Nothing is launched.
    static async Task CheckRelease(Assembly client,string folder){
        const BindingFlags stat=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        var release=client.GetType("Studio.Release",true);
        var updates=client.GetType("Studio.AppUpdates",true);
        var manifest=File.ReadAllBytes(Path.Combine(folder,"MultiSeat.json"));
        var metadata=release.GetMethod("Parse",stat).Invoke(null,new object[]{manifest,Type.Missing,Type.Missing});
        string version=(string)release.GetProperty("Version").GetValue(metadata);
        string name=(string)release.GetProperty("FileName",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(metadata);
        var verify=release.GetMethod("Verify",BindingFlags.Instance|BindingFlags.NonPublic);
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var msi=File.OpenRead(Path.Combine(folder,name));
        await (Task)verify.Invoke(metadata,new object[]{msi,timeout.Token});
        using var package=File.OpenRead(Path.Combine(folder,$"MultiSeat-{version}.update"));
        using var output=new FileStream(Path.Combine(Path.GetTempPath(),Path.GetRandomFileName()),
            FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose);
        var unpack=updates.GetMethod("Unpack",stat);
        await (Task<byte[]>)unpack.Invoke(null,new object[]{package,output,version,timeout.Token,Type.Missing});
        using var published=File.OpenRead(Path.Combine(folder,"Portable","MultiSeat.exe"));
        output.Position=0;
        if(!System.Security.Cryptography.SHA256.HashData(output).SequenceEqual(System.Security.Cryptography.SHA256.HashData(published)))
            throw new InvalidDataException("Unpacked app differs from published executable.");
        Log($"Client {client.GetName().Version} verified {version} manifest, MSI and signed app package.");
    }

    [STAThread] static int Main(string[] args){
        if(args.Length==3&&args[1]=="--release"){
            CheckRelease(Assembly.LoadFrom(Path.GetFullPath(args[0])),Path.GetFullPath(args[2])).GetAwaiter().GetResult();
            return 0;
        }
        if(args.Length is <1 or >2){
            Console.Error.WriteLine("SetupChecks <path to built MultiSeat.dll> [original 1.11.8 kit ZIP]");
            return 2;
        }
        var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));
        var build=asm.GetName().Version;
        const BindingFlags stat=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        var supply=asm.GetType("Studio.AppInstall",true);
        var dir=Directory.CreateTempSubdirectory("MultiSeatSetupCheck-").FullName;
        try{
            if(args.Length==1){
                // The process list must never aggregate a matching app on a different desktop.
                if(asm.GetType("Studio.UsageSample") is Type usage){
                    using var self=Process.GetCurrentProcess();
                    var read=usage.GetMethod("ReadGroup",stat);
                    Array Group(string name,int session)=>(Array)read.Invoke(null,new object[]{name,session})
                        ??throw new Exception("could not inspect test process");
                    var own=Group(self.ProcessName,self.SessionId);
                    if(!own.Cast<object>().Any(x=>(int)x.GetType().GetProperty("Id").GetValue(x)==self.Id))
                        throw new Exception("local probe missing");
                    if(Group(self.ProcessName,int.MaxValue).Length!=0||
                       Group("MultiSeatMissing-"+Guid.NewGuid().ToString("N"),self.SessionId).Length!=0)
                        throw new Exception("wrong desktop or missing process counted");
                    var sample=usage.GetMethod("Measure",stat);
                    try{
                        var rejected=(Task)sample.Invoke(null,new object[]{self.SessionId,new Func<bool>(()=>false),null,CancellationToken.None});
                        rejected.GetAwaiter().GetResult();
                        throw new Exception("stale session accepted");
                    }catch(OperationCanceledException){}
                    Log("Performance checks passed for session filtering, missing apps and stale sessions");
                }
                var detect=asm.GetType("Studio.Shell").GetMethod("Detect",stat).CreateDelegate<Func<string,int,string>>();
                var fixture=asm.GetType("Studio.Quality").GetMethod("SampleImage",stat).CreateDelegate<Action<string>>();
                var versions=Path.Combine(dir,"Roblox","Versions");
                foreach(int n in new[]{1,10,60}){
                    string expected="";
                    for(int i=0;i<n;i++){
                        var v=Directory.CreateDirectory(Path.Combine(versions,"v"+i)).FullName;
                        string candidate=Path.Combine(v,"RobloxPlayerBeta.exe");
                        if(!File.Exists(candidate))fixture(candidate);
                        File.SetLastWriteTimeUtc(candidate,DateTime.UtcNow.AddMinutes(i-n));
                        expected=candidate;
                    }
                    for(int k=0;k<3;k++)if(detect(dir,0)!=expected)throw new Exception("bad candidate");
                    var elapsed=new double[41];long allocated=GC.GetAllocatedBytesForCurrentThread();
                    for(int k=0;k<elapsed.Length;k++){
                        long now=Stopwatch.GetTimestamp();
                        if(detect(dir,0)!=expected)throw new Exception("wrong candidate");
                        elapsed[k]=Stopwatch.GetElapsedTime(now).TotalMilliseconds;
                    }
                    long bytes=(GC.GetAllocatedBytesForCurrentThread()-allocated)/elapsed.Length;
                    Array.Sort(elapsed);Log($"{build} {n} versions median {elapsed[20]:0.000} ms P95 {elapsed[38]:0.000} ms allocated {bytes} bytes");
                }
                foreach(var child in Directory.GetDirectories(versions)){File.Delete(Path.Combine(child,"RobloxPlayerBeta.exe"));Directory.Delete(child);}
                Directory.Delete(versions);Directory.Delete(Path.GetDirectoryName(versions));Directory.Delete(dir);
                return 0;
            }
            if(args.Length==2){
                var import=supply.GetMethod("ImportZip",stat);
                string zip=Path.GetFullPath(args[1]);
                int Import(string file,CancellationToken token=default,int mask=3)=>((Task<int>)import.Invoke(null,new object[]{file,dir,Array.Empty<string>(),token,mask})).GetAwaiter().GetResult();
                try{Import(zip,new CancellationToken(true));throw new Exception("cancel ignored");}
                catch(OperationCanceledException){Log("cancel OK");}
                string bad=Path.Combine(dir,"broken.zip");
                File.WriteAllText(bad,"truncated");
                try{Import(bad);throw new Exception("truncated accepted");}
                catch(InvalidDataException){Log("truncated ZIP rejected");}
                using(var stream=File.OpenWrite(bad))stream.SetLength(new FileInfo(zip).Length);
                try{Import(bad);throw new Exception("hash ignored");}
                catch(InvalidDataException){Log("same length, wrong SHA-256 rejected");}
                File.Delete(bad);
                if(Directory.EnumerateFileSystemEntries(dir).Any())throw new Exception("wrote on invalid");
                try{Import(zip,mask:0);throw new Exception("invalid request accepted");}
                catch(ArgumentOutOfRangeException){Log("invalid request blocked");}
                var sw=Stopwatch.StartNew();
                if(Import(zip)!=3)throw new Exception("expected both");
                Log("import both "+sw.ElapsedMilliseconds+" ms");
                string rob=Path.Combine(dir,@"MultiSeat\Installers\RobloxPlayerInstaller.exe");
                string rev=Path.Combine(dir,@"Programs\RevolutionMacro\v0.9d-hotfix5\RevolutionMacro.exe");
                string Hash(string f){using var stream=File.OpenRead(f);return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));}
                foreach(var f in new[]{rob,rev}){
                    if(!File.ReadAllText(f+":Zone.Identifier").Contains("ZoneId=3"))throw new Exception("mark missing");
                    if(Hash(f)!=(f==rob?"A0F432191D15B4989ABE3D3ED8601D3932EEB1FBEC47287E7DB3E2DC5756CEA8":"57B68CE2B5DEBB6C7B6BB809803AB9621789DD462FEB31842F2D17663F344251"))throw new Exception("wrong bytes");
                }
                if(Directory.GetFiles(dir,"*",SearchOption.AllDirectories).Length!=2)throw new Exception("extra files");
                Log("both match public binaries and ZoneId 3, no extra files");
                var t0=File.GetLastWriteTimeUtc(rob);var t1=File.GetLastWriteTimeUtc(rev);
                if(Import(zip)!=1||t0!=File.GetLastWriteTimeUtc(rob)||t1!=File.GetLastWriteTimeUtc(rev))throw new Exception("cache failed");
                Log("cache reused and installed Revolution skipped");
                var root=Directory.CreateDirectory(Path.Combine(dir,"Roblox","Versions")).FullName;
                var dummy=Path.Combine(root,"RobloxPlayerBeta.exe");
                asm.GetType("Studio.Quality").GetMethod("SampleImage",stat).Invoke(null,new object[]{dummy});
                File.Delete(rob);
                if(Import(zip)!=0||File.Exists(rob))throw new Exception("installed apps ignored");
                Log("both installed skipped");
                File.Delete(rev);
                if(Import(zip)!=2||File.Exists(rob))throw new Exception("expected only Revolution");
                Log("only missing Revolution added");
                File.Delete(rev);File.Delete(dummy);
                if(Import(zip,mask:2)!=2||File.Exists(rob))throw new Exception("wrong app for macro profile");
                File.Delete(rev);
                if(Import(zip,mask:1)!=1||File.Exists(rev))throw new Exception("wrong app for game profile");
                Log("single-app profiles OK");
                bool Saved()=>(bool)supply.GetMethod("InstallerSaved",stat).Invoke(null,new object[]{dir});
                if(!Saved())throw new Exception("cache missing");
                File.SetLastWriteTimeUtc(rob,DateTime.UtcNow.AddHours(-25));
                if(Saved())throw new Exception("expired cache");
                File.Delete(rob);
                Log("cache age OK");
                foreach(var child in Directory.GetDirectories(dir,"*",SearchOption.AllDirectories).OrderByDescending(x=>x.Length))Directory.Delete(child);
                Directory.Delete(dir);
                return 0;
            }
            return 2;
        }catch(Exception e){
            Console.Error.WriteLine(e);
            Console.Error.WriteLine("Test folder retained at "+dir);
            return 1;
        }
    }
}
