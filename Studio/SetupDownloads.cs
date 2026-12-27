using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public partial class Shell {
    CancellationTokenSource? installJob;
    Button InstallButton(int i,string caption,Action refresh){
        var button=Secondary(caption,()=>{});
        button.ToolTip=i==0?"Get the Windows installer from Roblox. Run it when you’re ready.":
            "Install Revolution Macro 0.9d-hotfix5 from the publisher’s GitHub release.";
        button.Click+=(_,_)=>InstallMissing(i,button,refresh);
        return button;
    }
    async void InstallMissing(int i,Button trigger,Action refresh){
        if(!production||shutdown||quitting||changing||launching)return;
        if(installJob!=null){Alert("Finish the current install first.");return;}
        using var job=CancellationTokenSource.CreateLinkedTokenSource(updateLifetime.Token);
        job.CancelAfter(TimeSpan.FromMinutes(8));
        installJob=job;
        int generation=scanGeneration;
        bool Here()=>!shutdown&&!quitting&&generation==scanGeneration&&Panel.IsAncestorOf(trigger);
        bool Foreground()=>Here()&&IsVisible&&WindowState!=WindowState.Minimized&&IsActive;
        object caption=trigger.Content;
        trigger.Content="Checking…";trigger.IsEnabled=false;
        try{
            var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var shared=SharedInstalls();
            var existing=await Task.Run(()=>LocateApp(local,i,shared),job.Token);
            if(!Here())return;
            if(existing==null){
                if(i==1&&(!Foreground()||!Confirm("Install Revolution Macro?",
                    "Download version 0.9d-hotfix5 from the publisher’s GitHub release for "+Environment.UserName+"? MultiSeat will verify and save it without starting it.")))return;
                bool transferring=true;
                var progress=new Progress<long>(n=>{
                    if(transferring&&installJob==job&&Here())trigger.Content=$"{n/1048576} MB";
                });
                trigger.Content="Getting…";
                string file=await Task.Run(()=>AppInstall.Prepare(i,local,progress,job.Token),job.Token);
                transferring=false;
                if(!Here()||job.IsCancellationRequested)return;
                if(i==0){
                    caption="Run installer";
                    trigger.Content=caption;
                    if(!Foreground()||!Confirm("Run Roblox setup?",
                        "The Roblox Corporation installer is verified. Open it now for "+Environment.UserName+"? Finish setup in the Roblox window.")){
                        if(Here())Alert("Roblox setup is saved. Choose Run installer when ready.");return;
                    }
                    // Keep the same file locked for reading until Windows opens it.
                    using var locked=File.OpenRead(file);
                    await Task.Run(()=>AppInstall.Verify(0,file),job.Token);
                    if(!Foreground()||job.IsCancellationRequested)return;
                    using var installer=Process.Start(new ProcessStartInfo(file){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(file)!});
                    if(installer==null)throw new IOException();
                    trigger.Content="Installing…";
                    await installer.WaitForExitAsync(job.Token);
                    if(!Here())return;
                }
            }
            if(Here())refresh();
        }catch(OperationCanceledException){
            if(Here())Alert("Installation stopped. Check again when ready.");
        }catch(Exception){
            if(Foreground()){
                if(Confirm("Couldn’t install "+appNames[i],"Download or verification failed. Open the official download page instead?"))Link(downloads[i]);
            }else if(Here())Alert("Couldn’t finish the install. Try again when ready.");
        }finally{
            trigger.Content=caption;trigger.IsEnabled=true;
            if(installJob==job)installJob=null;
        }
    }
}
