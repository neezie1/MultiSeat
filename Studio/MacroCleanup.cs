using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Automation;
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
    const int MaxChoices=128;
    internal static string[] SafeChoices(string[]? saved){
        if(saved==null||saved.Length>MaxChoices||saved.Any(s=>!CleanupInventory.Choice(s)))return [];
        return CleanupChoices.Where(saved.Contains).Concat(saved.Where(key=>key.StartsWith(CleanupInventory.Prefix,StringComparison.Ordinal))
            .Distinct(CleanupInventory.Compare).OrderBy(x=>x,CleanupInventory.Compare)).ToArray();
    }
    string[] LoadCleanup(){
        try{
            var file=new FileInfo(CleanupFile);
            if(!file.Exists||file.Length>1048576||file.Attributes.HasFlag(FileAttributes.ReparsePoint))return [];
            return SafeChoices(JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(CleanupFile)));
        }catch(Exception){return [];}
    }
    void SaveCleanup(string[] selected){
        Directory.CreateDirectory(dataFolder);
        if(File.GetAttributes(dataFolder).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        if(!SafeChoices(selected).SequenceEqual(selected))throw new InvalidDataException();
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
        var message=Label("");
        var missing=Label("");
        var forget=Secondary("Remove missing",()=>{});
        var missingRow=Pair(missing,forget);
        missingRow.Margin=new Thickness(0,0,0,8);
        var draft=current.ToHashSet(CleanupInventory.Compare);
        var detected=new List<CleanupInventory.Entry>();
        var search=new TextBox{MinHeight=36,VerticalContentAlignment=VerticalAlignment.Center,MaxLength=96,
            ToolTip="Search app name or executable",Margin=new Thickness(0,0,8,0)};
        AutomationProperties.SetName(search,"Search apps");
        var tabs=new ComboBox{ItemsSource=new[]{"All apps","Running","Selected"},SelectedIndex=0,
            MinWidth=124,MinHeight=36,VerticalContentAlignment=VerticalAlignment.Center};
        AutomationProperties.SetName(tabs,"Filter apps");
        var options=new StackPanel();
        var list=new ScrollViewer{Content=options,MaxHeight=260,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,6,0,8)};
        var counter=Label("");
        var clear=Secondary("Clear selection",()=>{});
        var refresh=Secondary("Scan again",()=>{});
        var browse=Secondary("Browse…",()=>{});
        var save=ActionButton("Save selection",()=>{},true);
        int revision=0;
        bool scanning=false;
        void Summary(){
            detail.Text=current.Length==0?"Choose apps to close on Desktop 2 before launching.":$"{current.Length} selected · Desktop 2 only";
        }
        Summary();
        void Counts(){
            counter.Text=$"{draft.Count} selected";
            clear.IsEnabled=!scanning&&draft.Count>0;
            save.IsEnabled=!scanning&&(detected.Count>0||current.Length>0||draft.Count>0);
        }
        void Draw(){
            if(scanning)return;
            options.Children.Clear();
            string query=search.Text.Trim();
            var shown=detected.Where(e=>(tabs.SelectedIndex switch{1=>e.Running,2=>draft.Contains(e.Key),_=>true})&&
                (e.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||
                 CleanupInventory.Display(e.Key).Contains(query,StringComparison.OrdinalIgnoreCase))).ToArray();
            message.Text=detected.Count==0?"No eligible apps found. Browse for a desktop app.":
                $"{shown.Length} of {detected.Count} apps · {detected.Count(a=>a.Running)} running";
            foreach(var item in shown){
                var caption=Text(item.Name,14,"Heading",true);
                caption.TextTrimming=TextTrimming.CharacterEllipsis;
                var itemInfo=new StackPanel();
                itemInfo.Children.Add(caption);
                if(item.File.Length>0){
                    var path=Text(item.File,12,"Body");
                    path.TextTrimming=TextTrimming.CharacterEllipsis;
                    itemInfo.Children.Add(path);
                }
                var choice=new CheckBox{Content=item.File.Length==0?(object)item.Name:itemInfo,
                    Margin=new Thickness(0,4,8,4),IsChecked=draft.Contains(item.Key),
                    ToolTip=item.File.Length==0?item.Name:item.File};
                AutomationProperties.SetName(choice,item.Name+" · "+CleanupInventory.Display(item.Key));
                choice.Checked+=(_,_)=>{
                    if(draft.Count>=MaxChoices){choice.IsChecked=false;Alert("Choose up to 128 apps.");return;}
                    draft.Add(item.Key);Counts();
                };
                choice.Unchecked+=(_,_)=>{
                    draft.Remove(item.Key);Counts();
                    if(tabs.SelectedIndex==2)Draw();
                };
                var mark=new Border{Width=24,Height=24,CornerRadius=new CornerRadius(6),Margin=new Thickness(0,0,10,0),
                    VerticalAlignment=VerticalAlignment.Center,Background=Graphic.Ink("F5F7FB")};
                if(item.Icon!=null)mark.Child=new Image{Source=item.Icon,Width=20,Height=20};
                else{
                    var initial=Text(System.Globalization.StringInfo.GetNextTextElement(item.Name).ToUpperInvariant(),12,"Heading",true);
                    initial.VerticalAlignment=VerticalAlignment.Center;initial.HorizontalAlignment=HorizontalAlignment.Center;
                    mark.Child=initial;
                }
                mark.MouseLeftButtonUp+=(_,_)=>choice.IsChecked=choice.IsChecked!=true;
                var status=Text(item.Running?"Running":item.Source,12,item.Running?"096542":"Body");
                status.VerticalAlignment=VerticalAlignment.Center;
                var line=new DockPanel();
                line.Children.Add(mark);line.Children.Add(Pair(choice,status));
                options.Children.Add(new Border{Child=line,Padding=new Thickness(4,3,10,3),
                    BorderBrush=Graphic.Ink("Border"),BorderThickness=new Thickness(0,0,0,1)});
            }
            if(shown.Length==0&&detected.Count>0)options.Children.Add(Label("No matches. Try another filter or search."));
            var present=detected.Select(e=>e.Key).ToHashSet(CleanupInventory.Compare);
            var absent=SafeChoices(draft.ToArray()).Where(name=>!present.Contains(name)).Select(CleanupInventory.Display).ToArray();
            missing.Text=absent.Length==0?"":"Selected but not detected · "+string.Join(", ",absent.Take(4))+
                (absent.Length>4?$" and {absent.Length-4} more":"");
            missingRow.Visibility=absent.Length==0?Visibility.Collapsed:Visibility.Visible;
            Counts();
        }
        async Task Scan(){
            int request=++revision;
            scanning=true;refresh.IsEnabled=browse.IsEnabled=clear.IsEnabled=save.IsEnabled=false;
            message.Text="Checking installed and running apps…";
            missingRow.Visibility=Visibility.Collapsed;options.Children.Clear();
            bool Active()=>request==revision&&Panel.IsAncestorOf(box)&&!quitting&&!shutdown;
            try{
                var saved=draft.ToArray();
                var result=production?await Task.Run(()=>CleanupInventory.ScanAll(saved)):
                    SafeChoices(sampleCleanup).Select(k=>new CleanupInventory.Entry(k,CleanupInventory.Display(k),"Installed",k=="Steam")).ToArray();
                if(!Active())return;
                detected=result.ToList();
                scanning=false;Draw();list.ScrollToTop();
            }catch(Exception){
                if(Active())message.Text="Couldn’t check apps. Scan again to retry.";
            }finally{if(Active()){scanning=false;refresh.IsEnabled=browse.IsEnabled=true;}}
        }
        void Collapse(){
            revision++;scanning=false;
            box.Visibility=Visibility.Collapsed;toggle.Content="Choose apps";
        }
        toggle.Click+=(_,_)=>{
            if(box.Visibility==Visibility.Visible){Collapse();return;}
            current=LoadCleanup();Summary();draft=current.ToHashSet(CleanupInventory.Compare);
            scanning=true;search.Clear();tabs.SelectedIndex=0;
            box.Visibility=Visibility.Visible;toggle.Content="Cancel";
            discovery=Scan();
        };
        search.TextChanged+=(_,_)=>{Draw();list.ScrollToTop();};
        tabs.SelectionChanged+=(_,_)=>{Draw();list.ScrollToTop();};
        browse.Click+=(_,_)=>{
            if(!production||scanning)return;
            var picker=new Microsoft.Win32.OpenFileDialog{Title="Choose a desktop app",Filter="Windows app (*.exe)|*.exe",CheckFileExists=true};
            if(picker.ShowDialog(this)!=true||!Panel.IsAncestorOf(box))return;
            string path=picker.FileName;
            var entry=CleanupInventory.FileLabel(path) is {} label?new CleanupInventory.Entry(label,label,"Added"):
                CleanupInventory.Identify(path,"Added");
            if(entry==null){Alert("Choose a local desktop app. System tools, protected apps and background services are excluded.");return;}
            if(draft.Count>=MaxChoices){Alert("Choose up to 128 apps.");return;}
            if(!detected.Any(e=>CleanupInventory.Compare.Equals(e.Key,entry.Key)))detected.Insert(0,entry);
            draft.Add(entry.Key);search.Clear();tabs.SelectedIndex=2;Draw();list.ScrollToTop();
        };
        forget.Click+=(_,_)=>{draft.IntersectWith(detected.Select(e=>e.Key));Draw();};
        clear.Click+=(_,_)=>{draft.Clear();Draw();};
        refresh.Click+=(_,_)=>{discovery=Scan();};
        var controls=new StackPanel{Orientation=Orientation.Horizontal};
        browse.Margin=new Thickness(0,0,8,0);controls.Children.Add(browse);controls.Children.Add(refresh);
        box.Children.Add(Pair(message,controls));
        var input=new Grid();input.Children.Add(search);
        var hint=Text("Search apps",13,"Body");
        hint.Margin=new Thickness(12,0,0,0);hint.VerticalAlignment=VerticalAlignment.Center;
        hint.IsHitTestVisible=false;input.Children.Add(hint);
        search.TextChanged+=(_,_)=>hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        var filters=Pair(input,tabs);filters.Margin=new Thickness(0,8,0,0);box.Children.Add(filters);
        box.Children.Add(list);box.Children.Add(missingRow);
        save.Click+=(_,_)=>{
            if(!current.SequenceEqual(LoadCleanup())){Alert("Saved choices changed. Reopen the picker to refresh.");return;}
            var selected=SafeChoices(draft.ToArray());
            if(selected.Length!=draft.Count){Alert("Review invalid selections before saving.");return;}
            try{SaveCleanup(selected);}
            catch{Alert("Could not save the app list. Check access to Local AppData.");return;}
            current=selected;Summary();Collapse();
            Alert(current.Length==0?"Automatic cleanup off.":windowOptions.MacroMode?
                "Saved. Launch apps inside a Macro mode connection to use this list.":"Saved. Enable Macro mode before connecting to use this list.");
        };
        var actions=new StackPanel{Orientation=Orientation.Horizontal};
        clear.Margin=new Thickness(0,0,8,0);actions.Children.Add(clear);actions.Children.Add(save);
        box.Children.Add(Pair(counter,actions));
        box.Children.Add(Label("Running includes both desktops. Only your Desktop 2 windows can receive a close request. Save work first."));
        Panel.Children.Add(box);
    }
    bool ActiveMacro()=>production&&remote&&Program.Remote&&Program.Session>0&&
        SessionActions.State(Program.Session)==0&&MacroSession.Active(Program.Session);
    string[] LaunchCleanup()=>ActiveMacro()?LoadCleanup():[];
    static string CleanupNotice(string[] selected)=>selected.Length==0?"":
        "\n\nMacro mode will ask these apps to close in Desktop 2 if open:\n"+string.Join(", ",selected.Select(CleanupInventory.Display))+
        "\n\nSave work first. Apps may stay in the tray.";
    static bool CanClean(string[] confirmed,string[] latest,string label)=>
        CleanupInventory.Choice(label)&&confirmed.Contains(label,CleanupInventory.Compare)&&latest.Contains(label,CleanupInventory.Compare);
    static string[] MatchingWindows(string[] saved,System.Collections.Generic.Dictionary<string,Usage> apps)=>
        saved.Where(name=>CleanupInventory.Choice(name)&&apps.TryGetValue(name,out var usage)&&usage.Window!=null).ToArray();
    async Task<string[]> OpenCleanup(){
        var saved=LaunchCleanup();
        if(saved.Length==0)return [];
        try{
            var snapshot=await Task.Run(()=>SnapshotApps(Program.Session,saved));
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
            var targets=await Task.Run(()=>SnapshotApps(Program.Session,confirmed));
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
