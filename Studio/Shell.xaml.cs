using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Studio;
public partial class Shell:Window {
    readonly DispatcherTimer pulse=new(){Interval=TimeSpan.FromSeconds(1)};
    readonly string[] names={"Overview","Profiles","Launch apps","Settings","Help"};
    bool opening,changing;
    bool remote=Program.Remote;
    readonly string[] files={"RobloxPlayerBeta.exe","RevolutionMacro.exe"};
    readonly string?[] chosen=new string?[2];
    // Retain explicit selections only for the lifetime of this launcher.
    readonly string?[] browsed=new string?[2];
    readonly bool production;
    readonly string dataFolder;
    internal Shell(bool production=false,string? testFolder=null){
        if(production&&testFolder!=null)throw new InvalidOperationException();
        dataFolder=testFolder??Options.Folder;
        model=Profiles.Default(Options.Load(dataFolder));
        signIns=new SignIns(dataFolder);
        windowOptions=WindowPreferences.Load(dataFolder);
        this.production=production;
        InitializeComponent();
        InitTheme();
        BuildLabel.Text="v"+Release.Current+"   ·   Beta";
        SizeChanged+=(_,_)=>AdaptShell();
        AdaptShell();
        // A 720p session can have less usable height than the default window.
        if(production){
            var work=SystemParameters.WorkArea;
            Width=Math.Min(Width,Math.Max(MinWidth,work.Width-24));
            Height=Math.Min(Height,Math.Max(MinHeight,work.Height-24));
        }
        StartMonitoring();
        if(!remote)stats.Sample();
        plot=new Plot(stats);
        if(!remote)Dashboard();
        if(!remote)names[2]="Set up";
        foreach(var title in names.Take(4)){
            var key="Ctrl+"+(Menu.Items.Count+1);
            string glyph=Menu.Items.Count switch{0=>"layout-dashboard",1=>"users-round",2=>remote?"app-window":"sliders-horizontal",_=>"settings"};
            var item=new ListBoxItem{Content=title,Tag=new Glyph(glyph),ToolTip=title+"  ·  "+key};
            AutomationProperties.SetName(item,title);
            AutomationProperties.SetAcceleratorKey(item,key);Menu.Items.Add(item);
        }
        Reload(initial:true);
        Go(remote||production&&FirstRun(remote,Program.WantViewer,File.Exists(Profiles.FileName(dataFolder)))?2:0);
        if(File.Exists(Profiles.FileName(dataFolder))&&model.Version=="")Alert("Unable to load profiles.json. Use Settings > App data to reset it or restore a saved copy.");
        Deactivated+=(_,_)=>UpdateSampling();
        Activated+=(_,_)=>{UpdateSampling();if(measurement==null&&!editing&&!changing&&!authenticating&&Panel.IsEnabled&&Reload())Go(Menu.SelectedIndex<0?4:Menu.SelectedIndex);};
        long nextStatus=0;
        pulse.Tick+=(_,_)=>{
            if(!SamplingAllowed)return;
            stats.Sample();
            // Keep one-second chart samples independent of Windows session queries.
            long now=Environment.TickCount64;
            if(now>=nextStatus){
                Refresh();nextStatus=now+2500;
            }else{
                RefreshCharts();
                if(viewer is {Online:true} v)sessionDetail.Text=Elapsed(v.ConnectedSeconds);
            }
        };
        Loaded+=(_,_)=>{
            SetupTray();
            if(production)_=ScheduleUpdates();
            if(CanHide())HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WindowMessage);
            UpdateSampling();Refresh();
            if(production&&Program.WantViewer)Dispatcher.InvokeAsync(ConnectOrShow);
        };
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)entry?.Clear();UpdateSampling();};
        StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized)entry?.Clear();OnWindowState();};
        PreviewKeyDown+=(_,e)=>{
            if(!changing&&!authenticating&&!editing&&Menu.IsEnabled&&Panel.IsEnabled){
                var modifiers=System.Windows.Input.Keyboard.Modifiers;
                if(e.Key==System.Windows.Input.Key.F1&&modifiers==System.Windows.Input.ModifierKeys.None){
                    Go(4);e.Handled=true;return;
                }
                int page=(int)e.Key-(int)System.Windows.Input.Key.D1;
                if(page>=0&&page<4&&modifiers==System.Windows.Input.ModifierKeys.Control){
                    Go(page);e.Handled=true;return;
                }
            }
            if(e.Key==System.Windows.Input.Key.H&&System.Windows.Input.Keyboard.Modifiers==System.Windows.Input.ModifierKeys.Control&&CanHide()){
                e.Handled=true;HideAll();
            }
        };
        Closing+=(_,e)=>{
            if(shutdown||quitting)return;
            if(authenticating){e.Cancel=true;Alert("Wait for Windows sign-in to finish.");return;}
            if(tray!=null){e.Cancel=true;HideAll();return;}
            if(opening||changing){
                e.Cancel=true;
                MessageBox.Show(this,opening?"Disconnect the Desktop 2 viewer first. You can minimise this window while it runs.":"Wait for the Windows settings change to finish.","MultiSeat");
            }
        };
        Closed+=(_,_)=>{CancelMeasurement();updateLifetime.Cancel();scanGeneration++;ClearEntry();pulse.Stop();DisposeTray();};
    }
    void Dismiss(object sender,RoutedEventArgs e)=>Notice.Visibility=Visibility.Collapsed;
    void ShowHelp(object sender,RoutedEventArgs e)=>Go(4);
    bool? compactShell;
    void SideAction(Button button,string glyph,string label){
        var contents=new StackPanel{Orientation=Orientation.Horizontal};
        contents.Children.Add(new Grid{Width=44,Children={new Glyph(glyph)}});
        if(compactShell!=true)contents.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center});
        button.Content=contents;
    }
    void SideActions(){
        SideAction(HelpButton,"circle-help","Help");
        SideAction(PowerButton,"power","Session controls");
        SideAction(ThemeButton,AppPalette.IsDark?"sun":"moon",AppPalette.IsDark?"Light mode":"Dark mode");
    }
    void AdaptShell()=>SetCompact((ActualWidth>0?ActualWidth:Width)<1030);
    void SetCompact(bool compact){
        if(compactShell==compact)return;
        compactShell=compact;Sidebar.Width=compact?71:192;Menu.Tag=compact?"Compact":"Full";
        WorkArea.Margin=compact?new Thickness(17,15,17,15):new Thickness(28,21,28,21);
        Sheet.Padding=compact?new Thickness(16):new Thickness(24);
        Wordmark.Visibility=BuildLabel.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        SideActions();
    }
    void Go(int page){
        if(page<0||page>=names.Length)return;
        int nav=page==4?-1:page;
        if(Menu.SelectedIndex!=nav)Menu.SelectedIndex=nav;else RenderPage(page);
    }
    void RenderPage(int page){
        CancelMeasurement();
        installJob?.Cancel();
        scanGeneration++;
        if(page!=2)launchMask=0;
        ResetActions();
        updateDisplay=null;ClearEntry();showStep=null;afterFeature=null;editing=false;clipboardStatus=null;Panel.Children.Clear();Notice.Visibility=Visibility.Collapsed;
        HelpButton.Background=page==4?Graphic.Ink("SelectedRow"):Brushes.Transparent;
        TitleBlock.Text=names[page];Scroll.ScrollToTop();
        Overview.Visibility=page==0?Visibility.Visible:Visibility.Collapsed;
        Sheet.Visibility=page==0?Visibility.Collapsed:Visibility.Visible;
        Switcher();
        if(page==0){if(Overview.Children.Count==0)Dashboard();UpdateLaunchPanel();Refresh();}
        if(page==1)ProfileList();
        if(page==2)Apps();
        if(page==3)Settings();
        if(page==4)Help();
        UpdateSampling();
    }
    void ResetActions(){
        PageActions.Children.Clear();
        CommandBar.Visibility=Visibility.Collapsed;
    }
    void ShowActions(FrameworkElement actions){
        ResetActions();
        PageActions.Children.Add(actions);
        CommandBar.Visibility=Visibility.Visible;
    }
    void Navigate(object sender,SelectionChangedEventArgs e){
        if(e.OriginalSource==Menu)RenderPage(Menu.SelectedIndex<0?4:Menu.SelectedIndex);
    }
    internal bool Smoke(){
        for(int i=0;i<5;i++){
            Go(i);
            Measure(new Size(1050,750));Arrange(new Rect(0,0,1050,750));UpdateLayout();
            if(TitleBlock.Text!=names[i]||(i==0?Overview.Children.Count!=4:Panel.Children.Count==0))return false;
        }
        Editor(-1);
        if(!editing||Panel.Children.Count==0||PageActions.Children.Count!=1||CommandBar.Visibility!=Visibility.Visible)return false;
        Go(0);
        return !Program.Busy()||remote||connect.Content.ToString()=="Show Desktop 2";
    }
    static TextBlock Symbol(string glyph)=>new(){Text=glyph,FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=18,Margin=new Thickness(0,1,13,0)};
    TextBlock Label(string text,string style="Body")=>new(){Text=text,Style=(Style)FindResource(style)};
    void Copy(string text,bool heading=false){
        var b=Label(text,heading?"Sub":"Body");
        b.Margin=new Thickness(0,0,8,heading?7:18);
        Panel.Children.Add(b);
    }
    Button ActionButton(string text,Action handler,bool primary=false){
        var b=new Button{Content=text,VerticalAlignment=VerticalAlignment.Center};
        if(primary)b.Style=(Style)FindResource("Main");
        b.Click+=(_,_)=>handler();
        return b;
    }
    TextBlock Row(string glyph,string title,string detail,FrameworkElement? right=null){
        var row=new DockPanel();
        var symbol=Symbol(glyph);symbol.Foreground=Graphic.Ink("2859DD");
        symbol.Margin=new Thickness(1,0,19,0);
        row.Children.Add(symbol);
        if(right!=null){DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);}
        var left=new StackPanel{Margin=new Thickness(0,0,14,0)};
        var heading=Label(title,"Sub");heading.FontSize=15;
        left.Children.Add(heading);
        var description=Label(detail);description.Margin=new Thickness(0,3,0,0);
        left.Children.Add(description);
        row.Children.Add(left);
        Panel.Children.Add(new Border{Child=row,BorderBrush=Graphic.Ink("E1E8ED"),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(1,15,3,15)});
        return description;
    }
    void Alert(string message){
        Message.Text=message;Notice.Visibility=Visibility.Visible;
    }
    async void ChangeFeature(bool enable){
        if(!production||remote||changing||opening||Program.Busy())return;
        if(!enable&&Program.Child>0){Alert("Sign out inside Desktop 2 before disabling child sessions.");return;}
        string prompt=enable?"Enable Windows child sessions for this PC? This machine-wide feature uses the local Remote Desktop engine. MultiSeat leaves network and firewall settings alone.":"Disable child sessions for this PC? Other apps that use this Windows feature will also be affected.";
        if(MessageBox.Show(this,prompt,"MultiSeat",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        changing=true;Menu.IsEnabled=false;connect.IsEnabled=false;
        string result;
        try{
            using var p=Process.Start(new ProcessStartInfo(AppUpdates.StablePath,enable?"--enable":"--disable"){UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory});
            if(p==null)throw new InvalidOperationException();
            await p.WaitForExitAsync();
            result=p.ExitCode==0&&Program.Enabled==enable?(enable?"Desktop 2 is enabled.":"Child sessions are disabled."):"Windows could not change this setting. Check for an active child session.";
        }catch(Exception){result="Setup didn't finish. Check Windows permissions and try again.";}
        finally{changing=false;Menu.IsEnabled=true;}
        if(Menu.SelectedIndex==3)Go(3);
        else if(Menu.SelectedIndex==2&&afterFeature!=null){var done=afterFeature;afterFeature=null;done();}
        Refresh();Alert(result);
    }
    internal static bool ParkOverview(int page,bool tray,bool busy)=>page==0&&tray&&!busy;
    void StartViewer(object sender,RoutedEventArgs e){
        if(!production)return;
        if(remote){Go(2);return;}
        if(editing){Restore();Alert("Finish editing your profile before opening a new viewer.");return;}
        if(changing||disconnecting||signingOut||quitting)return;
        hideWhenReady=false;
        if(opening && viewer is {IsDisposed:false,IsHandleCreated:true} active){
            try{active.BeginInvoke(new Action(()=>{active.Reveal();}));}catch(InvalidOperationException){}
            return;
        }
        if(changing||opening)return;
        if(Program.Busy()){
            if(!ShowRunningViewer())Alert("A viewer is already connected. Choose Desktop 2 on your taskbar.");
            return;
        }
        if(!Program.ClientAvailable||Program.Enabled==null){Go(4);return;}
        if(Program.Enabled==false){ChangeFeature(true);return;}
        if(Program.Child>0 && SessionActions.State(Program.Child)!=4 && MessageBox.Show(this,"Reconnect to the existing child session? This could interrupt another viewer.","MultiSeat",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        if(!VerifyConnectionProfile())return;
        var selected=Current;
        lastViewer=TimeNote("Opening Desktop 2");
        opening=true;Refresh();
        var options=new Options(selected.Width,selected.Hardware);
        bool shareClipboard=selected.ShareClipboard;
        var preferences=windowOptions;
        var t=new Thread(()=>{
            string msg="Viewer disconnected. Use Reconnect to return to Desktop 2.";
            try{
                using var gate=new Mutex(true,@"Local\MultiSeatChildViewer",out var first);
                if(!first)msg="A viewer is already open.";
                else{
                    using var v=new Viewer(options,shareClipboard:shareClipboard,conserve:preferences.OptimizeHidden,
                        macroMode:preferences.MacroMode,silent:preferences.SilentDesktop);
                    v.ReduceFrames=preferences.SaveFrames;
                    v.ConnectionPasswords=DesktopPasswords;
                    v.EnableFrameSaving=()=>Dispatcher.InvokeAsync(()=>{
                        if(!quitting&&!shutdown&&viewer==v)SaveFrameMode(true);
                    });
                    using var macroSession=new MacroSession();
                    bool announced=false;
                    v.Changed=()=>{
                        macroSession.Sync(v.SessionId,v.MacroMode&&v.Online&&!v.Verifying&&!v.Failed&&v.SessionId==Program.Child);
                        if(!announced&&v.Online){
                            announced=true;
                            Dispatcher.InvokeAsync(()=>{if(viewer==v)lastViewer=TimeNote("Connected to Desktop 2");});
                        }
                        OnViewerChanged();
                    };
                    v.UserParked=()=>Dispatcher.InvokeAsync(()=>{
                        if(viewer!=v||!v.Parked||v.Failed||!v.Online||!IsVisible||!CanHide())return;
                        if(ParkOverview(Menu.SelectedIndex,windowOptions.MinimiseToTray,
                            editing||authenticating||changing||disconnecting||signingOut||installJob!=null||launching||!IsEnabled))
                            HideDashboard();
                    });
                    v.RequestDisconnect=()=>Dispatcher.InvokeAsync(AskDisconnect);
                    v.Shown+=(_,_)=>{v.SetConserve(windowOptions.OptimizeHidden);if(hideWhenReady)v.Park();};
                    viewer=v;
                    System.Windows.Forms.Application.Run(v);
                    if(v.Failed)msg=v.FailureNote.Length>0?v.FailureNote:"Viewer connection lost. Check Desktop 2 before restarting any apps.";
                }
            }catch(Exception ex){msg=$"Could not open the viewer (0x{ex.HResult:X8}). See Help.";}
            Dispatcher.InvokeAsync(()=>{
                bool background=(!IsVisible||WindowState==WindowState.Minimized)&&!disconnecting&&tray!=null;
                StopMonitoring();
                lastViewer=TimeNote(signingOut?"Sign-out requested":disconnecting?"Viewer disconnected":msg);
                opening=false;viewer=null;disconnecting=false;hideWhenReady=false;UpdateSampling();
                if(quitting){Close();return;}
                if(!signingOut){
                    if(background){
                        Refresh();Alert(msg);
                        tray!.ShowBalloonTip(6000,"Desktop 2 disconnected","Open MultiSeat to reconnect. Check that your apps are still running.",System.Windows.Forms.ToolTipIcon.Warning);
                    }else{Restore();Alert(msg);}
                }
            });
        }){IsBackground=true};
        t.SetApartmentState(ApartmentState.STA);t.Start();
    }
    TextBlock? clipboardStatus;
    void UpdateClipboardStatus(){
        if(clipboardStatus==null)return;
        var active=viewer;
        string now=active?.Online==true?
            (active.ShareClipboard?"Current viewer has sharing on. ":"Current viewer has sharing off. "):"";
        clipboardStatus.Text=now+(Current.ShareClipboard?"On next connection. Both desktops can read copied data, even when hidden.":"Off next connection.");
    }
    void ClipboardSettings(){
        var toggle=ActionButton(Current.ShareClipboard?"Turn off":"Turn on",()=>{
            bool enable=!Current.ShareClipboard;
            if(!Commit(model.Update(model.Selected,Current with{ShareClipboard=enable})))return;
            Go(3);
            Alert("Clipboard sharing "+(enable?"enabled":"disabled")+" for the next connection. Existing connections stay unchanged.");
        });
        AutomationProperties.SetName(toggle,(Current.ShareClipboard?"Turn off":"Turn on")+" clipboard sharing for "+Current.Name);
        clipboardStatus=Row("\uE77F","Clipboard sharing", "", toggle);
        UpdateClipboardStatus();
    }
    int settingsPage;
    // Keep the selector and keyboard focus in place while replacing the rows below.
    void Sections(string group,string[] labels,int selected,Action<int> render){
        var strip=new WrapPanel{Margin=new Thickness(0,0,0,18)};
        Panel.Children.Add(strip);
        void Show(int index){
            while(Panel.Children.Count>1)Panel.Children.RemoveAt(Panel.Children.Count-1);
            Scroll.ScrollToTop();Notice.Visibility=Visibility.Collapsed;
            render(index);
        }
        for(int i=0;i<labels.Length;i++){
            int index=i;
            var choice=new RadioButton{Content=labels[i],GroupName=group,IsChecked=i==selected,
                Margin=new Thickness(0,0,5,0),Style=(Style)FindResource("WindowOption")};
            AutomationProperties.SetName(choice,labels[i]);
            choice.Checked+=(_,_)=>Show(index);
            strip.Children.Add(choice);
        }
        Show(selected);
    }
    void Settings(){
        var labels=remote?new[]{"Display","Privacy","App data","Updates"}:new[]{"Viewer","Privacy","Display & system","App data","Updates"};
        if(settingsPage>=labels.Length)settingsPage=0;
        Sections("SettingsCategory",labels,settingsPage,index=>{
            settingsPage=index;clipboardStatus=null;updateDisplay=null;
            switch(labels[index]){
                case "Viewer":WindowSettings();break;
                case "Privacy":
                    Copy("Sign-in and privacy",true);
                    PasswordSettings();
                    if(!remote)ClipboardSettings();
                    break;
                case "App data":DataSettings();break;
                case "Updates":UpdatesPage();break;
                default:DisplaySettings();break;
            }
        });
    }
    void DisplaySettings(){
        Copy("Display for "+Current.Name,true);
        Row("\uE7F4",Current.Size,Current.Hardware?"Hardware acceleration requested on reconnect.":"Windows graphics defaults on reconnect.",ActionButton("Edit profile",()=>Editor(model.Selected)));
        Row("\uE8A7","Desktop shortcut","Open the same app from both desktops.",ActionButton("Create shortcut",Shortcut));
        if(!remote)Row("\uE770","Windows child sessions",Program.Enabled switch{true=>"Enabled for this PC.",false=>"Disabled for this PC.",_=>"Unavailable on this PC."},
            Program.Enabled==null?null:ActionButton(Program.Enabled==true?"Disable":"Enable",()=>{
                if(Program.Busy()||opening){Alert("Disconnect the viewer and sign out of Desktop 2 before changing this setting.");return;}
                ChangeFeature(Program.Enabled!=true);
            }));
    }
    void DataSettings(){
        Copy("Local preferences",true);
        var reset=ActionButton("Reset data",()=>ResetLocalPreferences());
        reset.Foreground=Graphic.Ink("932E29");reset.Background=Graphic.Ink("FDEAE8");
        Row("\uE838","Local data","Profiles and window preferences are saved under %LOCALAPPDATA%\\MultiSeat\\Studio.",reset);
    }
    void ResetLocalPreferences(){
            if(MessageBox.Show(this,"Remove all saved sign-ins, profiles, app locations, window and display preferences for this Windows user? Apps and accounts will stay in place.","Reset data",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{
                if(Directory.Exists(dataFolder)){
                    if(File.GetAttributes(dataFolder).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
                    using var guard=WindowPreferences.Lock(dataFolder);
                    signIns.ForgetAll();DesktopPasswords.ForgetAll();
                    ResetTheme();
                    File.Delete(OptOutPath);
                    File.Delete(CleanupFile);
                    File.Delete(LocationFile(0));File.Delete(LocationFile(1));Array.Clear(browsed);
                    File.Delete(WindowPreferences.PathFor(dataFolder));
                    File.Delete(Profiles.FileName(dataFolder));File.Delete(Path.Combine(dataFolder,"display.json"));
                }
                windowOptions=new();reviewRequired=false;StopMonitoring();lastEvent="No app exits reported";PostViewer(v=>{v.StandardFrames();v.SetConserve(true);});model=Profiles.Default(new());launchMask=0;Go(3);Alert("Preferences cleared.");
            }catch{Alert("Could not clear preferences. Check folder permissions.");}
    }
    void Help(){
        string[] pages=remote?["Diagnostics","Getting started","Desktop 2 resources"]:
            ["Diagnostics","Getting started","Desktop 2 resources","Performance"];
        Sections("SupportCategory",pages,openPerformance&&!remote?3:0,index=>{
            CancelMeasurement();
            if(index==0)SessionCheck();else if(index==1)QuickStart();else if(index==2)ReviewResources();else PerformancePage();
        });
    }
    void QuickStart(){
        Heading("Quick start","Open MultiSeat - Bee Swarm on your PC, then open it again inside Desktop 2. Check Run as before launching.");
        var resources=new WrapPanel{Margin=new Thickness(0,0,0,14)};
        for(int i=0;i<2;i++){int index=i;var guide=Secondary(appNames[i]+" guide",()=>Guide(index));guide.Margin=new Thickness(0,0,10,0);resources.Children.Add(guide);}
        Panel.Children.Add(resources);
        void Answer(string title,string answer){
            var content=Label(answer);
            content.Margin=new Thickness(21,8,15,12);
            Panel.Children.Add(new Expander{Header=title,Content=content,Padding=new Thickness(6),Margin=new Thickness(0,3,0,3)});
        }
        Answer("Which account runs my apps?","Profiles choose the Windows user for apps. Desktop 2 stays under your current sign-in. Check your Roblox account inside Roblox and your preset in Revolution.");
        Answer("Why does Windows ask for a password?","Desktop 2 uses your current Windows account. Save its password under Settings → Privacy → Desktop 2 sign-in on the main dashboard. Separate app accounts have their own sign-ins.");
        Answer("How do I keep the game running?","Use Hide to tray. Click the orange tray icon to return. Disconnect or Quit may stop the game. Shut down Desktop 2 closes its apps.");
        Answer("How can I reduce Desktop 2 overhead?","On the main dashboard, open Help → Performance to compare the viewer open and hidden. Use Macro mode for the next connection. Inside Desktop 2, review optional apps under Desktop 2 resources.");
        Answer("Can I watch while I use my PC?","Choose Mini view to keep Desktop 2 above other windows. Full view restores the previous size. Profiles share one local Desktop 2.");
        Answer("How does Desktop 2 work?","MultiSeat uses local Windows RDP. Both sessions share this PC’s hardware. When using the same account, they also share files and settings. Close Revolution on your main desktop first.");
        Answer("Why is detection off?","Try 1920 × 1080. Check that display scaling inside Desktop 2 is 100%. If problems only happen while hidden, turn off frame saving.");
        Answer("How do I copy and paste?","Enable clipboard sharing in Settings > Privacy before connecting. Apps on both desktops can access copied data even while hidden.");
        Answer("Why can’t I connect?","Use a compatible Windows PC with the Remote Desktop client. Enable child sessions in Set up. If another viewer is connected, use that window.");
        Answer("How do I remove my data?","Choose Settings > App data > Reset data to clear saved sign-ins and profiles. Before uninstalling, save your work, sign out of Desktop 2 and quit MultiSeat from the tray.");
    }
    static bool FixedPath(string path)=>Path.IsPathFullyQualified(path)&&path.Length>=5&&
        path[1]==':'&&path[2]=='\\'&&path.IndexOf(':',2)<0&&new DriveInfo(path[..3]).DriveType==DriveType.Fixed;
    static bool PlainParents(DirectoryInfo? dir){
        for(;dir!=null;dir=dir.Parent)
            if(!dir.Exists||(dir.Attributes&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }
    static bool ValidLocalFolder(string folder){
        try{return FixedPath(folder)&&PlainParents(new DirectoryInfo(folder));}
        catch{return false;}
    }
    internal static bool ValidLocal(string file,string expected){
        try{
            if(!FixedPath(file)||!string.Equals(Path.GetFileName(file),expected,StringComparison.OrdinalIgnoreCase))return false;
            var info=new FileInfo(file);
            return info.Exists&&(info.Attributes&FileAttributes.ReparsePoint)==0&&PlainParents(info.Directory);
        }catch{return false;}
    }
    internal static bool AccountOK(string text)=>Regex.IsMatch(text,@"\A[A-Za-z0-9_][A-Za-z0-9_ .-]{0,19}\z")&&text==text.Trim()&&!text.EndsWith('.');
    void Shortcut(){
        if(!production)return;
        string folder=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string link=Path.Combine(folder,"MultiSeat Profiles.lnk");
        try{
            if(!Directory.Exists(folder)||File.Exists(link)||Directory.Exists(link)){
                Alert("Desktop unavailable or MultiSeat shortcut already present. No changes made.");return;
            }
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!)!;
            dynamic entry=shell.CreateShortcut(link);
            entry.TargetPath=AppUpdates.StablePath;
            entry.IconLocation=AppUpdates.StablePath+",0";
            entry.WorkingDirectory=Path.GetDirectoryName(AppUpdates.StablePath)!;
            entry.Save();
            Alert("Shortcut created. Open MultiSeat on Desktop 2 to see your installed apps.");
        }catch{Alert("Couldn't create the shortcut. Open MultiSeat.exe from its folder instead.");}
    }
    void RunAs(string account,int mask){
        if(!production||!Program.Remote||LocalAccount.Check(account,out _)==null||mask<1||mask>3)return;
        if(!SameLaunchProfile(model)){Alert("Profile changed. Reopen Launch apps.");return;}
        var exe=AppUpdates.StablePath;
        if(!ValidLocal(exe,Path.GetFileName(exe))){Alert("Use a local folder both users can read.");return;}
        try{
            var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"runas.exe")){
                UseShellExecute=true,WorkingDirectory=Environment.SystemDirectory
            };
            psi.ArgumentList.Add("/profile");
            psi.ArgumentList.Add($"/user:{Environment.MachineName}\\{account}");
            psi.ArgumentList.Add($"\"{exe}\" --signed-in-apps {mask}");
            Process.Start(psi);Alert("Enter the password in Windows RunAs. Characters stay invisible.");
        }catch{Alert("Windows could not open RunAs. Check your local account and Secondary Logon service.");}
    }
}
