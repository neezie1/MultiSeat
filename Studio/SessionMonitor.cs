using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Studio;

// A process must have been observed here before it can be reported missing.
// Two consecutive successful samples must agree. Unreadable samples break the streak.
internal sealed class AppWatch {
    int session,seen,missing;
    internal void Reset(){session=seen=missing=0;}
    internal int Sample(int id,int? mask){
        if(id<=0||session!=id){Reset();session=id;}
        if(id<=0||mask is not (>=0 and <=3)){missing=0;return 0;}
        seen|=mask.Value;
        int absent=seen & ~mask.Value;
        int notify=absent & missing;
        seen&=~notify;
        missing=absent & ~notify;
        return notify;
    }
}

public partial class Shell {
    readonly AppWatch watch=new();
    readonly DispatcherTimer watchTimer=new(){Interval=TimeSpan.FromSeconds(20)};
    int watchGeneration;
    bool watchingApps;
    Viewer? watched;
    string lastEvent="No app exits reported";
    string lastViewer="No connection attempts yet";
    static string TimeNote(string message)=>$"{DateTime.Now:HH:mm:ss}   ·   {message}";
    static string AppLabel(int mask)=>mask switch{1=>"Roblox",2=>"Revolution",3=>"Roblox and Revolution",_=>"Neither app"};
    static string AppSummary(int? mask)=>mask switch{
        null=>"Could not read processes",0=>"Neither app detected",_=>AppLabel(mask.Value)+" detected"};
    readonly AppPresence presence=new();
    int? ReadApps(int id)=>presence.Read(id)??ReadAppsLegacy(id);
    // Dispatcher-owned. Overlapping requests for one session share the same work.
    Task<int?>? pendingApps;
    int pendingSession;
    Task<int?> QueryApps(int id){
        if(pendingSession==id&&pendingApps is {IsCompleted:false})return pendingApps;
        pendingSession=id;
        return pendingApps=Task.Run(()=>ReadApps(id));
    }
    int? ReadAppsLegacy(int id){
        if(id<=0)return null;
        try{
            int mask=0;
            for(int i=0;i<files.Length;i++)
                if(Running(Path.GetFileNameWithoutExtension(files[i]),id))mask|=1<<i;
            return mask;
        }catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or UnauthorizedAccessException){return null;}
    }
    void StartMonitoring(){
        watchTimer.Tick+=async (_,_)=>await PollWatch();
        Closed+=(_,_)=>{StopMonitoring();presence.Dispose();};
    }
    void StopMonitoring(){
        watchTimer.Stop();watch.Reset();watched=null;watchGeneration++;
    }
    void SyncMonitoring(){
        var v=viewer;
        if(!production||remote||tray==null||!windowOptions.AppAlerts||shutdown||quitting||
           v is not {Online:true,Failed:false}){StopMonitoring();return;}
        if(v==watched)return;
        StopMonitoring();
        watched=v;
        watchTimer.Start();
        _=PollWatch();
    }
    async Task PollWatch(){
        var v=watched;
        if(watchingApps||v==null||v!=viewer||!v.Online||quitting||shutdown||disconnecting||signingOut)return;
        int generation=watchGeneration;
        watchingApps=true;
        try{
            int id=Program.Child;
            if(v.Verifying||id<=0||id!=v.SessionId||SessionActions.State(id)!=0){
                watch.Sample(v.SessionId,null);return;
            }
            int? apps=await QueryApps(id);
            if(generation!=watchGeneration||v!=viewer||!v.Online||disconnecting||signingOut||quitting||shutdown)return;
            if(v.Verifying||id!=Program.Child||SessionActions.State(id)!=0){watch.Sample(v.SessionId,null);return;}
            int gone=watch.Sample(id,apps);
            if(gone==0)return;
            lastEvent=TimeNote(AppLabel(gone)+" no longer detected");
            string body=AppLabel(gone)+" no longer detected. Open Desktop 2 to check before relaunching.";
            Alert(body);
            try{tray?.ShowBalloonTip(6000,"MultiSeat  ·  Check Desktop 2",body,Forms.ToolTipIcon.Warning);}
            catch(System.ComponentModel.Win32Exception){}
        }finally{watchingApps=false;}
    }
    void ToggleAlerts(){
        bool enable=!windowOptions.AppAlerts;
        try{windowOptions=WindowPreferences.Change(dataFolder,p=>p with{AppAlerts=enable});}
        catch{Restore();Alert("Unable to save app alerts. Check Local AppData permissions.");return;}
        SyncMonitoring();
        if(Menu.SelectedIndex==3)Go(3);
        if(Menu.SelectedIndex<0)Go(4);
    }

    // The report is assembled from fixed labels and numeric measurements only.
    // Never include exception messages, file paths, account names or profile names.
    void SessionCheck(){
        int id=remote?Program.Session:Program.Child;
        var v=viewer;
        bool connected=v?.Online==true;
        bool mismatch=connected&&(id<=0||v!.SessionId!=id||v.Verifying);
        string feature=Program.Enabled switch{true=>"Enabled",false=>"Needs setup",_=>"Unavailable"};
        string sessionState=SessionActions.State(id) switch{0=>"Active",4=>"Disconnected",_=>id>0?"Waiting for Windows":"No session"};
        string state=mismatch?"Verifying session":remote?"Inside Desktop 2":v?.Failed==true?"Viewer error":connected?
            v!.Parked?"Connected in tray":"Viewer open":opening?"Connecting":sessionState;
        string display=remote?"Current Windows session":connected?v!.Resolution+"   ·   "+Elapsed(v.ConnectedSeconds)+" connected":"Next connection   ·   "+Current.Size;
        string clipboard=connected?(v!.ShareClipboard?"On":"Off"):"No active viewer here";
        string frames=connected?v!.OutputPaused?"Stream minimised":v.Parked?"Standard hide":v.ReduceFrames?"Save frames on hide":"Standard":"—";
        string advice=mismatch?"Windows and the viewer have different session information. Refresh before launching apps.":remote?"Use Launch apps to check your installations.":v?.Failed==true?"Show the viewer for details. Close the failed viewer before reconnecting.":
            !Program.ClientAvailable?"The Windows viewer component is missing. Check the requirements below.":
            Program.Enabled!=true?"Use Set up to check Windows child sessions.":
            connected?v!.OutputPaused?"If the macro misses screen changes, show the viewer and turn off frame saving.":
                "Hide the viewer to keep apps connected. Check the game directly to confirm macro progress.":
            opening?"Wait for Windows sign-in.":id>0?"Reconnect and check which apps are still open.":"Open Desktop 2 from Overview.";
        var bar=new WrapPanel();
        var refresh=Secondary("Refresh",()=>Go(4));
        var save=new Button{Content="Save report"};
        save.IsEnabled=false;save.Margin=new Thickness(8,0,0,0);
        bar.Children.Add(refresh);bar.Children.Add(save);
        Panel.Children.Add(Pair(Text("Session check",22,"172641",true),bar));
        var block=new StackPanel();
        var title=Text(state,18,"18396B",true);
        block.Children.Add(title);
        var sub=Label(display+"   ·   Checked at "+DateTime.Now.ToString("HH:mm:ss"));
        sub.Margin=new Thickness(0,4,0,7);block.Children.Add(sub);
        block.Children.Add(Label(advice));
        Panel.Children.Add(new Border{Child=block,Background=Graphic.Ink("EFF5FF"),CornerRadius=new CornerRadius(12),
            Padding=new Thickness(18,13,18,13),Margin=new Thickness(0,13,0,0)});
        var rows=new System.Collections.Generic.List<string>();
        void Item(string name,string text){rows.Add(name+"    "+text);}
        Item("MultiSeat","1.11.10 beta  ·  "+(Environment.Is64BitProcess?"x64":"x86"));
        Item("Windows build",Environment.OSVersion.Version.Build.ToString());
        Item("Child sessions",feature);
        Item("Windows session",sessionState);
        Item("Viewer",state);Item("Display",display);
        Item("Clipboard",clipboard);Item("Frames",frames);
        Item("Viewer component",Program.ClientAvailable?"Present":"Unavailable");
        if(!remote){
            Row("\uE7F4","Connection",feature+"   ·   Windows session   "+sessionState+"   ·   Clipboard   "+clipboard+"   ·   Frames   "+frames);
            if(v!=null){
                Item("Macro mode",!v.MacroMode?"Off":v.EffectsReduced?"On · Reduced effects requested":"On · Standard effects");
                Item("Desktop 2 audio",!v.SilentRequested?"Default":v.AudioDisabled?"Disabled by viewer":"Unavailable");
            }
            Item("Latest connection event",lastViewer);
            Item("App alerts",windowOptions.AppAlerts?"On":"Off");
            Item("Latest app event",lastEvent);
        }
        var apps=Row("\uE8A7","Desktop 2 apps","Checking…");
        if(!remote)Row("\uE81C","Recent activity",lastViewer+"\n"+lastEvent,
            Secondary(windowOptions.AppAlerts?"Disable alerts":"Enable alerts",ToggleAlerts));
        var privacy=Label("The report excludes names, passwords, paths and clipboard data.");
        privacy.Margin=new Thickness(0,12,0,25);Panel.Children.Add(privacy);
        async Task Complete(){
            string result=mismatch?"Waiting for session verification":id<=0?"No session to check":AppSummary(await QueryApps(id));
            if(!Panel.IsAncestorOf(apps))return;
            if((remote?Program.Session:Program.Child)!=id||viewer!=v||(v?.Online==true)!=connected){
                apps.Text="Session changed. Refresh to check again.";
                return;
            }
            apps.Text=result+"   ·   Process status only";
            Item("Process check",result);
            Item("Guidance",advice);
            string report=string.Join(Environment.NewLine,rows);
            save.Click+=(_,_)=>SaveLocal("MultiSeat-check.txt","Text report|*.txt",report);
            save.IsEnabled=true;
        }
        _=Complete();
    }
    void SaveLocal(string filename,string filter,string contents){
        try{
            var pick=new Microsoft.Win32.SaveFileDialog{FileName=filename,Filter=filter,Title="Save as a new file",AddExtension=true,OverwritePrompt=false};
            if(pick.ShowDialog(this)!=true)return;
            if(!Path.GetExtension(pick.FileName).Equals(Path.GetExtension(filename),StringComparison.OrdinalIgnoreCase)){
                Alert("Use the suggested file extension.");return;
            }
            using(var f=new StreamWriter(new FileStream(pick.FileName,FileMode.CreateNew,FileAccess.Write,FileShare.None)))f.Write(contents);
            Alert("File saved.");
        }catch(IOException){Alert("Choose a new file name in a writable folder. Existing files are kept.");}
        catch(Exception){Alert("Unable to save the file. Choose another folder.");}
    }
}
