using System;
using System.IO;
using System.Windows;
using System.Threading;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Security.Principal;

namespace Studio;

record Options(int Width=1280,bool Hardware=true) {
    public int Height=>Width*9/16;
    public static readonly int[] Sizes={1280,1600,1920};
    internal static string Folder=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MultiSeat","Studio");
    public static Options Load(string folder){
        try{
            var f=new FileInfo(Path.Combine(folder,"display.json"));
            if(!f.Exists||f.Length>2048||f.Attributes.HasFlag(FileAttributes.ReparsePoint))return new();
            var model=JsonSerializer.Deserialize<Options>(File.ReadAllText(f.FullName));
            return model!=null && Sizes.Contains(model.Width)? model:new();
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){return new();}
    }
    public void Save(string folder){
        Directory.CreateDirectory(folder);
        if(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        var tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                JsonSerializer.Serialize(fs,new {Width,Hardware});
            File.Move(tmp,Path.Combine(folder,"display.json"),true);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}

static class Program {
    [DllImport("wtsapi32.dll",SetLastError=true)] static extern bool WTSEnableChildSessions(bool state);
    [DllImport("wtsapi32.dll",SetLastError=true)] static extern bool WTSIsChildSessionsEnabled(out bool state);
    [DllImport("wtsapi32.dll",SetLastError=true)] static extern bool WTSGetChildSessionId(out uint id);
    [DllImport("kernel32.dll")] static extern uint WTSGetActiveConsoleSessionId();
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    internal static readonly int Session=Process.GetCurrentProcess().SessionId;
    internal static bool Remote=>Session!=WTSGetActiveConsoleSessionId() || GetSystemMetrics(0x1000)!=0;
    internal static bool? Enabled=>WTSIsChildSessionsEnabled(out var enabled)?enabled:null;
    internal static int Child=>WTSGetChildSessionId(out var id)?(int)id:-1;
    internal static bool Admin=>new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    internal static bool ClientAvailable=>Type.GetTypeFromCLSID(new Guid(Host.ClassId))!=null && File.Exists(Path.Combine(Environment.SystemDirectory,"mstscax.dll"));
    internal static bool Busy(){
        if(!Mutex.TryOpenExisting(@"Local\MultiSeatChildViewer",out var existing))return false;
        existing.Dispose();
        return true;
    }
    static string Suffix=>WindowsIdentity.GetCurrent().User!.Value;
    // Share activation names with 1.2 so upgrading never starts a second viewer over a live game.
    internal static string WakeName=>@"Local\MultiSeatShow12-"+Suffix;
    internal static int RequestedApps;
    internal static bool WantViewer,RestartRequested;
    // Both shortcuts use this executable. Only open a review, never start apps from arguments.
    internal static (bool Viewer,int Apps) BeeSwarmRoute(bool remote,bool configured)=>
        (!remote&&configured,0);
    internal static int AppRequest(string[] args,bool remote){
        if(!remote||args is not [var command,var mask]||mask is not ("1" or "2" or "3"))return -1;
        // Old desktop helpers used --apps 3. Treat those as profile opens too.
        return command switch{"--apps"=>0,"--signed-in-apps"=>mask[0]-'0',_=>-1};
    }
    [STAThread]
    static int Main(string[] args){
        if(args is ["--enable"] or ["--disable"]){
            if(Remote||!Admin)return 5;
            bool desired=args[0]=="--enable";
            if(!desired&&(Child>0||Busy()))return 170;
            if(Enabled!=desired&&!WTSEnableChildSessions(desired))return 1;
            return Enabled==desired?0:1;
        }
        if(Admin){MessageBox.Show("Open MultiSeat as a standard process. Only changing Windows child sessions needs administrator approval.","MultiSeat");return 5;}
#if UI_PREVIEW
        if(args is ["--start-probe"]){
            var app=new Application();
            var shell=new Shell(testFolder:Path.GetFullPath("preview-sandbox")){
                Left=-8000,Top=-8000,ShowInTaskbar=false,ShowActivated=false,
                WindowStartupLocation=WindowStartupLocation.Manual
            };
            shell.ContentRendered+=(_,_)=>{
                using var self=Process.GetCurrentProcess();
                var elapsed=(DateTime.UtcNow-self.StartTime.ToUniversalTime()).TotalMilliseconds;
                File.AppendAllText("start.tsv",FormattableString.Invariant($"{elapsed:F2}\t{self.TotalProcessorTime.TotalMilliseconds:F2}\t{self.WorkingSet64}\n"));
                shell.Close();
            };
            return app.Run(shell);
        }
        if(args is ["--bench"])return Shell.Benchmark();
        if(args is ["--preview"]){
            var previews=new Application();
            var shell=new Shell(testFolder:Path.GetFullPath("runs/preview-sandbox"));
            shell.Left=-8000;shell.Top=-8000;
            shell.WindowStartupLocation=WindowStartupLocation.Manual;
            shell.ShowInTaskbar=false;shell.ShowActivated=false;
            shell.Loaded+=(_,_)=>shell.Previews();
            return previews.Run(shell);
        }
#endif
        if(args is ["--verify-release"])return Release.Probe().GetAwaiter().GetResult();
        if(args is ["--check"])return Checks.Run();
        if(args is ["--check-headless"])return Checks.Run(headless:true);
        if(args is ["--stress"])return StressChecks.Run();
        if(args is ["--bee-swarm"]){
            (WantViewer,RequestedApps)=BeeSwarmRoute(Remote,File.Exists(Profiles.FileName(Options.Folder)));
        }
        else if(AppRequest(args,Remote) is >=0 and var request)RequestedApps=request;
        else if(args is ["--viewer"]&&!Remote)WantViewer=true;
        else if(args.Length>0)return 2;
        var name=@"Local\MultiSeatStudio12-"+Suffix;
        if(Mutex.TryOpenExisting(name,out var running))running.Dispose();
        else if(AppUpdates.Redirect(args))return 0;
        using var single=new Mutex(true,name,out var first);
        if(!first){
            string requested=WakeName+(WantViewer?"-Viewer":RequestedApps>0?"-Apps"+RequestedApps:"");
            if(EventWaitHandle.TryOpenExisting(requested,out var signal)){using(signal)signal.Set();}
            else MessageBox.Show("MultiSeat is already open in this session. Select it on the taskbar.","MultiSeat");
            return 0;
        }
        try{
            var application=new Application();
            int code=application.Run(new Shell(true));
            if(RestartRequested){
                single.Dispose();
                using var next=Process.Start(AppUpdates.Start(AppUpdates.StablePath,[]));
            }
            return code;
        }catch(Exception ex){
            MessageBox.Show($"MultiSeat could not continue (0x{ex.HResult:X8}). Reopen the app to retry.","MultiSeat");
            return 1;
        }
    }
}

