using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;
namespace Studio;
internal record WindowPreferences(bool MinimiseToTray=true,bool OptimizeHidden=true,bool SaveFrames=false,bool AppAlerts=false,bool MacroMode=false,bool SilentDesktop=false,bool CloseLauncher=true){
    internal static string PathFor(string folder)=>System.IO.Path.Combine(folder,"window.json");
    static WindowPreferences Read(string folder){
        var path=PathFor(folder);
        try{
            if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
            using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
            if(input.Length>512)throw new IOException();
            return System.Text.Json.JsonSerializer.Deserialize<WindowPreferences>(input)??new();
        }catch(FileNotFoundException){return new();}
        catch(DirectoryNotFoundException){return new();}
    }
    internal static WindowPreferences Load(string folder){
        try{return Read(folder);}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException){return new();}
    }
    // Both desktops can write the same preferences. Only apply the field the
    // user changed to the latest file, with one writer across Windows sessions.
    internal static FileStream Lock(string folder){
        Directory.CreateDirectory(folder);
        if(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        return new FileStream(Path.Combine(folder,"window.lock"),FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose);
    }
    internal static WindowPreferences Change(string folder,Func<WindowPreferences,WindowPreferences> change){
        using var guard=Lock(folder);
        var latest=Read(folder);
        var next=change(latest);
        if(next!=latest)next.Save(folder);
        return next;
    }
    internal void Save(string folder){
        System.IO.Directory.CreateDirectory(folder);
        if(System.IO.File.GetAttributes(folder).HasFlag(System.IO.FileAttributes.ReparsePoint))throw new System.IO.IOException();
        var temp=System.IO.Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                System.Text.Json.JsonSerializer.Serialize(stream,this);
            File.Move(temp,PathFor(folder),true);
        }
        finally{if(System.IO.File.Exists(temp))System.IO.File.Delete(temp);}
    }
}

public partial class Shell {
    volatile WindowPreferences windowOptions;
    WindowState previousState=WindowState.Normal;
    volatile bool hideWhenReady;
    internal static string Elapsed(long seconds)=>seconds>=3600?$"{seconds/3600}h {seconds/60%60:00}m":seconds>=60?$"{seconds/60}m {seconds%60:00}s":$"{seconds}s";
    bool CanHide()=>tray!=null&&!remote&&!quitting&&!shutdown;
    nint WindowMessage(nint hwnd,int message,nint wParam,nint lParam,ref bool handled){
        if(Viewer.IsMinimize(message,wParam)&&windowOptions.MinimiseToTray&&CanHide()){
            handled=true;
            HideAll();
        }
        return 0;
    }
    internal static bool ShouldSample(bool visible,bool minimized,bool overview,bool active,bool optimize)=>
        visible&&!minimized&&overview&&(active||!optimize);
    bool SamplingAllowed=>ShouldSample(IsVisible,WindowState==WindowState.Minimized,Menu.SelectedIndex==0,
        IsActive,windowOptions.OptimizeHidden);
    void UpdateSampling(){
        if(!IsLoaded)return;
        bool sample=SamplingAllowed;
        bool paused=!sample&&IsVisible&&WindowState!=WindowState.Minimized&&Menu.SelectedIndex==0;
        if(plot.Paused!=paused){plot.Paused=paused;plot.InvalidateVisual();}
        cpuHeading.Text=paused?"CPU paused":"CPU activity";
        if(sample){
            if(!pulse.IsEnabled){nextPoll=0;stats.Reset();stats.Sample();pulse.Start();Refresh();}
        }else{
            pulse.Stop();if(!paused)stats.Reset();plot.Selected=-1;

        }
    }
    void OnWindowState(){
        if(WindowState==WindowState.Minimized){
            if(windowOptions.MinimiseToTray&&CanHide())HideAll();
        }else previousState=WindowState;
        UpdateSampling();
    }
    void WindowSettings(){
        Copy("Next connection",true);
        void Preference(string icon,string title,string help,string action,bool value,Func<WindowPreferences,bool,WindowPreferences> change){
            var box=new CheckBox{Content=action,IsChecked=value,VerticalAlignment=VerticalAlignment.Center};
            System.Windows.Automation.AutomationProperties.SetName(box,title);
            box.Click+=(_,_)=>{
                try{windowOptions=WindowPreferences.Change(dataFolder,p=>change(p,box.IsChecked==true));value=box.IsChecked==true;}
                catch{box.IsChecked=value;Alert("Could not save the viewer preference.");return;}
                if(opening)Alert("Saved for the next connection. Your current session is unchanged.");
            };
            Row(icon,title,help,box);
        }
        Preference("\uE7F4","Macro mode","Open at up to 960 × 540 with fewer effects. Desktop 2 keeps its full resolution.","Enable",
            windowOptions.MacroMode,(p,value)=>p with{MacroMode=value});
        CleanupSettings();
        Preference("\uE767","Desktop 2 audio","Skip audio playback in the viewer. Main desktop sound stays on.","Mute",
            windowOptions.SilentDesktop,(p,value)=>p with{SilentDesktop=value});
        Panel.Children.Add(new Border{Height=14});
        Copy("Window behaviour",true);
        var options=new StackPanel{Orientation=Orientation.Horizontal};
        RadioButton Option(string title){
            var button=new RadioButton{Content=title,Style=(Style)FindResource("WindowOption"),GroupName="Minimise"};
            System.Windows.Automation.AutomationProperties.SetName(button,"Minimise dashboard to "+title);
            options.Children.Add(button);
            return button;
        }
        var toTray=Option("System tray");
        var toTaskbar=Option("Taskbar");
        var group=new Border{Background=Graphic.Ink("EFF1F5"),Padding=new Thickness(3),CornerRadius=new CornerRadius(10),Child=options,VerticalAlignment=VerticalAlignment.Center};
        var details=Row("\uE921","Minimise dashboard to","",group);
        void Describe(){
            toTray.IsChecked=windowOptions.MinimiseToTray;
            toTaskbar.IsChecked=!windowOptions.MinimiseToTray;
            details.Text=windowOptions.MinimiseToTray?
                "Hide both windows and keep Desktop 2 connected. Click the orange tray icon to return.":
                "Keep the dashboard on the taskbar and leave the viewer where it is.";
        }
        Describe();
        void Save(bool trayMode){
            if(trayMode==windowOptions.MinimiseToTray)return;
            try{windowOptions=WindowPreferences.Change(dataFolder,p=>p with{MinimiseToTray=trayMode});}
            catch{Alert("Could not save this choice. Check access to Local AppData.");}
            Describe();
        }
        toTray.Checked+=(_,_)=>Save(true);
        toTaskbar.Checked+=(_,_)=>Save(false);
        var saving=new CheckBox{Content="Optimise",IsChecked=windowOptions.OptimizeHidden,
            Padding=new Thickness(7,0,0,0),Margin=new Thickness(10,3,10,3),VerticalContentAlignment=VerticalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
        System.Windows.Automation.AutomationProperties.SetName(saving,"Pause unfocused Overview updates and reduce hidden viewer checks");
        saving.Click+=(_,_)=>{
            try{windowOptions=WindowPreferences.Change(dataFolder,p=>p with{OptimizeHidden=saving.IsChecked==true});}
            catch{saving.IsChecked=windowOptions.OptimizeHidden;Alert("Could not save background settings.");return;}
            PostViewer(v=>v.SetConserve(windowOptions.OptimizeHidden));UpdateSampling();Refresh();
        };
        Row("\uE945","Background mode","Pause inactive charts. In Macro mode, hiding the viewer also hides an idle Overview when minimising to tray.",saving);
        if(!remote){
            Row("\uE7ED","App exit alerts","Notify if Roblox or Revolution disappears for two checks.",
                Secondary(windowOptions.AppAlerts?"Disable alerts":"Enable alerts",ToggleAlerts));
            bool enabled=windowOptions.SaveFrames;
            Row("\uE7F4","Frame saving on hide",enabled?
                "Keeps frames live when Revolution is detected on Desktop 2.":
                "Pause the macro and test with a moving scene open.",
                enabled?ActionButton("Turn off",()=>SaveFrameMode(false)):ActionButton("Test graphics",StartFrameTest));
        }
        Panel.Children.Add(new Border{Height=22});
    }
    void SaveFrameMode(bool enabled){
        try{windowOptions=WindowPreferences.Change(dataFolder,p=>p with{SaveFrames=enabled});}
        catch{
            if(!enabled)PostViewer(v=>v.StandardFrames());
            Alert("Could not save frame settings. Check access to Local AppData.");
            return;
        }
        PostViewer(v=>{if(enabled)v.EnableReducedFrames();else v.StandardFrames();});
        if(Menu.SelectedIndex==3)Go(3);
        Refresh();
    }
    void StartFrameTest(){
        if(viewer is not {Online:true,TestingFrames:false,Failed:false}){
            Alert("Open Desktop 2 and wait for it to connect before testing.");
            return;
        }
        PostViewer(v=>v.TestFrames());
    }
    Forms.NotifyIcon? tray;
    Forms.ContextMenuStrip? trayList;
    Drawing.Icon? trayIcon;
    RegisteredWaitHandle? wake;
    EventWaitHandle? signal,viewerSignal;
    RegisteredWaitHandle? viewerWake;
    bool quitting,shutdown,signingOut,disconnecting,hinted;
    volatile Viewer? viewer;
    record Command(string Title,Action Execute,bool Enabled=true,bool Group=false,bool Danger=false);
    readonly List<(EventWaitHandle Signal,RegisteredWaitHandle Wait)> launcherWakes=new();
    void SetupLauncherWake(){
        // Session-local, per-user requests can show a launch review only.
        // Never start an app or use a saved sign-in from a wake event.
        for(int i=0;i<=3;i++){
            int request=i;
            var ev=new EventWaitHandle(false,EventResetMode.AutoReset,Program.WakeName+(i==0?"":"-Apps"+i));
            var wait=ThreadPool.RegisterWaitForSingleObject(ev,(_,_)=>Dispatcher.InvokeAsync(()=>{
                if(!IsLoaded||quitting||shutdown)return;
                _=CheckForUpdate(automatic:true);
                if(authenticating||editing||!Root.IsEnabled||!IsEnabled){
                    if(IsEnabled)Activate();
                    return;
                }
                Restore();
                // A normal shortcut must always discard a previous one-time override.
                OpenLaunchReview(request);
            }),null,Timeout.Infinite,false);
            launcherWakes.Add((ev,wait));
        }
    }
    void SetupTray(){
        if(!production)return;
        if(remote){
            try{SetupLauncherWake();}
            catch{DisposeTray();Alert("Choose this launcher on the taskbar to reopen it.");}
            return;
        }
        try{
            trayIcon=Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
            if(trayIcon==null)throw new InvalidOperationException();
            trayList=new Forms.ContextMenuStrip{ShowImageMargin=false,ShowCheckMargin=false,Font=new Drawing.Font("Segoe UI",10)};
            trayList.Items.Add("MultiSeat");
            trayList.Opening+=(_,_)=>PopulateTray();
            tray=new Forms.NotifyIcon{Text="MultiSeat",Icon=trayIcon,ContextMenuStrip=trayList,Visible=true};
            tray.MouseClick+=(_,e)=>{
                if(e.Button!=Forms.MouseButtons.Left)return;
                if(viewer is {Parked:true,Online:true,Failed:false,IsDisposed:false,IsHandleCreated:true}
                    &&!disconnecting&&!signingOut&&!shutdown&&!quitting)OpenFromShortcut(ConnectOrShow);
                else OpenFromShortcut(Restore);
            };
            tray.BalloonTipClicked+=(_,_)=>OpenFromShortcut(Restore);
            signal=new EventWaitHandle(false,EventResetMode.AutoReset,Program.WakeName);
            wake=ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>Dispatcher.InvokeAsync(()=>OpenFromShortcut(Restore)),null,Timeout.Infinite,false);
            viewerSignal=new EventWaitHandle(false,EventResetMode.AutoReset,Program.WakeName+"-Viewer");
            viewerWake=ThreadPool.RegisterWaitForSingleObject(viewerSignal,(_,_)=>Dispatcher.InvokeAsync(()=>OpenFromShortcut(ConnectOrShow)),null,Timeout.Infinite,false);
            Application.Current.SessionEnding+=(_,_)=>shutdown=true;
        }catch{DisposeTray();Alert("Tray unavailable. Keep the dashboard open while using Desktop 2.");}
    }
    void DisposeTray(){
        foreach(var pair in launcherWakes){pair.Wait.Unregister(null);pair.Signal.Dispose();}
        launcherWakes.Clear();
        viewerWake?.Unregister(null);viewerWake=null;viewerSignal?.Dispose();viewerSignal=null;
        wake?.Unregister(null);wake=null;signal?.Dispose();signal=null;
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        trayList?.Dispose();trayList=null;trayIcon?.Dispose();trayIcon=null;
    }
    void Restore(){
        if(quitting||shutdown)return;
        if(WindowState==WindowState.Minimized)WindowState=previousState;
        if(!IsVisible)Show();
        if(production)Activate();
        if(!editing&&measurement==null&&(Reload()||Menu.SelectedIndex<0))Go(Menu.SelectedIndex<0?4:Menu.SelectedIndex);
        Refresh();
    }
    void NotifyHidden(){
        if(tray==null||hinted)return;
        hinted=true;
        tray.ShowBalloonTip(3500,"MultiSeat is in the system tray","Click to return to a hidden session. Right-click for the dashboard and session controls.",Forms.ToolTipIcon.Info);
    }
    void HideDashboard(){
        if(tray==null)return;
        Hide();UpdateSampling();NotifyHidden();
    }
    void PostViewer(Action<Viewer> action){
        if(viewer is not {IsDisposed:false,IsHandleCreated:true} v)return;
        try{v.BeginInvoke(new Action(()=>{if(!v.IsDisposed)action(v);}));}catch(InvalidOperationException){}
    }
    void HideAll(){
        if(tray==null)return;
        if(opening){hideWhenReady=true;PostViewer(v=>v.Park());}
        HideDashboard();
    }
    void OnViewerChanged(){
        Dispatcher.InvokeAsync(()=>{
            if(quitting||shutdown)return;
            SyncMonitoring();UpdateSampling();Refresh();
            if(viewer is {Failed:true} bad)lastViewer=TimeNote(bad.FailureNote);
            if(viewer?.Parked==true){
                if(viewer.Failed)tray?.ShowBalloonTip(6000,"Desktop 2 needs attention","Open MultiSeat to check the connection.",Forms.ToolTipIcon.Warning);
                else NotifyHidden();
            }
        });
    }
    void ConnectOrShow(){
        if(disconnecting||quitting||signingOut)return;
        hideWhenReady=false;
        if(viewer!=null){PostViewer(v=>v.Reveal());return;}
        if(!Program.Busy())Restore();
        StartViewer(this,new RoutedEventArgs());
    }
    void AskDisconnect(){
        if(!opening||disconnecting||signingOut||quitting)return;
        var target=viewer;
        if(!Confirm("Disconnect viewer?","This ends the display connection. Roblox may close and the macro may stop.\n\nTo keep the game running, choose No and use Hide to tray."))return;
        if(!opening||target==null||target!=viewer||signingOut||disconnecting||quitting)return;
        disconnecting=true;Refresh();
        PostViewer(v=>v.EndConnection());
    }
    bool Confirm(string title,string body){
        return (IsVisible?MessageBox.Show(this,body,title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No):
            MessageBox.Show(body,title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No))==MessageBoxResult.Yes;
    }
    void EndApp(){
        if(changing||authenticating||signingOut||disconnecting||quitting)return;
        if(opening){
            if(viewer is not {IsHandleCreated:true}){Restore();Alert("Please wait until the viewer is ready.");return;}
            var target=viewer;
            if(!Confirm("Quit MultiSeat?","This will disconnect Desktop 2 and may close Roblox. Use Hide to tray to keep your connection open.\n\nQuit now?"))return;
            if(target!=viewer){if(!opening){quitting=true;Close();}return;}
            quitting=true;PostViewer(v=>v.EndConnection());return;
        }
        quitting=true;Close();
    }
    internal static bool MatchesViewer(bool opening,bool online,bool failed,bool verifying,int connectedId,int target)=>
        !opening||(online&&!failed&&!verifying&&target>0&&connectedId==target);
    bool OwnsTarget(int id){
        var v=viewer;
        return MatchesViewer(opening,v?.Online==true,v?.Failed==true,v?.Verifying==true,v?.SessionId??-1,id);
    }
    async void SignOutChild(int id){
        if(signingOut||changing||disconnecting||!OwnsTarget(id)||!SessionActions.CanSignOut(id)||(!opening&&Program.Busy())){
            Restore();Alert("Cannot verify Desktop 2. Sign out inside the viewer instead.");return;
        }
        if(!Confirm("Shut down Desktop 2?",$"Sign out of Desktop 2 (Windows session {id}) and close ALL its apps, including Roblox and Revolution? Unsaved work there may be lost.\n\nYour main desktop will stay signed in."))return;
        if(!OwnsTarget(id)||(!opening&&Program.Busy())||id!=Program.Child||disconnecting||quitting||signingOut){
            Restore();Alert("Desktop 2 changed. No sign-out requested.");return;
        }
        signingOut=true;
        try{
            var result=SessionActions.SignOut(id);
            if(result!=0){
                Restore();Alert(result<0?"Desktop 2 changed. No action taken.":$"Windows declined sign-out (code {result}). Sign out inside Desktop 2 instead.");return;
            }
            for(int i=0;i<40&&Program.Child==id;i++)await Task.Delay(500);
            if(Program.Child!=id){
                Restore();Alert("Desktop 2 signed out.");
            }else {Restore();Alert("Sign-out still pending. Check Desktop 2 for unsaved work.");}
        }finally{signingOut=false;Refresh();}
    }
    IEnumerable<Command> Commands(){
        var v=viewer;
        bool can=!changing&&!signingOut&&!disconnecting&&!quitting;
        bool own=v!=null&&!v.IsDisposed&&v.IsHandleCreated;
        int id=Program.Child;
        bool outside=!opening&&Program.Busy();
        yield return new("Open dashboard",()=>OpenFromShortcut(Restore));
        yield return new("Hide to tray",HideAll,can&&tray!=null&&(IsVisible||own&&!v!.Parked));
        if(remote){yield return new("Close launcher",EndApp,can,true);yield break;}
        yield return new(own||outside?"Show Desktop 2":id>0?"Reconnect to Desktop 2" :"Open Desktop 2",()=>OpenFromShortcut(ConnectOrShow),can&&(!opening||own),true);
        if(own&&!v!.Parked)yield return new("Hide viewer",()=>PostViewer(view=>view.Park()),can&&!v.Failed);
        if(own&&v!.Online&&!v.Failed){
            yield return new(v.Mini?"Return to full view":"Mini view · Always on top",()=>PostViewer(view=>view.SetMini(!view.Mini)),can&&!v.Verifying&&!v.TestingFrames);
            if(windowOptions.SaveFrames)yield return new("Turn off frame saving",()=>SaveFrameMode(false),can);
            else yield return new(v.TestingFrames?"Testing display frames…":"Test background graphics…",StartFrameTest,can&&!v.TestingFrames);
        }
        yield return new("Viewer performance",()=>{Restore();if(measurement==null)ShowPerformance();},
            can&&!editing&&!authenticating&&installJob==null);
        yield return new("Session check",()=>{Restore();Go(4);},can&&!editing);
        yield return new(windowOptions.AppAlerts?"Disable app exit alerts":"Enable app exit alerts",ToggleAlerts,can);
        yield return new("Disconnect viewer...",AskDisconnect,can&&own);
        yield return new("Shut down Desktop 2...",()=>SignOutChild(id),can&&!outside&&OwnsTarget(id)&&SessionActions.CanSignOut(id),true,true);
        yield return new("Quit MultiSeat",EndApp,can&&(!opening||own),true);
    }
    void PopulateTray(){
        if(trayList==null)return;
        var items=trayList.Items;
        while(items.Count>0){var old=items[0];items.RemoveAt(0);old.Dispose();}
        var v=viewer;
        string summary=v?.Verifying==true?"Verifying Desktop 2":v?.Online==true?$"{(v.Parked?"In tray":"Viewer open")}   ·   {v.Resolution}   ·   {Elapsed(v.ConnectedSeconds)}":"Desktop 2   ·   "+connection.Text;
        if(v?.Online==true&&v.Parked&&windowOptions.OptimizeHidden)summary+="   ·   Optimised";
        if(v?.Online==true&&v.ReduceFrames)summary+=v.OutputPaused?"   ·   Stream minimised":v.Parked?"   ·   Standard hide":"   ·   Frame saving on hide";
        if(v?.Online==true&&v.ShareClipboard)summary+="   ·   Clipboard on";
        items.Add(new Forms.ToolStripLabel(summary){Padding=new Forms.Padding(9,6,12,6),ForeColor=Drawing.Color.FromArgb(52,79,121)});
        if(v?.Online==true&&v.FrameSummary.Length>0)items.Add(new Forms.ToolStripLabel(v.FrameSummary){Padding=new Forms.Padding(9,2,12,6)});
        if(lastEvent!="No app exits reported")items.Add(new Forms.ToolStripLabel(lastEvent){Padding=new Forms.Padding(9,2,12,6)});
        items.Add(new Forms.ToolStripSeparator());
        foreach(var c in Commands()){
            if(c.Group)items.Add(new Forms.ToolStripSeparator());
            var entry=new Forms.ToolStripMenuItem(c.Title){Enabled=c.Enabled,Padding=new Forms.Padding(9,5,12,5)};
            if(c.Danger)entry.ForeColor=Drawing.Color.Firebrick;
            entry.Click+=(_,_)=>Dispatcher.InvokeAsync(c.Execute);
            items.Add(entry);
        }
    }
    void OpenControls(object sender,RoutedEventArgs e){
        var menu=new ContextMenu{PlacementTarget=(FrameworkElement)sender,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,MinWidth=238,FontSize=14};
        foreach(var c in Commands()){
            if(c.Title=="Open dashboard")continue;
            if(c.Group&&menu.Items.Count>0)menu.Items.Add(new Separator());
            var item=new MenuItem{Header=c.Title,IsEnabled=c.Enabled,Padding=new Thickness(10,7,10,7)};
            if(c.Danger)item.Foreground=Graphic.Ink("B12B21");
            item.Click+=(_,_)=>Dispatcher.InvokeAsync(c.Execute);
            menu.Items.Add(item);
        }
        menu.IsOpen=true;
    }
}
