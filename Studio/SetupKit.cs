using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

internal static partial class AppInstall {
    const string Kit118="EF134BBA7124E5A346A2BDCD6AB55A7E714835E3BF4983D2BB12280441CB4484";
    // Authenticate the entire archive before parsing it. Keep the same read handle
    // through extraction. Only the two fixed app paths are read, never the MSI.
    internal static async Task<int> ImportZip(string zip,string local,string[] shared,CancellationToken token,int missing){
        if(missing is <1 or >3)throw new ArgumentOutOfRangeException(nameof(missing));
        token.ThrowIfCancellationRequested();
        if(Program.Admin||!zip.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)||
           !Shell.ValidLocal(zip,Path.GetFileName(zip)))throw new InvalidOperationException();
        using var input=new FileStream(zip,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        if(input.Length!=115390486||Convert.ToHexString(await SHA256.HashDataAsync(input,token).ConfigureAwait(false))!=Kit118)
            throw new InvalidDataException();
        input.Position=0;
        using var archive=new ZipArchive(input,ZipArchiveMode.Read);
        int added=0;
        for(int i=0;i<2;i++){
            token.ThrowIfCancellationRequested();
            if((missing&(1<<i))==0||Shell.LocateApp(local,i,shared)!=null)continue;
            string key=i==0?Name(i):"RevolutionMacro/"+RevVersion+"/"+Name(i);
            var entry=archive.GetEntry(key);
            if(entry==null||entry.Length!=(i==0?13890000:98811520))throw new InvalidDataException();
            using var data=entry.Open();
            await PrepareCore(i,local,null,token,data).ConfigureAwait(false);
            added|=1<<i;
        }
        return added;
    }
}

public partial class Shell {
    async void UseSetupZip(Button button,int missing,Action refresh){
        if(!production||shutdown||quitting||changing||launching)return;
        if(installJob!=null){Alert("Finish the current install first.");return;}
        if(missing is <1 or >3)return;
        var picker=new Microsoft.Win32.OpenFileDialog{
            Title="Choose the MultiSeat 1.11.8 Windows Setup Kit",Filter="Setup ZIP (*.zip)|*.zip",CheckFileExists=true
        };
        int generation=scanGeneration;
        bool Here()=>!shutdown&&!quitting&&generation==scanGeneration&&Panel.IsAncestorOf(button);
        if(picker.ShowDialog(this)!=true||!Here()||installJob!=null)return;
        using var job=CancellationTokenSource.CreateLinkedTokenSource(updateLifetime.Token);
        job.CancelAfter(TimeSpan.FromMinutes(5));
        installJob=job;
        var caption=button.Content;
        button.Content="Checking ZIP…";button.IsEnabled=false;
        string? issue=null;
        try{
            var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var shared=SharedInstalls();
            string zip=picker.FileName;
            await Task.Run(()=>AppInstall.ImportZip(zip,local,shared,job.Token,missing),job.Token);
        }catch(OperationCanceledException){
            if(Here())Alert("Setup stopped. Check again to see which apps are ready.");
        }catch(InvalidDataException){
            issue="Verification failed. Choose the original 1.11.8 setup ZIP or use the individual app buttons.";
        }catch(Exception){
            issue="Couldn’t use this ZIP. Check the local file, available space and permissions.";
        }finally{
            button.Content=caption;button.IsEnabled=true;
            if(installJob==job)installJob=null;
        }
        if(!Here()||job.IsCancellationRequested)return;
        refresh();
        if(issue!=null)Alert(issue);
    }
}
