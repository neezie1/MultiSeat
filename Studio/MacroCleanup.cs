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
            ToolTip="Search by app name or path. Esc clears the search.",Margin=new Thickness(0,0,8,0)};
        AutomationProperties.SetName(search,"Search apps");
        var tabs=new ComboBox{ItemsSource=new[]{"All apps","Running","Selected","Desktop 2"},SelectedIndex=0,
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
        bool scanning=false,syncing=false;
        CancellationTokenSource? scanJob=null;
        box.Unloaded+=(_,_)=>scanJob?.Cancel();
        // Retain controls for this scan only. Filtering reuses the same rows and
        // leaves unchanged items attached, including their keyboard focus.
        var rows=new Dictionary<string,(Border Row,CheckBox Choice)>(CleanupInventory.Compare);
        void Summary(){
            detail.Text=current.Length==0?"Choose apps to close on Desktop 2 before launching.":$"{current.Length} selected · Desktop 2 only";
        }
        Summary();
        void Counts(){
            long bytes=detected.Where(e=>draft.Contains(e.Key)).Sum(e=>e.SecondBytes);
            counter.Text=bytes>0?$"{draft.Count} selected · {bytes/1048576d:N0} MB":$"{draft.Count} selected";
            counter.ToolTip="Private memory of selected apps on Desktop 2 at the last scan. Some may stay in the tray.";
            clear.IsEnabled=!scanning&&draft.Count>0;
            save.IsEnabled=!scanning&&(detected.Count>0||current.Length>0||draft.Count>0);
        }
        void Draw(){
            if(scanning)return;
            string query=search.Text.Trim();
            var shown=detected.Where(e=>(tabs.SelectedIndex switch{1=>e.Running,2=>draft.Contains(e.Key),3=>e.OnSecond,_=>true})&&
                (e.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||
                 e.File.Contains(query,StringComparison.OrdinalIgnoreCase))).ToArray();
            message.Text=detected.Count==0?"No eligible apps found. Browse for a desktop app.":
                $"{shown.Length} of {detected.Count} apps · {detected.Count(a=>a.Running)} running";
            var keep=shown.Select(e=>e.Key).ToHashSet(CleanupInventory.Compare);
            for(int i=options.Children.Count-1;i>=0;i--)
                if(options.Children[i] is not Border {Tag:string key}||!keep.Contains(key))options.Children.RemoveAt(i);
            int position=0;
            foreach(var item in shown){
                if(rows.TryGetValue(item.Key,out var cached)){
                    syncing=true;
                    try{cached.Choice.IsChecked=draft.Contains(item.Key);}
                    finally{syncing=false;}
                    if(cached.Row.Parent==null)options.Children.Insert(position,cached.Row);
                    position++;
                    continue;
                }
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
                    if(syncing)return;
                    if(draft.Count>=MaxChoices){choice.IsChecked=false;Alert("Choose up to 128 apps.");return;}
                    draft.Add(item.Key);Counts();
                };
                choice.Unchecked+=(_,_)=>{
                    if(syncing)return;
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
                string suffix=item.SecondBytes>0?$" · {item.SecondBytes/1048576d:N0} MB":"";
                var status=Text(item.Location+suffix,12,item.OnSecond?"096542":"Body");
                if(item.SecondBytes>0)status.ToolTip="Private memory on Desktop 2 at the last scan.";
                status.VerticalAlignment=VerticalAlignment.Center;
                var line=new DockPanel();
                line.Children.Add(mark);line.Children.Add(Pair(choice,status));
                var row=new Border{Child=line,Padding=new Thickness(4,3,10,3),Tag=item.Key,
                    BorderBrush=Graphic.Ink("Border"),BorderThickness=new Thickness(0,0,0,1)};
                rows[item.Key]=(row,choice);
                options.Children.Insert(position++,row);
            }
            if(shown.Length==0&&detected.Count>0)options.Children.Add(Label(
                tabs.SelectedIndex==3&&query==""?"No eligible apps detected on Desktop 2. Connect and scan again.":
                tabs.SelectedIndex==2&&query==""?"No apps selected. Choose All apps to make a selection.":
                "No matches. Try another filter or search."));
            var present=detected.Select(e=>e.Key).ToHashSet(CleanupInventory.Compare);
            var absent=SafeChoices(draft.ToArray()).Where(name=>!present.Contains(name)).Select(CleanupInventory.Display).ToArray();
            missing.Text=absent.Length==0?"":"Selected but not detected · "+string.Join(", ",absent.Take(4))+
                (absent.Length>4?$" and {absent.Length-4} more":"");
            missingRow.Visibility=absent.Length==0?Visibility.Collapsed:Visibility.Visible;
            Counts();
        }
        async Task Scan(){
            int request=++revision;
            scanJob?.Cancel();
            using var job=CancellationTokenSource.CreateLinkedTokenSource(updateLifetime.Token);
            scanJob=job;
            scanning=true;refresh.IsEnabled=browse.IsEnabled=clear.IsEnabled=save.IsEnabled=false;
            message.Text="Checking installed and running apps…";
            missingRow.Visibility=Visibility.Collapsed;options.Children.Clear();rows.Clear();detected.Clear();
            bool Active()=>request==revision&&Panel.IsAncestorOf(box)&&!quitting&&!shutdown;
            try{
                var saved=draft.ToArray();
                var result=production?await Task.Run(()=>CleanupInventory.ScanPicker(saved,job.Token),job.Token):
                    SafeChoices(sampleCleanup).Select(k=>new CleanupInventory.Entry(k,CleanupInventory.Display(k),"Installed",k is "Steam" or "Discord"){
                        OnSecond=k=="Steam",Elsewhere=k=="Discord",SecondBytes=k=="Steam"?215L*1048576:0}).ToArray();
                if(!Active())return;
                detected=result.ToList();
                scanning=false;Draw();list.ScrollToTop();
            }catch(OperationCanceledException) when(job.IsCancellationRequested){
                if(Active())message.Text="Scan stopped. Choose Scan again to retry.";
            }catch(Exception){
                if(Active())message.Text="Couldn’t check apps. Scan again to retry.";
            }finally{
                if(scanJob==job)scanJob=null;
                if(Active()){scanning=false;refresh.IsEnabled=browse.IsEnabled=true;}
            }
        }
        void Collapse(){
            revision++;scanning=false;scanJob?.Cancel();
            options.Children.Clear();rows.Clear();detected.Clear();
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
        search.PreviewKeyDown+=(_,e)=>{
            if(e.Key==System.Windows.Input.Key.Escape&&search.Text.Length>0){search.Clear();e.Handled=true;}
        };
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
        var hint=Text("Search apps or paths",13,"Body");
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
        box.Children.Add(Label("Memory figures cover Desktop 2 only. Save work before confirming any close requests."));
        Panel.Children.Add(box);
    }
    bool ActiveMacro()=>production&&remote&&Program.Remote&&Program.Session>0&&
        SessionActions.State(Program.Session)==0&&MacroSession.Active(Program.Session);
    string[] LaunchCleanup()=>ActiveMacro()?LoadCleanup():[];
    static bool CanClean(string[] confirmed,string[] latest,string label)=>
        CleanupInventory.Choice(label)&&confirmed.Contains(label,CleanupInventory.Compare)&&latest.Contains(label,CleanupInventory.Compare);
    sealed record ReviewItem(string Key,Target Window,long Bytes);
    static ReviewItem[] MatchingWindows(string[] saved,Dictionary<string,Usage> apps){
        var matches=new List<ReviewItem>();
        foreach(var key in saved.Distinct(CleanupInventory.Compare)){
            if(CleanupInventory.Choice(key)&&apps.TryGetValue(key,out var usage)&&usage.Window is {} window)
                matches.Add(new ReviewItem(key,window,usage.Bytes));
        }
        return matches.OrderByDescending(x=>x.Bytes).ToArray();
    }
    async Task<ReviewItem[]> OpenCleanup(){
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
                var approved=ReviewLaunch([],list);
                if(approved==null||!CurrentPage())return;
                var result=await CleanForLaunch(approved,CurrentPage);
                if(CurrentPage())Alert(result.Length>0?result.Trim():"No matching windows to close.");
            }finally{button.IsEnabled=true;}
        };
    }
    async Task<string> CleanForLaunch(ReviewItem[] approved,Func<bool> current){
        if(approved.Length==0||!ActiveMacro())return "";
        int requested=0;
        // Never substitute a new instance of a selected app after approval.
        var keys=approved.Select(x=>x.Key).ToArray();
        foreach(var item in approved){
            if(!current()||!ActiveMacro())break;
            if(!CanClean(keys,LoadCleanup(),item.Key))continue;
            if(RequestOptionalClose(item.Window,item.Key))requested++;
            if(approved.Length>1)await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        }
        var action=requested==1?"1 close request":$"{requested} close requests";
        return $" Desktop 2 · {action}, {approved.Length-requested} skipped.";
    }
}
