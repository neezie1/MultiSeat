using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace Studio;

// Only these names may participate in cleanup. Evidence from disk is never
// used as a launch command or as permission to close a process.
internal static class CleanupInventory {
    sealed record App(string Label,string Process,string Folder,string? Package=null);
    static readonly App[] Catalog=[
        new("Spotify","spotify","Spotify","SpotifyAB.SpotifyMusic_zpdnekdrzrea0"),
        new("Discord","discord","Discord"),
        new("Steam","steam","Steam"),
        new("CurseForge","curseforge",@"Programs\CurseForge Windows"),
        new("Epic Games","epicgameslauncher",@"Epic Games\Launcher"),
        new("Telegram","telegram","Telegram Desktop","TelegramMessengerLLP.TelegramDesktop_t4vj0pshhgkwm"),
        new("WhatsApp","whatsapp","WhatsApp","5319275A.WhatsAppDesktop_cv1g1gvanyjgm"),
        new("Twitch","twitch","Twitch"),
        new("Discord Canary","discordcanary","DiscordCanary"),
        new("Discord Development","discorddevelopment","DiscordDevelopment"),
        new("Discord PTB","discordptb","DiscordPTB"),
        new("Slack","slack","slack","91750D7E.Slack_8she8kybcnzg4"),
        new("Teams","teams",@"Microsoft\Teams\current","MSTeams_8wekyb3d8bbwe"),
        new("Zoom","zoom",@"Zoom\bin"),
        new("Chrome","chrome",@"Google\Chrome\Application"),
        new("Microsoft Edge","msedge",@"Microsoft\Edge\Application"),
        new("Firefox","firefox","Mozilla Firefox","Mozilla.Firefox_n80bbvh6b1yt2"),
        new("Brave","brave",@"BraveSoftware\Brave-Browser\Application"),
        new("Opera","opera","Opera"),
        new("ChatGPT","chatgpt",@"Programs\ChatGPT","OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0")
    ];
    static readonly Dictionary<string,string> Names=Catalog.ToDictionary(a=>a.Process,a=>a.Label,StringComparer.OrdinalIgnoreCase);
    static CleanupInventory(){Names.Add("ms-teams","Teams");}
    internal static string[] Labels=>Catalog.Select(a=>a.Label).ToArray();
    internal static string? Label(string process)=>Names.GetValueOrDefault(process);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagesByPackageFamily(string family,ref uint count,IntPtr names,ref uint length,IntPtr buffer);
    static bool Registered(string family){
        uint count=0,length=0;
        int result=GetPackagesByPackageFamily(family,ref count,IntPtr.Zero,ref length,IntPtr.Zero);
        return result==122&&count>0&&length>0;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool QueryFullProcessImageNameW(IntPtr process,int flags,StringBuilder path,ref int size);
    internal static bool ProductMatches(string label,string? product)=>label!="ChatGPT"||
        string.Equals(product,"ChatGPT",StringComparison.OrdinalIgnoreCase);
    // The Codex desktop app can also be named ChatGPT.exe. Fail closed
    // when a 32-bit viewer cannot read the product of a 64-bit process.
    internal static string? RunningLabel(Process process){
        string? label=Label(process.ProcessName);
        if(label!="ChatGPT")return label;
        try{
            int size=2048;
            var path=new StringBuilder(size);
            if(QueryFullProcessImageNameW(process.Handle,0,path,ref size)&&
                ProductMatches(label,FileVersionInfo.GetVersionInfo(path.ToString()).ProductName))return label;
        }catch(Exception){}
        return null;
    }
    internal static string? FileLabel(string? raw){
        if(string.IsNullOrWhiteSpace(raw))return null;
        try{
            string value=raw.Trim();
            int comma=value.LastIndexOf(',');
            if(comma>0&&int.TryParse(value.AsSpan(comma+1),out _))value=value[..comma].TrimEnd();
            string path=value.Trim('"');
            if(!string.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase))return null;
            var label=Label(Path.GetFileNameWithoutExtension(path));
            if(label==null||!Shell.ExecutableFile(path,Path.GetFileName(path)))return null;
            return label!="ChatGPT"||ProductMatches(label,FileVersionInfo.GetVersionInfo(path).ProductName)?label:null;
        }catch(Exception){return null;}
    }
    static void AddFile(HashSet<string> found,string? path){
        if(FileLabel(path) is {} label)found.Add(label);
    }
    internal static void SearchFolders(HashSet<string> found,IEnumerable<string> roots){
        foreach(string root in roots.Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase)){
            foreach(var app in Catalog){
                if(found.Contains(app.Label))continue;
                try{
                    var dir=Path.Combine(root,app.Folder);
                    if(!Directory.Exists(dir)||File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))continue;
                    string file=app.Process+".exe";
                    AddFile(found,Path.Combine(dir,file));
                    if(app.Process=="epicgameslauncher"){
                        foreach(string arch in new[]{"Win32","Win64"})AddFile(found,Path.Combine(dir,"Portal","Binaries",arch,file));
                    }
                    if(found.Contains(app.Label))continue;
                    if(app.Process.StartsWith("discord",StringComparison.Ordinal)||app.Process is "slack" or "whatsapp" or "twitch"){
                        foreach(string version in Directory.EnumerateDirectories(dir,"app-*").Take(32)){
                            AddFile(found,Path.Combine(version,file));
                            if(found.Contains(app.Label))break;
                        }
                    }
                }catch(Exception){}
            }
        }
    }
    static void SearchRegistry(HashSet<string> found,RegistryHive hive,RegistryView view){
        try{
            using var root=RegistryKey.OpenBaseKey(hive,view);
            const string prefix=@"SOFTWARE\Microsoft\Windows\CurrentVersion\";
            using var paths=root.OpenSubKey(prefix+"App Paths");
            if(paths!=null)foreach(var name in Names.Keys){
                using var key=paths.OpenSubKey(name+".exe");
                AddFile(found,key?.GetValue("") as string);
            }
            using var uninstall=root.OpenSubKey(prefix+"Uninstall");
            if(uninstall==null)return;
            foreach(var id in uninstall.GetSubKeyNames()){
                try{
                    using var key=uninstall.OpenSubKey(id);
                    AddFile(found,key?.GetValue("DisplayIcon") as string);
                }catch(Exception){}
            }
        }catch(Exception){}
    }
    internal static string[] Scan(){
        var found=new HashSet<string>();
        using var identity=WindowsIdentity.GetCurrent();
        if(identity.User is {} user){
            foreach(var p in Process.GetProcesses()){
                using(p)try{
                    if(Label(p.ProcessName)==null||p.SessionId<=0||!MacroGuard.SameUser(p.Id,user))continue;
                    if(RunningLabel(p) is {} label)found.Add(label);
                }catch(Exception){}
            }
        }
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        SearchFolders(found,[local,Path.Combine(local,"Programs"),Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetEnvironmentVariable("ProgramW6432")??Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)]);
        foreach(var view in new[]{RegistryView.Registry32,RegistryView.Registry64}){
            SearchRegistry(found,RegistryHive.LocalMachine,view);
            SearchRegistry(found,RegistryHive.CurrentUser,view);
        }
        foreach(var app in Catalog){
            if(app.Package==null||found.Contains(app.Label))continue;
            try{if(Registered(app.Package))found.Add(app.Label);}catch(EntryPointNotFoundException){}
        }
        return Labels.Where(found.Contains).ToArray();
    }
}
