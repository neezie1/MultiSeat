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
    string updateStatus="Check GitHub for a newer version.";
    Button? updateLink;
    Action? updateDisplay;
    void ShowUpdates(){settingsPage=4;Go(3);}
    void UpdateControls(){
        if(updateLink!=null)updateLink.Visibility=update!=null?Visibility.Visible:Visibility.Collapsed;
        updateDisplay?.Invoke();
    }
    async Task ScheduleUpdates(){
        try{
            await Task.Delay(TimeSpan.FromSeconds(12),updateLifetime.Token);
            while(!updateLifetime.IsCancellationRequested){
                if(!File.Exists(OptOutPath)&&update==null)await CheckForUpdate();
                await Task.Delay(TimeSpan.FromHours(12),updateLifetime.Token);
            }
        }catch(OperationCanceledException){}
    }
    async Task CheckForUpdate(){
        if(!production||remote||fetching||quitting)return;
        fetching=true;updateStatus="Checking GitHub…";UpdateControls();
        try{
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(updateLifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(18));
            var latest=await Release.Latest(timeout.Token);
            update=latest.Newer?latest:null;
            updateStatus=update!=null?"Version "+latest.Version+" is available.":"Up to date. Checked at "+DateTime.Now.ToString("HH:mm")+".";
        }catch(Exception e){
            updateStatus=e is HttpRequestException or OperationCanceledException?"GitHub is unavailable. Try again later.":"Update details could not be verified.";
        }finally{fetching=false;UpdateControls();}
    }
    void UpdatesPage(){
        Copy("MultiSeat "+Release.Current+" beta",true);
        var check=Secondary("Check now",()=>_=CheckForUpdate());
        var save=ActionButton("Save installer",()=>_=SaveUpdate(),true);
        save.Margin=new Thickness(9,0,0,0);
        var buttons=new WrapPanel();buttons.Children.Add(check);buttons.Children.Add(save);
        var status=Row("\uE895","GitHub Releases",updateStatus,buttons);
        AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);
        var auto=new CheckBox{IsChecked=!File.Exists(OptOutPath),Content="Check automatically",VerticalAlignment=VerticalAlignment.Center,
            VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(7,0,0,0)};
        auto.Click+=(_,_)=>{
            try{
                Directory.CreateDirectory(dataFolder);
                if(File.GetAttributes(dataFolder).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
                if(auto.IsChecked==true)File.Delete(OptOutPath);
                else if(!File.Exists(OptOutPath)){using var marker=new FileStream(OptOutPath,FileMode.CreateNew,FileAccess.Write);}
            }catch{auto.IsChecked=!File.Exists(OptOutPath);Alert("Could not save your update preference.");}
        };
        Row("\uE823","Update checks","At startup and every 12 hours. You choose when to download and install.",auto);
        Row("\uE8A7","Release notes","See what changed and download previous builds.",ActionButton("Open GitHub",()=>Link(Release.Repository)));
        updateDisplay=()=>{
            status.Text=updateStatus;
            check.IsEnabled=save.IsEnabled=!fetching;
            save.Visibility=update!=null?Visibility.Visible:Visibility.Collapsed;
        };
        UpdateControls();
    }
    async Task SaveUpdate(){
        if(!production||remote||fetching||update is not {Newer:true} target)return;
        string? partial=null;
        fetching=true;UpdateControls();
        try{
            var picker=new Microsoft.Win32.SaveFileDialog{Title="Save MultiSeat "+target.Version,FileName=target.FileName,
                Filter="Windows Installer|*.msi",DefaultExt=".msi",AddExtension=true};
            if(picker.ShowDialog(this)!=true)return;
            var file=picker.FileName;
            if(!Path.GetExtension(file).Equals(".msi",StringComparison.OrdinalIgnoreCase)||File.Exists(file)){
                updateStatus="Choose a new .msi filename.";return;
            }
            updateStatus="Downloading and verifying…";UpdateControls();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(updateLifetime.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            string temp=Path.Combine(Path.GetDirectoryName(file)!,Path.GetRandomFileName());
            await using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,true)){
                partial=temp;
                await target.Download(stream,timeout.Token);
                await stream.FlushAsync(timeout.Token);
            }
            File.WriteAllText(temp+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n");
            File.Move(temp,file);
            partial=null;
            updateStatus="Verified and saved. Sign out of Desktop 2 and quit MultiSeat before opening the installer.";
        }catch(Exception e){
            updateStatus=e is InvalidDataException?"Verification failed. Download discarded.":"Couldn’t save the update. Try a new filename on a local NTFS drive.";
        }finally{
            if(partial!=null)try{File.Delete(partial);}catch(IOException){}catch(UnauthorizedAccessException){}
            fetching=false;UpdateControls();
        }
    }
}
