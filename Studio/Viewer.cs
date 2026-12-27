using System;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Studio;

[ComImport, Guid("302D8188-0052-4807-806A-362B628F9AC5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Extended {
    void Put([MarshalAs(UnmanagedType.BStr)] string key,[In,MarshalAs(UnmanagedType.Struct)] ref object value);
    void Get([MarshalAs(UnmanagedType.BStr)] string key,[Out,MarshalAs(UnmanagedType.Struct)] out object value);
}

// IMsTscNonScriptable begins with put_ClearTextPassword(BSTR). Keep the
// transient BSTR out of managed strings and clear it immediately after the call.
[ComImport,Guid("C1E6743A-41C1-4A74-832A-0DD06C1C7A0E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface LocalPasswordSink {
    void SetPassword(nint value);
}

sealed class Host() : AxHost("A0C63C30-F08D-4AB4-907C-34905D770C7D") {
    internal const string ClassId="A0C63C30-F08D-4AB4-907C-34905D770C7D";
    internal dynamic Client=>GetOcx()??throw new InvalidOperationException();
    internal void ApplyLocalPassword(System.Security.SecureString password){
        var control=(object)Client;
        ((Extended)control).Get("ConnectToChildSession",out object child);
        if(child is not true||!string.Equals((string)Client.Server,"localhost",StringComparison.OrdinalIgnoreCase)
            ||(int)Client.Connected!=0||password.Length is <1 or >256)throw new InvalidOperationException();
        var sink=(LocalPasswordSink)control;
        var ptr=Marshal.SecureStringToBSTR(password);
        try{sink.SetPassword(ptr);}
        finally{Marshal.ZeroFreeBSTR(ptr);}
    }
    internal bool ScaleRequested {get;private set;}
    // SmartSizing changes the local picture only. Negotiate the child's DPI
    // separately, before Connect, even when the console uses a higher scale.
    static bool RequestNativeScale(Extended settings){
        const uint percent=100; // RDP expects VT_UI4, not VT_I4.
        try{
            object desktop=percent,device=percent;
            settings.Put("DesktopScaleFactor",ref desktop);
            settings.Put("DeviceScaleFactor",ref device);
            settings.Get("DesktopScaleFactor",out object d);
            settings.Get("DeviceScaleFactor",out object v);
            return d is uint a && a==percent && v is uint b && b==percent;
        }catch(COMException){return false;}
    }
    internal const int TrimEffects=0x01|0x02|0x04|0x20; // Wallpaper, full-window drag, menu animation, cursor shadow.
    internal bool EffectsReduced {get;private set;}
    internal bool AudioDisabled {get;private set;}
    internal bool Configure(Options options,bool shareClipboard,bool macroMode,bool silent){
        dynamic client=Client;
        var settings=(Extended)Client;
        void Set(string key){
            object value=true;
            settings.Put(key,ref value);
        }
        Set("ConnectToChildSession");
        client.Server="localhost";
        bool fallback=false;
        if(options.Hardware){
            foreach(var key in new[]{"EnableFrameBufferRedirection","EnableHardwareMode"}){
                try{Set(key);}catch(COMException){fallback=true;}
            }
        }
        client.DesktopWidth=options.Width;
        client.DesktopHeight=options.Height;
        client.ColorDepth=32;
        dynamic advanced=client.AdvancedSettings7;
        // Only request these settings for this connection, never edit Windows policy.
        if(macroMode){
            try{
                int flags=advanced.PerformanceFlags;
                advanced.PerformanceFlags=flags|TrimEffects;
                EffectsReduced=((int)advanced.PerformanceFlags&TrimEffects)==TrimEffects;
            }catch(Exception e) when(e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){}
        }
        if(silent){
            try{
                dynamic secured=client.SecuredSettings2;
                secured.AudioRedirectionMode=2;
                AudioDisabled=(int)secured.AudioRedirectionMode==2;
            }catch(Exception e) when(e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){}
        }
        advanced.SmartSizing=true;
        advanced.EnableCredSspSupport=true;
        client.UserName=Environment.UserName;
        client.Domain=Environment.MachineName;
        advanced.RedirectDrives=false;
        advanced.RedirectPrinters=false;
        advanced.RedirectClipboard=shareClipboard;
        advanced.RedirectSmartCards=false;
        advanced.RedirectPorts=false;
        advanced.EnableAutoReconnect=false;
        ScaleRequested=RequestNativeScale(settings);
        settings.Get("ConnectToChildSession",out object local);
        if(local is not true||advanced.RedirectDrives||advanced.RedirectPrinters||(bool)advanced.RedirectClipboard!=shareClipboard||advanced.RedirectSmartCards||advanced.RedirectPorts)
            throw new InvalidOperationException("Local settings unavailable.");
        return fallback;
    }
}

sealed partial class Viewer:Form {
    readonly Host host=new();
    internal SignIns? ConnectionPasswords;
    Guid desktopAttempt;
    bool UseDesktopPassword(){
        if(ConnectionPasswords==null||testing||Program.Remote||Program.Admin)return false;
        string sid=Shell.DesktopSid();
        if(!ConnectionPasswords.Exists(sid))return false;
        try{
            if(ConnectionPasswords.Paused(sid)){
                status.Text="Saved sign-in paused. Use Windows sign-in or replace the saved password.";
                return false;
            }
            desktopAttempt=ConnectionPasswords.BeginDesktopAttempt(sid);
            using var password=ConnectionPasswords.Open(sid);
            host.ApplyLocalPassword(password);
            return true;
        }catch(Exception ex) when(ex is System.IO.IOException or System.Security.Cryptography.CryptographicException or
            UnauthorizedAccessException or COMException or InvalidCastException or InvalidOperationException){
            desktopAttempt=Guid.Empty;
            status.Text="Saved password unavailable. Use Windows sign-in.";
            return false;
        }
    }
    internal bool MacroMode {get;}
    internal bool SilentRequested {get;}
    internal bool EffectsReduced=>host.EffectsReduced;
    internal bool AudioDisabled=>host.AudioDisabled;
    internal static int OpeningWidth(int source,int available,bool macro)=>Math.Min(Math.Min(source,Math.Max(16,available)),macro?960:int.MaxValue);
    internal bool ScaleRequested=>host.ScaleRequested;
    readonly Label status=new(){AutoSize=false,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(17,0,0,0)};
    readonly Timer timer=new(){Interval=500};
    readonly Stopwatch age=new();
    readonly ConnectionHealth health=new();
    internal volatile bool Verifying;
    bool live,ending;
    bool conserve;
    bool watching;
#if UI_PREVIEW
    internal int WatchChecks,WatchSuccess;
#endif
    volatile int childId;
    internal int SessionId=>childId;
    internal bool OutputPaused=>controlParked;
    internal volatile string FailureNote="";
    const int WmSessionChange=0x02B1;
    [DllImport("wtsapi32.dll")] static extern bool WTSRegisterSessionNotification(nint handle,int flags);
    [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(nint handle);
    internal static int PollMs(bool online,bool parked,bool conserve,bool events,bool macro=false)=>
        !online?500:parked?(conserve&&events?15000:3000):macro&&events?5000:1000;
    internal static bool RelevantChange(int id,nint source,nint change)=>
        id>0&&source==id&&((int)change is 2 or 4 or 6);
    void Unwatch(){
        if(watching&&IsHandleCreated)WTSUnRegisterSessionNotification(Handle);
        watching=false;
    }
    protected override void OnHandleDestroyed(EventArgs e){
        Unwatch();
        base.OnHandleDestroyed(e);
    }
    internal void SetConserve(bool value){
        conserve=value;SetCadence();
    }
    void SetCadence(){
        // Keep the child rendering. Change only the local connection monitor.
        bool needEvents=Online&&(Parked?conserve:MacroMode)&&!ending&&!failed;
        if(needEvents&&!watching&&IsHandleCreated)
            watching=WTSRegisterSessionNotification(Handle,1);
        else if(!needEvents)Unwatch();
        timer.Interval=Verifying?500:PollMs(Online,Parked,conserve,watching,MacroMode);
    }
    volatile bool failed;
    FormWindowState previous=FormWindowState.Normal;
    long connectedAt=Environment.TickCount64;
    internal string Resolution {get;}
    internal bool ShareClipboard {get;}
    internal long ConnectedSeconds=>Math.Max(0,(Environment.TickCount64-System.Threading.Interlocked.Read(ref connectedAt))/1000);
    internal static bool IsMinimize(int message,nint command)=>message==0x0112 && ((long)command&0xfff0)==0xf020;
    protected override void WndProc(ref Message m){
        // Verify an event against the RDP client before acting. The notification alone never closes anything.
        if(m.Msg==WmSessionChange&&watching&&RelevantChange(childId,m.LParam,m.WParam)&&!ending)
            timer.Interval=250;
        if(IsMinimize(m.Msg,m.WParam)&&!ending&&!failed){
            ParkFromViewer();
            return;
        }
        base.WndProc(ref m);
    }
    internal volatile bool Parked,Online;
    internal volatile int ViewRevision;
    internal Action? Changed;
    internal Action? RequestDisconnect;

    // A viewer action may also park an idle dashboard. Internal tests and
    // the dashboard’s explicit Hide viewer command leave the dashboard alone.
    internal Action? UserParked;
    void ParkFromViewer(){
        bool notify=Online&&MacroMode&&conserve&&!Parked&&!TestingFrames&&!Verifying;
        Park();
        if(notify&&Parked)UserParked?.Invoke();
    }
    // Start the requested measurement on the viewer STA. A comparison must
    // never suspend screen delivery, even if the saved preference requests it.
    internal bool PrepareSample(bool hidden){
        if(ending||failed||!Online||Verifying||TestingFrames||IsDisposed)return false;
        if(hidden){
            if(Parked&&controlParked)ResumeOutput();
            if(!Parked)ParkCore(false);
        }else RevealCore();
        return Parked==hidden&&!controlParked;
    }
    internal void Park(){
        CancelTest();
        // A second Hide during the temporary test must restore the embedded control.
        // Leave the outer window hidden and the Windows session connected.
        if(Parked&&!ReduceFrames&&controlParked&&!failed&&!ending){
            ResumeOutput();
            Changed?.Invoke();
            return;
        }
        ParkCore(ReduceFrames);
    }
    [DllImport("user32.dll")] static extern bool ShowWindow(nint handle,int command);
    [DllImport("user32.dll")] static extern bool IsIconic(nint handle);
    Rectangle activeBounds;
    volatile bool controlParked;
    internal void EnableReducedFrames(){
        ReduceFrames=true;
        ApplyHiddenFrames();
        Changed?.Invoke();
    }
    void ApplyHiddenFrames(){
        if(Parked&&ReduceFrames&&!TestingFrames&&!Verifying&&!ending&&!failed)PauseOutput();
    }
    // Suppressing the RDP stream can leave a vision macro looking at a stale frame.
    // Unknown app ownership or an unreadable snapshot also keeps delivery live.
    internal static bool KeepFrames(int? apps)=>apps is not (0 or 1);
    bool NeedsFrames()=>!testing&&!TestingFrames&&KeepFrames(childId>0?AppPresence.Snapshot(childId):null);
    void PauseOutput(){
        if(!Online||!host.IsHandleCreated||controlParked)return;
        if(NeedsFrames()){
            frameSummary="Live frames kept for macro detection";
            return;
        }
        activeBounds=host.Bounds;
        ShowWindow(host.Handle,7); // SW_SHOWMINNOACTIVE on the embedded RDP window
        controlParked=IsIconic(host.Handle);
        if(!controlParked){
            ReduceFrames=false;
            frameSummary="Control unavailable · Using standard hide";
        }
    }
    void ResumeOutput(){
        if(!controlParked)return;
        controlParked=false;
        if(!host.IsHandleCreated||host.IsDisposed)return;
        ShowWindow(host.Handle,9); // SW_RESTORE
        host.Bounds=activeBounds;
        host.Invalidate();
    }
    void ParkCore(bool minimize){
        if(ending||failed||Parked)return;
        if(WindowState!=FormWindowState.Minimized)previous=WindowState;
        ViewRevision++;
        Parked=true;
        if(minimize)PauseOutput();
        Hide();SetCadence();
        Changed?.Invoke();
    }
    internal void Reveal(){
        CancelTest();
        RevealCore();
    }
    void RevealCore(){
        if(ending)return;
        ResumeOutput();
        if(!Visible)Show();
        if(WindowState==FormWindowState.Minimized)WindowState=previous;
        if(Parked)ViewRevision++;
        Parked=false;SetCadence();
        Activate();Changed?.Invoke();
    }
    internal void EndConnection(){
        if(ending)return;
        ending=true;CancelTest();
        Close();
    }

    internal static Rectangle FitBounds(Size area){
        int w=Math.Min(area.Width,area.Height*16/9);
        if(w<16)return Rectangle.Empty;
        int h=w*9/16;
        return new Rectangle((area.Width-w)/2,(area.Height-h)/2,w,h);
    }
    internal volatile bool Mini;
    readonly bool testing;
    Rectangle normalBounds;
    bool wasMaximized;
    readonly Button miniButton=new(){Text="Mini view",Dock=DockStyle.Right,Width=102,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,Enabled=false};
    readonly Button close=new(){Text="Disconnect",Dock=DockStyle.Right,Width=116,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(47,49,57),Cursor=Cursors.Hand};
    readonly Button help=new(){Text="Launch help",Dock=DockStyle.Right,Width=110,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
    readonly Panel bar=new(){Height=48,Dock=DockStyle.Top,BackColor=Color.FromArgb(27,29,34)};
    internal static Rectangle MiniBounds(Rectangle work,Size chrome,int toolbar){
        int width=Math.Min(Math.Clamp(work.Width/3,440,700),Math.Max(16,work.Width-chrome.Width-24));
        int h=Math.Max(9,work.Height-toolbar-chrome.Height-24);
        width=Math.Min(width,h*16/9);
        var box=new Size(width+chrome.Width,width*9/16+toolbar+chrome.Height);
        return new Rectangle(work.Right-box.Width-12,work.Bottom-box.Height-12,box.Width,box.Height);
    }
    internal void SetMini(bool enabled){
        if(ending||IsDisposed||Mini==enabled||enabled&&(failed||!Online||Verifying||TestingFrames))return;
        if(Parked)Reveal();
        ViewRevision++;
        Mini=enabled;
        if(enabled){
            wasMaximized=WindowState==FormWindowState.Maximized;
            if(wasMaximized)WindowState=FormWindowState.Normal;
            normalBounds=Bounds;
        }
        var work=Screen.FromControl(this).WorkingArea;
        SuspendLayout();
        try{
            TopMost=enabled;
            MinimumSize=enabled?new Size(360,250):new Size(620,420);
            help.Visible=close.Visible=!enabled;
            bar.Height=enabled?36:48;
            miniButton.Text=enabled?"Full view":"Mini view";
            if(enabled){
                var target=MiniBounds(work,Size-ClientSize,bar.Height);
                if(testing)target.Location=normalBounds.Location;
                Bounds=target;
            }
            else{
                if(WindowState==FormWindowState.Maximized)WindowState=FormWindowState.Normal;
                if(!testing&&!Screen.AllScreens.Any(s=>s.WorkingArea.IntersectsWith(normalBounds)))
                    normalBounds.Location=work.Location;
                Bounds=normalBounds;
                if(wasMaximized)WindowState=FormWindowState.Maximized;
            }
        }finally{ResumeLayout(true);}
        Changed?.Invoke();
    }
    public Viewer(Options options,bool probe=false,bool shareClipboard=false,bool conserve=true,bool macroMode=false,bool silent=false){
        MacroMode=macroMode;SilentRequested=silent;
        testing=probe;
        this.conserve=conserve;
        ShareClipboard=shareClipboard;
        Resolution=$"{options.Width} × {options.Height}";
        Text=macroMode?"Desktop 2   /   Macro mode   /   MultiSeat":"Desktop 2   /   MultiSeat";
        Icon=Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        Font=new Font("Segoe UI",10);
        StartPosition=FormStartPosition.CenterScreen;
        ForeColor=Color.White;BackColor=Color.FromArgb(23,24,27);
        miniButton.FlatAppearance.BorderSize=0;
        miniButton.BackColor=Color.FromArgb(42,44,51);
        miniButton.Click+=(_,_)=>SetMini(!Mini);
        close.FlatAppearance.BorderSize=0;
        close.Click+=(_,_)=>{if(failed||!live)EndConnection();else RequestDisconnect?.Invoke();};
        var park=new Button{Text="Hide to tray",Dock=DockStyle.Right,Width=122,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(55,79,201),Cursor=Cursors.Hand,Enabled=true};
        park.FlatAppearance.BorderSize=0;
        park.Click+=(_,_)=>ParkFromViewer();
        help.BackColor=bar.BackColor;
        help.FlatAppearance.BorderSize=0;
        help.Click+=(_,_)=>MessageBox.Show(this,
            "For repeated sign-in prompts, use Settings → Privacy → Desktop 2 sign-in on the main dashboard. Use your Windows password, not a PIN.\n\n"+
            "1. Open MultiSeat - Bee Swarm inside Desktop 2.\n\n"+
            "2. Check Run as, then launch your apps.\n\n"+
            "3. Click Start in Revolution after Bee Swarm loads.\n\n"+
            "Mini view stays on top. Hide to tray keeps the session connected.",
            "Bee Swarm + Revolution",MessageBoxButtons.OK,MessageBoxIcon.Information);
        park.AccessibleDescription="Hide the window and keep this desktop connected.";
        close.AccessibleDescription="Disconnect the session. This can interrupt apps.";
        miniButton.AccessibleDescription="Toggle the always-on-top viewer.";
        close.ForeColor=Color.FromArgb(255,203,200);
        close.FlatAppearance.MouseOverBackColor=Color.FromArgb(89,45,52);
        bar.Controls.Add(help);
        bar.Controls.Add(miniButton);
        bar.Controls.Add(park);
        status.AutoEllipsis=true;
        bar.Controls.Add(status);bar.Controls.Add(close);
        bar.Controls.SetChildIndex(status,0);
        var area=new Panel{Dock=DockStyle.Fill};
        ((ISupportInitialize)host).BeginInit();
        area.Controls.Add(host);
        Controls.Add(area);Controls.Add(bar);
        ((ISupportInitialize)host).EndInit();
        // Limit control layout during live edge drags only. Frame delivery is unchanged.
        bool sizing=false;
        var resizeTick=new Timer{Interval=32};
        void Fit(){
            if(controlParked||ending||host.IsDisposed)return;
            var target=FitBounds(area.ClientSize);
            if(!target.IsEmpty&&target!=host.Bounds)host.Bounds=target;
        }
        resizeTick.Tick+=(_,_)=>{resizeTick.Stop();Fit();};
        ResizeBegin+=(_,_)=>sizing=true;
        ResizeEnd+=(_,_)=>{sizing=false;resizeTick.Stop();Fit();};
        area.Resize+=(_,_)=>{
            if(sizing){if(!MacroMode&&!resizeTick.Enabled)resizeTick.Start();}
            else Fit();
        };
        VisibleChanged+=(_,_)=>{if(Visible)Fit();else resizeTick.Stop();};
        Disposed+=(_,_)=>resizeTick.Dispose();
        var screen=Screen.PrimaryScreen!.WorkingArea;
        int width=OpeningWidth(options.Width,Math.Min(screen.Width-60,(screen.Height-112)*16/9),MacroMode);
        MinimumSize=new Size(620,420);
        ClientSize=new Size(width,width*9/16+bar.Height);
        Fit();
        void Fail(string message){
            if(Mini)SetMini(false);
            miniButton.Enabled=false;
            FailureNote=message;Verifying=false;timer.Stop();Unwatch();CancelTest();failed=true;Online=false;park.Enabled=false;
            Changed?.Invoke();
            status.Text=message;
            close.Text="Close";
        }
        if(probe){ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;Location=new Point(-9000,-9000);}
        string label="",savingLabel="";
        Shown+=(_,_)=>{
            try{
                bool fallback=host.Configure(options,ShareClipboard,MacroMode,SilentRequested);
                label=$"Desktop 2   ·   {Resolution}"+(ShareClipboard?"   ·   Clipboard on":"   ·   Connected")+(fallback?"   ·   Standard graphics":"");
                if(SilentRequested){
                    Text+=AudioDisabled?"   ·   Audio off":"   ·   Audio setting unavailable";
                }
                if(MacroMode&&!EffectsReduced)Text+="   ·   Standard effects";
                if(!ScaleRequested)label+="   ·   Check scale in Desktop 2";
                savingLabel=label+"   ·   Frame saving when safe";
                if(probe){
                    // Local control contract test. No saved passwords, login or Connect call.
                    using(var sample=new System.Security.SecureString()){
                        sample.AppendChar('x');sample.MakeReadOnly();
                        host.ApplyLocalPassword(sample);
                    }
                    dynamic tested=host.Client;
                    if((int)tested.DesktopWidth!=options.Width||(int)tested.DesktopHeight!=options.Height||
                       (int)tested.ColorDepth!=32||!(bool)tested.AdvancedSettings7.SmartSizing)
                        throw new InvalidOperationException();
                    if(MacroMode&&host.Width>960)throw new InvalidOperationException();
                    if(MacroMode){
                        var start=ClientSize;
                        var before=host.Bounds;
                        OnResizeBegin(EventArgs.Empty);
                        ClientSize=new Size(start.Width+80,start.Height+45);
                        if(host.Bounds!=before||resizeTick.Enabled)throw new InvalidOperationException();
                        OnResizeEnd(EventArgs.Empty);
                        if(host.Bounds!=FitBounds(area.ClientSize))throw new InvalidOperationException();
                        ClientSize=start;
                        if(host.Bounds!=before)throw new InvalidOperationException();
                    }
                    // Exercise the real minimize command before the handshake and once online.
                    void Minimize(){
                        var m=Message.Create(Handle,0x0112,0xf020,0);
                        WndProc(ref m);
                        if(!Parked||Visible||ending||timer.Interval!=PollMs(Online,true,conserve,watching))throw new InvalidOperationException();
                        if(Online){
#if UI_PREVIEW
                            WatchChecks++;if(watching)WatchSuccess++;
#endif
                            if(watching){
                                childId=3;
                                var unrelated=Message.Create(Handle,WmSessionChange,4,5);
                                WndProc(ref unrelated);
                                if(timer.Interval!=15000)throw new InvalidOperationException();
                                var relevant=Message.Create(Handle,WmSessionChange,4,3);
                                WndProc(ref relevant);
                                if(timer.Interval!=250||!Online||!Parked)throw new InvalidOperationException();
                                childId=0;
                            }
                        }
                        SetConserve(false);
                        if(watching||timer.Interval!=(Online?3000:500))throw new InvalidOperationException();
                        SetConserve(true);
                        Reveal();
                        if(Parked||!Visible||watching&&(!MacroMode||!Online)||timer.Interval!=PollMs(Online,false,true,watching,MacroMode)||WindowState==FormWindowState.Minimized)throw new InvalidOperationException();
                        if(watching){
                            childId=3;
                            var change=Message.Create(Handle,WmSessionChange,4,3);
                            WndProc(ref change);
                            if(timer.Interval!=250||Parked||!Online)throw new InvalidOperationException();
                            childId=0;SetCadence();
                        }
                    }
                    Minimize();
                    // Hiding before sign-in should honour only the user's tested preference.
                    Park();
                    Online=true;
                    ApplyHiddenFrames();
                    if(controlParked||!Parked||Visible)throw new InvalidOperationException();
                    EnableReducedFrames();
                    if(!controlParked||Visible||!Parked)throw new InvalidOperationException();
                    StandardFrames();
                    if(controlParked||!Parked||Visible)throw new InvalidOperationException();
                    Reveal();
                    var beforeMini=Bounds;
                    var originalResolution=Resolution;
                    SetMini(true);
                    if(!Mini||!TopMost||close.Visible||help.Visible||!Online)throw new InvalidOperationException();
                    Location=beforeMini.Location;
                    Minimize();
                    if(!Mini||!TopMost||!Online)throw new InvalidOperationException();
                    SetMini(false);
                    if(Mini||TopMost||Bounds!=beforeMini||!close.Visible||Resolution!=originalResolution)throw new InvalidOperationException();
                    for(int cycle=0;cycle<10;cycle++)Minimize();
                    if(!Online)throw new InvalidOperationException();
                    ReduceFrames=true;
                    if(!PrepareSample(true)||!Parked||OutputPaused||Visible||
                        !PrepareSample(false)||Parked||!Visible||!ReduceFrames)throw new InvalidOperationException();
                    for(int cycle=0;cycle<3;cycle++){
                        Park();
                        if(Visible||!Parked||!controlParked||!Online)throw new InvalidOperationException();
                        Reveal();
                        if(Parked||!Visible||controlParked||IsIconic(host.Handle)||WindowState!=FormWindowState.Normal||!Online)throw new InvalidOperationException();
                    }
                    Park();
                    StandardFrames();
                    if(!Parked||Visible||controlParked||IsIconic(host.Handle)||!Online)throw new InvalidOperationException();
                    Reveal();
                    using(var sim=new System.Threading.CancellationTokenSource()){
                        run=sim;TestingFrames=true;ReduceFrames=false;ParkCore(true);
                        if(!controlParked)throw new InvalidOperationException();
                        Park();
                        if(!sim.IsCancellationRequested||!Parked||Visible||controlParked||IsIconic(host.Handle)||!Online)
                            throw new InvalidOperationException();
                        Reveal();run=null;TestingFrames=false;
                    }
                    int notifications=0;
                    UserParked=()=>notifications++;
                    Park();Reveal();
                    if(notifications!=0)throw new InvalidOperationException();
                    var attempt=new FormClosingEventArgs(CloseReason.UserClosing,false);
                    OnFormClosing(attempt);
                    if(!attempt.Cancel||!Parked||Visible||!Online||notifications!=(MacroMode&&conserve?1:0))failed=true;
                    Reveal();
                    if(Parked||!Visible||!Online)failed=true;
                    EndConnection();return;
                }
                if(Program.Enabled!=true||Program.Remote)throw new InvalidOperationException();
                status.Text="Connecting to Desktop 2 on this PC…";
                if(UseDesktopPassword())status.Text="Connecting with your saved Desktop 2 sign-in…";
                host.Client.Connect();
                live=true;
                age.Start();
                timer.Start();
            }catch(Exception e){
                Fail($"Connection unavailable (0x{e.HResult:X8}). Close this window and check Help.");
                if(probe)EndConnection();
            }
        };
        timer.Tick+=(_,_)=>{
            try{
                int state=host.Client.Connected;
                int id=Program.Child;
                var decision=health.Observe(age.ElapsedMilliseconds,state,id,childId);
                if(decision==ConnectionResult.Ready){
                    if(Verifying){Verifying=false;SetCadence();Changed?.Invoke();}
                    if(!Online){
                        if(desktopAttempt!=Guid.Empty){
                            try{ConnectionPasswords?.Connected(Shell.DesktopSid(),desktopAttempt);}
                            catch(Exception){/* Keep auto sign-in paused if storage is unavailable. */}
                            desktopAttempt=Guid.Empty;
                        }
                        System.Threading.Interlocked.Exchange(ref connectedAt,Environment.TickCount64);
                        childId=id;Online=true;ApplyHiddenFrames();SetCadence();park.Enabled=true;miniButton.Enabled=true;Changed?.Invoke();
                    }
                    if(timer.Interval==250)SetCadence();
                    if(Parked){
                        // Reuse the slow session health tick if an app starts while hidden.
                        if(controlParked&&ReduceFrames&&!TestingFrames&&NeedsFrames()){
                            ResumeOutput();
                            frameSummary="Live frames restored for macro detection";
                            Changed?.Invoke();
                        }
                        return;
                    }
                    string message=stage.Length>0?stage:Mini?"Desktop 2":ReduceFrames?savingLabel:label;
                    if(status.Text!=message)status.Text=message;

                    return;
                }
                switch(decision){
                    case ConnectionResult.Retry:
                        if(!Verifying){ViewRevision++;Verifying=true;CancelTest();Changed?.Invoke();}
                        status.Text="Checking the Windows session…";
                        timer.Interval=500;
                        break;
                    case ConnectionResult.Changed:
                        Fail("Windows changed sessions. Close the viewer and reconnect.");break;
                    case ConnectionResult.Unverified:
                        Fail("Windows could not verify Desktop 2. Check the session before reconnecting.");break;
                    case ConnectionResult.Ended:
                        FailureNote="Windows ended the viewer connection.";live=false;Online=false;failed=true;
                        EndConnection();break;
                    case ConnectionResult.TimedOut:
                        Fail("Connection timed out. Close the viewer to try again.");break;
                }
            }catch(Exception e){Fail($"Could not read the session (0x{e.HResult:X8}).");}
        };
        FormClosing+=(_,e)=>{
            if(!ending&&e.CloseReason==CloseReason.UserClosing&&!failed){
                e.Cancel=true;
                ParkFromViewer();
                return;
            }
            Online=false;CancelTest();
            timer.Stop();Unwatch();
            if(live)try{host.Client.Disconnect();}catch(COMException){}
        };
        FormClosed+=(_,_)=>timer.Dispose();
        Resize+=(_,_)=>{
            if(!ending&&!failed&&!Parked){
                if(WindowState==FormWindowState.Minimized)ParkFromViewer();
                else previous=WindowState;
            }
        };
    }
    internal bool Failed=>failed;
}
