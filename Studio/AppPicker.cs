using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Studio;

// Catalog labels retain compatibility with existing selections. Every other
// app is bound to a local executable, never a window title or registry command.
internal static partial class CleanupInventory {
    internal const string Prefix="exe|";
    internal static readonly StringComparer Compare=StringComparer.OrdinalIgnoreCase;
    internal sealed record Entry(string Key,string Name,string Source,bool Running=false){
        internal ImageSource? Icon{get;init;}
        internal bool OnSecond{get;init;}
        internal bool Elsewhere{get;init;}
        internal long SecondBytes{get;init;}
        internal string Location=>OnSecond?(Elsewhere?"Both desktops":"Desktop 2"):
            Running?(Elsewhere?"Other desktop":"Running"):Source;
        internal string File=>Key.StartsWith(Prefix,StringComparison.Ordinal)?Key[Prefix.Length..]:"";
    }
    static readonly string[] Reserved=[
        "multiseat","roblox","revolutionmacro","revolution macro","bloxstrap","fishstrap","codex",
        "explorer.exe","svchost","runtimebroker","searchhost","applicationframehost","sihost.exe",
        "shellexperiencehost","startmenuexperiencehost","textinputhost","taskmgr.exe","systemsettings",
        "winlogon","lsass.exe","csrss.exe","dwm.exe","conhost.exe","dllhost.exe","ctfmon","windows terminal",
        "windowsterminal","powershell","pwsh.exe","cmd.exe","wscript.exe","cscript.exe","rundll32","msiexec",
        "securityhealth","security center","defender","antivirus","antimalware","msmpeng","smartscreen",
        "malwarebytes","mcafee","avast","kaspersky","norton","bitdefender","crowdstrike","sentinelone",
        "family safety","parental control","wpcmon","screen time","authenticator","credential",
        "screenreader","narrator","magnify","nvda.exe","osk.exe","tabtip","autohotkey","inputhost",
        "installer","uninstall","unins0","setup.exe","update.exe","updater.exe","crashpad","webview2",
        "steamwebhelper","service.exe","driver.exe","mstsc","tightvnc","tvnserver","tvnviewer","asterctl"
    ];
    // Extract local resources on the scan worker and freeze for WPF.
    static ImageSource? SmallIcon(string path){
        try{
            if(path.Length==0)return null;
            using var icon=System.Drawing.Icon.ExtractIcon(path,0,24);
            if(icon==null)return null;
            var image=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,System.Windows.Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(20,20));
            image.Freeze();
            return image;
        }catch(Exception){return null;}
    }
    static readonly string WindowsFolder=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    static bool Blocked(string text)=>Reserved.Any(word=>text.Contains(word,StringComparison.OrdinalIgnoreCase));
    static bool PlainText(string text)=>!text.Any(c=>char.IsControl(c)||
        char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format);
    internal static bool AllowedPath(string path){
        try{
            if(path.Length is <7 or >1024||path[1]!=':'||path[2]!='\\'||!char.IsAsciiLetter(path[0])||
               !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||path.IndexOf(':',2)>=0||
               path.IndexOfAny(['"','|','?','*','<','>','/'])>=0||!PlainText(path)||
               !Compare.Equals(Path.GetFullPath(path),path)||path.StartsWith(WindowsFolder+"\\",StringComparison.OrdinalIgnoreCase)||
               path.Contains(@"\Windows\",StringComparison.OrdinalIgnoreCase)||
               path.Contains(@"\System32\",StringComparison.OrdinalIgnoreCase)||
               path.Contains(@"\SysWOW64\",StringComparison.OrdinalIgnoreCase)||
               path.Contains(@"\Temp\",StringComparison.OrdinalIgnoreCase))return false;
            var stem=Path.GetFileNameWithoutExtension(path);
            return !string.IsNullOrWhiteSpace(stem)&&Label(stem)==null&&!Blocked(Path.GetFileName(path));
        }catch(Exception){return false;}
    }
    internal static bool Choice(string? key)=>key!=null&&(Names.ContainsValue(key)||
        key.StartsWith(Prefix,StringComparison.Ordinal)&&AllowedPath(key[Prefix.Length..]));
    internal static string Display(string key)=>key.StartsWith(Prefix,StringComparison.Ordinal)?
        Path.GetFileName(key[Prefix.Length..]):key;
    static string CleanName(string? text,string fallback)=>!string.IsNullOrWhiteSpace(text)&&text.Length<=100&&
        PlainText(text)?text.Trim():fallback;
    internal static Entry? Identify(string path,string source,string? title=null){
        try{
            if(!AllowedPath(path)||!Shell.ValidLocal(path,Path.GetFileName(path)))return null;
            using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
            if(input.Length<512)return null;
            var headers=new PEHeaders(input);
            if(!headers.IsExe||headers.IsDll||headers.PEHeader?.Subsystem!=Subsystem.WindowsGui||
                headers.SectionHeaders.Length==0)return null;
            var info=FileVersionInfo.GetVersionInfo(path);
            if(Blocked($"{info.OriginalFilename} {info.ProductName} {info.FileDescription} {info.CompanyName}")||
                info.ProductName?.Contains("Windows® Operating System",StringComparison.OrdinalIgnoreCase)==true)return null;
            var name=CleanName(title,CleanName(info.FileDescription,Path.GetFileNameWithoutExtension(path)));
            return new(Prefix+path,name,source);
        }catch(Exception){return null;}
    }

    [DllImport("kernel32.dll",EntryPoint="OpenProcess")]
    static extern SafeProcessHandle OpenLimited(uint access,bool inherit,int pid);
    internal static string? ImagePath(Process process){
        try{
            using var handle=OpenLimited(0x1000,false,process.Id);
            if(handle.IsInvalid)return null;
            int len=1024;
            var path=new StringBuilder(len);
            return QueryFullProcessImageNameW(handle.DangerousGetHandle(),0,path,ref len)?path.ToString():null;
        }catch(Exception){return null;}
    }
    internal static string? LiveKey(Process p){
        var label=RunningLabel(p);
        if(label!=null)return label;
        if(Label(p.ProcessName)!=null)return null;
        var path=ImagePath(p);
        return path==null?null:Identify(path,"Running")?.Key;
    }
    // Ask Windows for Start menu targets. Never execute or resolve shortcut arguments.
    static void StartApps(Action<string,string?> add,CancellationToken token){
        object? shell=null,folder=null,items=null;
        static void Free(object? item){
            if(item!=null&&Marshal.IsComObject(item))Marshal.ReleaseComObject(item);
        }
        try{
            var type=Type.GetTypeFromProgID("Shell.Application");
            if(type==null)return;
            shell=Activator.CreateInstance(type);
            if(shell==null)return;
            folder=((dynamic)shell).NameSpace("shell:AppsFolder");
            if(folder==null)return;
            items=((dynamic)folder).Items();
            if(items==null)return;
            int count=Math.Min(4096,(int)((dynamic)items).Count);
            for(int i=0;i<count&&!token.IsCancellationRequested;i++){
                object? item=null;
                try{
                    item=((dynamic)items).Item(i);
                    if(item!=null&&((dynamic)item).ExtendedProperty("System.Link.TargetParsingPath") is string path)
                        add(path,((dynamic)item).Name as string);
                }catch(Exception){}finally{Free(item);}
            }
        }catch(Exception){}finally{Free(items);Free(folder);Free(shell);}
    }
    static void AppPaths(Action<string> add,CancellationToken token){
        foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})
        foreach(var view in new[]{RegistryView.Registry32,RegistryView.Registry64}){
            try{
                using var root=RegistryKey.OpenBaseKey(hive,view);
                using var apps=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths");
                if(apps==null)continue;
                foreach(string name in apps.GetSubKeyNames().Take(2048)){
                    if(token.IsCancellationRequested)return;
                    try{
                        using var entry=apps.OpenSubKey(name);
                        if(entry?.GetValue("") is string path)add(path.Trim().Trim('"'));
                    }catch(Exception){}
                }
            }catch(Exception){}
        }
    }
    // Only charge processes in the active second session to its memory figure.
    // Other sessions can explain a running badge but can never become close targets.
    internal sealed class Activity {
        internal bool Second,Other;
        internal long Bytes;
        internal void Record(int session,int child,long bytes){
            if(session<=0)return;
            if(session!=child){Other=true;return;}
            Second=true;
            if(bytes>0)Bytes+=bytes;
        }
        internal Entry Apply(Entry value)=>value with{Running=Second||Other,OnSecond=Second,Elsewhere=Other,SecondBytes=Bytes};
    }
    internal static Entry[] ScanAll(string[] saved)=>ScanPicker(saved,default);
    internal static Entry[] ScanPicker(string[] saved,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var entries=new Dictionary<string,Entry>(Compare);
        var checkedFiles=new HashSet<string>(Compare);
        var live=new Dictionary<string,Activity>(Compare);
        int child=Program.Remote?Program.Session:Program.Child;
        void Observe(string key,Process p){
            if(!live.TryGetValue(key,out var activity))live[key]=activity=new Activity();
            long bytes=0;
            if(child==p.SessionId)try{bytes=p.PrivateMemorySize64;}catch(System.ComponentModel.Win32Exception){}
            activity.Record(p.SessionId,child,bytes);
        }
        var icons=new Dictionary<string,string>(Compare);
        void Add(string path,string source,string? name=null){
            if(path.Length<7||path[1]!=':'||path[2]!='\\'||!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||!checkedFiles.Add(path))return;
            if(Label(Path.GetFileNameWithoutExtension(path)) is {} known){
                if(!icons.ContainsKey(known)&&FileLabel(path)==known){
                    entries.TryAdd(known,new(known,known,source));
                    icons[known]=path;
                }
                return;
            }
            if(Identify(path,source,name) is {} app)entries[app.Key]=app;
        }
        foreach(var label in ScanInstalled())entries[label]=new(label,label,"Installed");
        token.ThrowIfCancellationRequested();
        StartApps((path,name)=>Add(path,"Start menu",name),token);
        token.ThrowIfCancellationRequested();
        AppPaths(path=>Add(path,"Installed"),token);
        token.ThrowIfCancellationRequested();
        foreach(var key in saved)if(key.StartsWith(Prefix,StringComparison.Ordinal))Add(key[Prefix.Length..],"Added");
        using var me=WindowsIdentity.GetCurrent();
        if(me.User is {} user)foreach(var p in Process.GetProcesses()){
            using(p)try{
                if(token.IsCancellationRequested||p.SessionId<=0||!MacroGuard.SameUser(p.Id,user))continue;
                if(RunningLabel(p) is {} label){
                    entries.TryAdd(label,new(label,label,"Running"));
                    if(!icons.ContainsKey(label)&&ImagePath(p) is {} knownPath&&FileLabel(knownPath)==label)
                        icons[label]=knownPath;
                    Observe(label,p);continue;
                }
                if(ImagePath(p) is not {} path)continue;
                var key=Prefix+path;
                Observe(key,p);
                if(!entries.ContainsKey(key)&&p.MainWindowHandle!=0)Add(path,"Running");
            }catch(Exception){}
        }
        token.ThrowIfCancellationRequested();
        return entries.Values.Select(e=>live.TryGetValue(e.Key,out var activity)?activity.Apply(e):e)
            .Select(e=>{
                token.ThrowIfCancellationRequested();
                return e with{Icon=SmallIcon(icons.GetValueOrDefault(e.Key)??e.File)};
            })
            .OrderByDescending(e=>e.OnSecond).ThenByDescending(e=>e.SecondBytes)
            .ThenByDescending(e=>e.Running).ThenBy(e=>e.Name,Compare).ToArray();
    }
}
