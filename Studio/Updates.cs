using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Studio;

public partial class Shell {
    readonly CancellationTokenSource updateLifetime=new();
    string OptOutPath=>Path.Combine(dataFolder,"updates-off");
    Release? update;
    bool fetching;
    string? ready;
    CancellationTokenSource? updateJob;
    bool automaticJob,stopRequested;
    void CancelUpdate(){
        if(updateJob==null||stopRequested)return;
        stopRequested=true;
        updateStatus="Cancelling…";
        UpdateControls();
        updateJob.Cancel();
    }
    string updateStatus="Check GitHub for a newer version.";
    Button? updateLink;
    Action? updateDisplay;
    void ShowUpdates(){settingsPage=remote?3:4;Go(3);}
    void UpdateControls(){
        if(updateLink!=null){
            updateLink.Visibility=update!=null?Visibility.Visible:Visibility.Collapsed;
            updateLink.Content=ready!=null?"Update ready":fetching?"Updating…":"Update available";
        }
        updateDisplay?.Invoke();
    }
    bool updateScheduleStarted;
    Func<CancellationToken,Task<Release>>? testFeed;
    // Explicit opens only. Focus changes and internal window restores are not launches.
    void OpenFromShortcut(Action open){
        if(quitting||shutdown||updateLifetime.IsCancellationRequested)return;
        _=CheckForUpdate(automatic:true);
        open();
    }
    async Task ScheduleUpdates(){
        if(updateScheduleStarted)return;
        updateScheduleStarted=true;
        try{
            if(production&&!remote)_=Task.Run(AppUpdates.Clean);
            await CheckForUpdate(automatic:true);
            // Desktop 2 checks on launch. Only the main dashboard owns the timer.
            if(remote||!production)return;
            using var timer=new PeriodicTimer(TimeSpan.FromHours(12));
            while(await timer.WaitForNextTickAsync(updateLifetime.Token))
                await CheckForUpdate(automatic:true);
        }catch(OperationCanceledException) when(updateLifetime.IsCancellationRequested){}
    }
    async Task CheckForUpdate(bool automatic=false){
        if(fetching||quitting||shutdown||updateLifetime.IsCancellationRequested)return;
        if(!production&&testFeed==null)return;
        if(automatic&&File.Exists(OptOutPath))return;
        fetching=true;automaticJob=automatic;stopRequested=false;
        updateStatus="Checking GitHub…";
        try{
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(updateLifetime.Token);
            updateJob=timeout;UpdateControls();
            timeout.CancelAfter(TimeSpan.FromSeconds(18));
            var latest=production?await Release.Latest(timeout.Token):await testFeed!(timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            update=latest.Newer?latest:null;
            if(update==null){
                ready=null;
                updateStatus="Up to date. Checked at "+DateTime.Now.ToString("HH:mm:ss")+".";
            }else if(remote){
                updateStatus="Version "+latest.Version+" available. Open the main dashboard to update.";
            }else if(!production||!AppUpdates.Managed){
                updateStatus="Version "+latest.Version+" available. Install MultiSeat from GitHub to enable automatic updates.";
            }else{
                // Recheck the on-disk package even if a previous check succeeded.
                // Stage verifies a cache hit before deciding whether to download.
                ready=null;
                updateStatus="Preparing "+latest.Version+"…";UpdateControls();
                timeout.CancelAfter(TimeSpan.FromMinutes(8));
                var progress=new Progress<long>(n=>{
                    if(updateJob!=timeout||stopRequested||quitting||shutdown)return;
                    updateStatus=$"Downloading {latest.Version}   ·   {n/1048576} MB received";
                    UpdateControls();
                });
                await Task.Run(()=>AppUpdates.Stage(latest,timeout.Token,progress),timeout.Token);
                ready=latest.Version;
                updateStatus=ready+" ready. Applies next time MultiSeat starts.";
            }
        }catch(Exception e){
            updateStatus=stopRequested&&automatic&&File.Exists(OptOutPath)?"Automatic updates off.":
                stopRequested?"Cancelled. Check again when you’re ready.":
                e is InvalidDataException?"Couldn’t verify the update. Kept the current version.":
                e is HttpRequestException or OperationCanceledException?"GitHub is unavailable. Try again later.":
                e is IOException or UnauthorizedAccessException?"Couldn’t save the update. Check free space and retry.":
                "Update verification failed. Kept the current version.";
        }finally{updateJob=null;fetching=false;stopRequested=false;UpdateControls();}
    }
    static bool CanRestart(bool working,int child,bool busy)=>!working&&child<=0&&!busy;
    void RestartUpdated(){
        if(!production||remote||ready==null||fetching||shutdown||quitting)return;
        if(!CanRestart(opening||changing||authenticating||signingOut||disconnecting||editing||launching||installJob!=null,Program.Child,Program.Busy())){
            Alert("Desktop 2 is busy. The update will wait until you quit and reopen MultiSeat.");return;
        }
        Program.RestartRequested=true;
        EndApp();
    }
    void UpdatesPage(){
        Copy("MultiSeat "+Release.Current+" beta",true);
        var check=Secondary("Check now",()=>{if(fetching)CancelUpdate();else _=CheckForUpdate();});
        var save=ActionButton("Restart MultiSeat",RestartUpdated,true);
        save.Margin=new Thickness(9,0,0,0);
        var buttons=new WrapPanel();buttons.Children.Add(check);buttons.Children.Add(save);
        var status=Row("\uE895","GitHub Releases",updateStatus,buttons);
        AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);
        var auto=new CheckBox{IsChecked=!File.Exists(OptOutPath),Content=remote?"Check automatically":"Automatic updates",VerticalAlignment=VerticalAlignment.Center,
            VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(7,0,0,0)};
        auto.Click+=(_,_)=>{
            try{
                Directory.CreateDirectory(dataFolder);
                if(File.GetAttributes(dataFolder).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
                if(auto.IsChecked==true){File.Delete(OptOutPath);_=CheckForUpdate(automatic:true);}
                else{
                    if(!File.Exists(OptOutPath)){using var marker=new FileStream(OptOutPath,FileMode.CreateNew,FileAccess.Write);}
                    if(automaticJob)CancelUpdate();
                }
            }catch{auto.IsChecked=!File.Exists(OptOutPath);Alert("Could not save your update preference.");}
        };
        Row("\uE823","Updates",remote?"Check on launch. The main dashboard downloads updates.":"Check on launch, tray reopen and every 12 hours. Apply on next start.",auto);
        Row("\uE8A7","Release notes","See what changed and download previous builds.",ActionButton("Open GitHub",()=>Link(Release.Repository)));
        updateDisplay=()=>{
            status.Text=updateStatus;
            check.Content=fetching?"Cancel":"Check now";
            check.IsEnabled=!stopRequested;
            save.IsEnabled=!fetching;
            save.Visibility=!remote&&ready!=null?Visibility.Visible:Visibility.Collapsed;
        };
        UpdateControls();
    }
}
