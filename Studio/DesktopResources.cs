using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public partial class Shell {
    // This list only offers ordinary close requests to optional user apps.
    // Windows, the viewer, input helpers, launchers and game processes are excluded.
    internal static string? OptionalApp(string name)=>CleanupInventory.Label(name);
    internal static bool MayCloseApp(bool inside,int session,int current,bool owned,string name)=>
        inside&&session>0&&session==current&&owned&&OptionalApp(name)!=null;
    sealed record Target(int Pid,long Start,string Name,int Session,nint Handle,string Image);
    static bool SameWindow(Target reviewed,Target now)=>reviewed.Pid>0&&reviewed.Start>0&&
        reviewed.Session>0&&reviewed.Handle!=0&&reviewed.Image.Length>0&&reviewed==now;
    static Target? ReadTarget(Process p,SecurityIdentifier user){
        if(p.SessionId!=Program.Session||p.MainWindowHandle==0||!MacroGuard.SameUser(p.Id,user)||
           CleanupInventory.ImagePath(p) is not {Length:>0} image)return null;
        return new Target(p.Id,p.StartTime.ToFileTimeUtc(),p.ProcessName,p.SessionId,p.MainWindowHandle,image);
    }
    sealed class Usage {
        internal long Bytes;
        internal int Count;
        internal Target? Window;
    }
    static Dictionary<string,Usage> SnapshotApps(int id,string[]? selected=null){
        var groups=new Dictionary<string,Usage>(CleanupInventory.Compare);
        var wanted=selected?.ToHashSet(CleanupInventory.Compare);
        var custom=(selected??[]).Where(k=>k.StartsWith(CleanupInventory.Prefix,StringComparison.Ordinal))
            .ToHashSet(CleanupInventory.Compare);
        var stems=custom.Select(k=>Path.GetFileNameWithoutExtension(k[CleanupInventory.Prefix.Length..])).ToHashSet(CleanupInventory.Compare);
        using var identity=WindowsIdentity.GetCurrent();
        if(identity.User is not {} user||id<=0)return groups;
        foreach(var p in Process.GetProcesses()){
            using(p)try{
                if(p.SessionId!=id)continue;
                string name=p.ProcessName;
                var optional=CleanupInventory.RunningLabel(p);
                if(wanted!=null&&(optional==null?!stems.Contains(name):!wanted.Contains(optional)))continue;
                // Only inspect paths for explicitly selected candidates in the local child.
                if(optional==null&&custom.Count!=0&&id==Program.Session&&
                   stems.Contains(name)&&
                   p.MainWindowHandle!=0&&MacroGuard.SameUser(p.Id,user)&&
                   CleanupInventory.LiveKey(p) is {} key&&custom.Contains(key))optional=key;
                if(wanted!=null&&optional==null)continue;
                string label=optional??(name.ToLowerInvariant() switch {
                    "robloxplayerbeta"=>"Roblox","revolutionmacro"=>"Revolution",
                    "multiseat"=>"MultiSeat","explorer"=>"Windows Explorer",
                    _=>"Windows and other processes"
                });
                long memory=0;
                try{memory=p.PrivateMemorySize64;}catch(System.ComponentModel.Win32Exception){}
                if(!groups.TryGetValue(label,out var usage))groups[label]=usage=new Usage();
                usage.Bytes+=memory;usage.Count++;
                if(optional!=null&&usage.Window==null&&id==Program.Session)
                    usage.Window=ReadTarget(p,user);
            }catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception
                    or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException){}
        }
        return groups;
    }
    void CloseOptional(Target target,string label){
        if(!production||!remote||!Program.Remote||OptionalApp(target.Name)!=label)return;
        if(!Confirm("Close a "+label+" window?","Save your work in "+label+" first. This asks one Desktop 2 window to close. It may stay in the tray. Continue?"))return;
        Alert(RequestOptionalClose(target,label)?"Close requested. Save any work if prompted, then refresh the list.":
            "No close request was sent. Refresh to check this window.");
    }
    bool RequestOptionalClose(Target target,string label){
        if(!production||!remote||!Program.Remote||!CleanupInventory.Choice(label))return false;
        bool custom=label.StartsWith(CleanupInventory.Prefix,StringComparison.Ordinal);
        if(custom&&(!ActiveMacro()||!LoadCleanup().Contains(label,CleanupInventory.Compare)))return false;
        try{
            using var p=Process.GetProcessById(target.Pid);
            using var identity=WindowsIdentity.GetCurrent();
            if(identity.User is not {} user||ReadTarget(p,user) is not {} now||!SameWindow(target,now)||
                !CleanupInventory.Compare.Equals(CleanupInventory.LiveKey(p),label))return false;
            if(!Program.Remote||p.HasExited)return false;
            if(custom&&!ActiveMacro())return false;
            if(!custom&&!MayCloseApp(remote,p.SessionId,Program.Session,true,p.ProcessName))return false;
            p.Refresh();
            if(ReadTarget(p,user) is not {} last||!SameWindow(target,last))return false;
            if(!p.CloseMainWindow())return false;
            return true;
        }catch(Exception e) when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception
               or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException){
            return false;
        }
    }
    void ReviewResources(){
        bool busy=false;
        var group=new StackPanel();
        Button refresh=null!;
        refresh=Secondary("Refresh list",ReviewAgain);
        Panel.Children.Add(Pair(Text("Desktop 2 resources",21,"Heading",true),refresh));
        var description=Label(remote?"Save work before closing an app. Some apps stay in the tray.":
            "For close controls, open Help → Desktop 2 resources inside Desktop 2.");
        description.Margin=new Thickness(0,9,0,10);Panel.Children.Add(description);
        if(remote)CleanupRow();
        Panel.Children.Add(group);
        async void ReviewAgain(){
            if(busy)return;
            busy=true;refresh.IsEnabled=false;group.Children.Clear();
            int id=remote?Program.Session:Program.Child;
            try{
                if(id<=0||!remote&&id==Program.Session){
                    group.Children.Add(Label("Open Desktop 2 to check its apps."));return;
                }
                group.Children.Add(Label("Checking Desktop 2…"));
                var groups=await Task.Run(()=>SnapshotApps(id));
                if(!Panel.IsAncestorOf(group))return;
                group.Children.Clear();
                if((remote?Program.Session:Program.Child)!=id||groups.Count==0){
                    group.Children.Add(Label("Session unavailable. Refresh after connecting."));return;
                }
                var total=groups.Values.Sum(x=>x.Bytes)/1048576d;
                group.Children.Add(Label($"{total:N0} MB private memory across readable processes. Refresh for a new reading."));
                foreach(var (name,usage) in groups.OrderByDescending(p=>p.Value.Bytes)){
                    var stats=Label($"{usage.Bytes/1048576d:N0} MB   ·   {usage.Count} "+(usage.Count==1?"process":"processes"));
                    FrameworkElement value=stats;
                    if(remote&&usage.Window is {} target){
                        var close=Secondary("Request close",()=>CloseOptional(target,name));
                        System.Windows.Automation.AutomationProperties.SetName(close,"Request close for "+name);
                        close.Margin=new Thickness(14,0,0,0);value=Pair(stats,close);
                    }
                    group.Children.Add(new Border{Child=Pair(Text(name,14,"Heading",true),value),
                        Padding=new Thickness(0,12,0,12),BorderBrush=Graphic.Ink("Border"),BorderThickness=new Thickness(0,0,0,1)});
                }
            }catch(Exception){
                group.Children.Clear();group.Children.Add(Label("Windows could not read this session. Try refreshing."));
            }finally{busy=false;refresh.IsEnabled=true;}
        }
        ReviewAgain();
    }
}
