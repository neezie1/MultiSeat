using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

// A connection-scoped flag lets the launcher distinguish a live Macro mode
// viewer from an unrelated remote login or a setting for a future connection.
// It carries no process IDs, app choices, credentials or commands.
internal sealed class MacroSession : IDisposable {
    EventWaitHandle? signal;
    int session;
    static string Key(int id){
        using var me=WindowsIdentity.GetCurrent();
        var user=me.User??throw new InvalidOperationException();
        return $@"Global\MultiSeat.Macro.v1.{user.Value}.{id}";
    }
    internal void Sync(int id,bool active){
        if(!active||id<=0||id==Program.Session){Dispose();return;}
        if(session==id&&signal!=null)return;
        Dispose();
        try{
            var handle=new EventWaitHandle(false,EventResetMode.ManualReset,Key(id),out bool created);
            if(!created){handle.Dispose();return;}
            signal=handle;session=id;handle.Set();
        }catch(Exception){Dispose();}
    }
    internal static bool Active(int id){
        if(id<=0)return false;
        try{
            if(!EventWaitHandle.TryOpenExisting(Key(id),out var handle))return false;
            using(handle)return handle.WaitOne(0);
        }catch(Exception){return false;}
    }
    public void Dispose(){
        if(signal==null)return;
        try{signal.Reset();}catch(Exception){}
        signal.Dispose();signal=null;session=0;
    }
}

public partial class Shell {
    static readonly string[] CleanupChoices=CleanupInventory.Labels;
    string[] sampleCleanup=[];
    string CleanupFile=>Path.Combine(dataFolder,"macro-cleanup.json");
    internal static string[] SafeChoices(string[]? saved){
        if(saved==null||saved.Length>CleanupChoices.Length||saved.Any(s=>!CleanupChoices.Contains(s)))return [];
        return CleanupChoices.Where(saved.Contains).ToArray();
    }
    string[] LoadCleanup(){
        try{
            var file=new FileInfo(CleanupFile);
            if(!file.Exists||file.Length>1024||file.Attributes.HasFlag(FileAttributes.ReparsePoint))return [];
            return SafeChoices(JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(CleanupFile)));
        }catch(Exception){return [];}
    }
    void SaveCleanup(string[] selected){
        Directory.CreateDirectory(dataFolder);
        if(File.GetAttributes(dataFolder).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        if(selected.Length==0){File.Delete(CleanupFile);return;}
        string temp=Path.Combine(dataFolder,Path.GetRandomFileName());
        try{
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                JsonSerializer.Serialize(file,SafeChoices(selected));
            File.Move(temp,CleanupFile,true);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    void CleanupSettings(){
        var current=LoadCleanup();
        var box=new StackPanel{Visibility=Visibility.Collapsed,Margin=new Thickness(0,10,0,14)};
        var toggle=Secondary("Choose apps",()=>{});
        var detail=Row("\uE8BB","Close apps in Macro mode","",toggle);
        var options=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,10,0,10)};
        var message=Label("");
        var missing=Label("");
        var forget=Secondary("Remove missing",()=>{});
        var missingRow=Pair(missing,forget);
        missingRow.Margin=new Thickness(0,0,0,8);
        var draft=current.ToHashSet();
        string[] detected=[];
        int revision=0;
        void Summary(){
            detail.Text=current.Length==0?"No apps selected. Choose apps to close only in Desktop 2.":
                $"{current.Length} saved · Only matching Desktop 2 windows can close.";
        }
        Summary();
        var clear=Secondary("Clear selection",()=>{});
        var refresh=Secondary("Scan again",()=>{});
        var save=ActionButton("Save selection",()=>{},true);
        void Draw(){
            options.Children.Clear();
            message.Text=detected.Length switch{
                0=>"No supported apps found. Open an app under this account and scan again.",
                1=>"1 supported app found for this account.",
                _=>$"{detected.Length} supported apps found for this account."
            };
            foreach(string name in detected){
                var choice=new CheckBox{Content=name,Margin=new Thickness(0,3,8,3),IsChecked=draft.Contains(name)};
                choice.Checked+=(_,_)=>draft.Add(name);
                choice.Unchecked+=(_,_)=>draft.Remove(name);
                options.Children.Add(choice);
            }
            var absent=CleanupChoices.Where(name=>draft.Contains(name)&&!detected.Contains(name)).ToArray();
            missing.Text=absent.Length==0?"":"Selected but not detected · "+string.Join(", ",absent);
            missingRow.Visibility=absent.Length==0?Visibility.Collapsed:Visibility.Visible;
            clear.IsEnabled=save.IsEnabled=detected.Length>0||current.Length>0||draft.Count>0;
        }
        async Task Scan(){
            int request=++revision;
            refresh.IsEnabled=clear.IsEnabled=save.IsEnabled=false;
            message.Text="Checking installed and running apps…";
            missingRow.Visibility=Visibility.Collapsed;
            options.Children.Clear();
            bool Active()=>request==revision&&Panel.IsAncestorOf(box)&&!quitting&&!shutdown;
            try{
                var result=production?await Task.Run(CleanupInventory.Scan):sampleCleanup;
                if(!Active())return;
                detected=SafeChoices(result);
                Draw();
            }catch(Exception){
                if(Active())message.Text="Couldn’t check apps. Scan again to retry.";
            }finally{if(Active())refresh.IsEnabled=true;}
        }
        void Collapse(){
            revision++;
            box.Visibility=Visibility.Collapsed;toggle.Content="Choose apps";
        }
        toggle.Click+=(_,_)=>{
            if(box.Visibility==Visibility.Visible){Collapse();return;}
            current=LoadCleanup();Summary();draft=current.ToHashSet();
            box.Visibility=Visibility.Visible;toggle.Content="Cancel";
            discovery=Scan();
        };
        forget.Click+=(_,_)=>{draft.IntersectWith(detected);Draw();};
        clear.Click+=(_,_)=>{draft.Clear();Draw();};
        refresh.Click+=(_,_)=>{discovery=Scan();};
        box.Children.Add(Pair(message,refresh));
        box.Children.Add(options);
        box.Children.Add(missingRow);
        save.Click+=(_,_)=>{
            if(!current.SequenceEqual(LoadCleanup())){Alert("Saved choices changed. Reopen the picker to refresh.");return;}
            var selected=CleanupChoices.Where(draft.Contains).ToArray();
            try{SaveCleanup(selected);}
            catch{Alert("Could not save the app list. Check access to Local AppData.");return;}
            current=selected;Summary();Collapse();
            Alert(current.Length==0?"Automatic cleanup off.":windowOptions.MacroMode?
                "Saved. Launch apps inside a Macro mode connection to use this list.":"Saved. Enable Macro mode before connecting to use this list.");
        };
        box.Children.Add(Pair(clear,save));Panel.Children.Add(box);
    }
    bool ActiveMacro()=>production&&remote&&Program.Remote&&Program.Session>0&&
        SessionActions.State(Program.Session)==0&&MacroSession.Active(Program.Session);
    string[] LaunchCleanup()=>ActiveMacro()?LoadCleanup():[];
    static string CleanupNotice(string[] selected)=>selected.Length==0?"":
        "\n\nMacro mode will ask these apps to close in Desktop 2 if open:\n"+string.Join(", ",selected)+
        "\n\nSave work first. Apps may stay in the tray.";
    static bool CanClean(string[] confirmed,string[] latest,string label)=>
        CleanupChoices.Contains(label)&&confirmed.Contains(label)&&latest.Contains(label);
    static string[] MatchingWindows(string[] saved,System.Collections.Generic.Dictionary<string,Usage> apps)=>
        saved.Where(name=>CleanupChoices.Contains(name)&&apps.TryGetValue(name,out var usage)&&usage.Window!=null).ToArray();
    async Task<string[]> OpenCleanup(){
        var saved=LaunchCleanup();
        if(saved.Length==0)return [];
        try{
            var snapshot=await Task.Run(()=>SnapshotApps(Program.Session));
            return ActiveMacro()?MatchingWindows(saved,snapshot):[];
        }catch(Exception){return [];}
    }
    void CleanupRow(){
        if(LaunchCleanup().Length==0)return;
        var button=Secondary("Clean up now",()=>{});
        Row("\uE8BB","Macro mode","Check selected apps for open windows in Desktop 2.",button);
        button.Click+=async (_,_)=>{
            if(launching||!ActiveMacro())return;
            int generation=++scanGeneration;
            bool CurrentPage()=>IsLoaded&&generation==scanGeneration&&!quitting&&!shutdown&&!launching&&Panel.IsAncestorOf(button);
            button.IsEnabled=false;
            try{
                var list=await OpenCleanup();
                if(!CurrentPage()||!ActiveMacro())return;
                if(list.Length==0){Alert("No matching windows to close.");return;}
                if(!Confirm("Clean up Desktop 2?","Send close requests now?"+CleanupNotice(list)))return;
                var result=await CleanForLaunch(list,CurrentPage);
                if(CurrentPage())Alert(result.Length>0?result.Trim():"No matching windows to close.");
            }finally{button.IsEnabled=true;}
        };
    }
    async Task<string> CleanForLaunch(string[] confirmed,Func<bool> current){
        if(confirmed.Length==0||!ActiveMacro())return "";
        try{
            var targets=await Task.Run(()=>SnapshotApps(Program.Session));
            int requested=0,skipped=0;
            foreach(string label in confirmed){
                if(!targets.TryGetValue(label,out var usage))continue;
                if(!current()||!ActiveMacro())break;
                if(usage.Window is not {} target||!CanClean(confirmed,LoadCleanup(),label)){skipped++;continue;}
                if(RequestOptionalClose(target,label))requested++;else skipped++;
            }
            if(requested+skipped==0)return "";
            string action=requested==1?"1 close request":$"{requested} close requests";
            return $" Macro mode · {action}, {skipped} skipped.";
        }catch(Exception){return " Cleanup unavailable. No further requests sent.";}
    }
}
