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
    static readonly string[] CleanupChoices={
        "Spotify","Discord","Steam","CurseForge","Epic Games","Telegram","WhatsApp","Twitch",
        "Discord Canary","Discord Development","Discord PTB","Slack","Teams","Zoom",
        "Chrome","Microsoft Edge","Firefox","Brave","Opera","ChatGPT"
    };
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
        var choices=CleanupChoices.Select(name=>new CheckBox{Content=name,Margin=new Thickness(0,3,8,3)}).ToArray();
        foreach(var choice in choices)options.Children.Add(choice);
        void RefreshChoices(){
            detail.Text=current.Length==0?"No apps selected. Choose which apps to close when launching in Desktop 2.":
                $"{current.Length} selected · Only in Desktop 2 when you confirm a launch.";
            foreach(var choice in choices)choice.IsChecked=current.Contains((string)choice.Content);
        }
        RefreshChoices();
        toggle.Click+=(_,_)=>{
            current=LoadCleanup();RefreshChoices();
            bool expand=box.Visibility!=Visibility.Visible;
            box.Visibility=expand?Visibility.Visible:Visibility.Collapsed;
            toggle.Content=expand?"Cancel":"Choose apps";
        };
        box.Children.Add(Label("Pick apps to close under your Windows account. Save work first. Some apps stay in the tray."));
        box.Children.Add(options);
        var clear=Secondary("Clear selection",()=>{foreach(var choice in choices)choice.IsChecked=false;});
        var save=ActionButton("Save selection",()=>{
            var selected=choices.Where(item=>item.IsChecked==true).Select(item=>(string)item.Content).ToArray();
            try{SaveCleanup(selected);}
            catch{Alert("Could not save the app list. Check access to Local AppData.");return;}
            current=selected;RefreshChoices();box.Visibility=Visibility.Collapsed;toggle.Content="Choose apps";
            Alert(current.Length==0?"Automatic cleanup off.":windowOptions.MacroMode?
                "Saved. Launch apps inside a Macro mode connection to use this list.":"Saved. Enable Macro mode before connecting to use this list.");
        },true);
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
    void CleanupRow(){
        var list=LaunchCleanup();
        if(list.Length==0)return;
        var button=Secondary("Clean up now",()=>{});
        Row("\uE8BB","Macro mode",string.Join(", ",list),button);
        button.Click+=async (_,_)=>{
            if(launching||!ActiveMacro()||!Confirm("Clean up Desktop 2?","Send close requests now?"+CleanupNotice(list)))return;
            int generation=++scanGeneration;
            bool CurrentPage()=>IsLoaded&&generation==scanGeneration&&!quitting&&!shutdown&&!launching;
            button.IsEnabled=false;
            try{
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
