using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Threading.Tasks;

namespace Studio;
public partial class Shell {
    internal enum Availability { Ready, Open, Background, Conflict, Missing, Unknown, OtherUser }
    internal static Availability Assess(AppState state,bool installed,bool conflict)=>state switch{
        AppState.Visible=>Availability.Open,
        AppState.Background=>Availability.Background,
        AppState.OtherUser=>Availability.OtherUser,
        AppState.Unverified=>Availability.Unknown,
        _ when conflict=>Availability.Conflict,
        _=>installed?Availability.Ready:Availability.Missing
    };
    static Availability InspectApp(int i,bool installed){
        try{
            var state=WindowStateForApp(i==0?"RobloxPlayerBeta":"RevolutionMacro",Program.Session);
            return Assess(state,installed,i==1&&state==AppState.Missing&&MacroGuard.Conflict(Program.Session));
        }catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception
            or UnauthorizedAccessException or System.Security.SecurityException){return Availability.Unknown;}
    }
    void OpenLaunchReview(int request){
        if(!remote||request is <0 or >3)return;
        if(request==0)Array.Clear(browsed);
        launchMask=request;
        Go(2);
    }
    bool SameLaunchProfile(Profiles reviewed){
        try{return model.SameSnapshot(reviewed)&&Profiles.Load(dataFolder).SameSnapshot(reviewed);}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException){return false;}
    }
    void Apps(){
        if(!remote){Setup();return;}
        if(production&&!SameLaunchProfile(model)){
            Copy("Recheck your profile before opening apps.");
            Panel.Children.Add(ActionButton("Reload profile",()=>{Reload();OpenLaunchReview(0);},true));
            return;
        }
        int mask=launchMask==0?Current.Apps:launchMask;
        string account=launchMask==0?Current.Account:"";
        if(Different(account)){
            Heading("Open apps as "+account,"Desktop 2 stays signed in as "+Environment.UserName+".");
            AccountLauncher(account,mask);
            var swap=Secondary("Use "+Environment.UserName+" once instead",()=>OpenLaunchReview(mask));
            swap.Margin=new Thickness(0,14,0,0);
            Panel.Children.Add(swap);return;
        }
        var user=Text("Run as  ·  "+Environment.UserName,13,"21438C",true);
        user.MaxWidth=240;user.ToolTip=Environment.UserName;
        var identity=new Border{Child=user,CornerRadius=new CornerRadius(9),Background=Graphic.Ink("ECF2FF"),Padding=new Thickness(12,7,12,7)};
        var title=Text(mask==3?"Bee Swarm + Revolution":mask==1?"Bee Swarm Simulator":"Revolution Macro",23,"172641",true);
        title.TextWrapping=TextWrapping.Wrap;
        Panel.Children.Add(Pair(title,identity));
        var pending=Label("Checking installed apps and open windows…");
        pending.Margin=new Thickness(0,14,0,0);
        Panel.Children.Add(pending);
        var status=new Availability[2];
        discovery=Discover(mask,browsed.ToArray(),results=>{
            Panel.Children.Remove(pending);
            Array.Copy(results,chosen,2);
            LauncherFiles(mask,status);
        },production?choices=>{
            for(int i=0;i<2;i++)if((mask&(1<<i))!=0)status[i]=InspectApp(i,choices[i]!=null);
        }:choices=>{
            for(int i=0;i<2;i++)status[i]=Assess(AppState.Missing,choices[i]!=null,false);
        });
    }
    void PickFile(int i){
        var picker=new Microsoft.Win32.OpenFileDialog{Filter=files[i]+"|"+files[i],CheckFileExists=true,Title="Choose "+files[i]};
        if(picker.ShowDialog(this)!=true)return;
        if(!ExecutableFile(picker.FileName,files[i])){Alert("Choose the installed "+files[i]+" on a local drive.");return;}
        browsed[i]=picker.FileName;Go(2);
    }
    void AppRow(int i,Availability status){
        var (label,ink,background)=status switch{
            Availability.Ready=>("Ready","056243","DFF6ED"),
            Availability.Open=>("Window open","164DB8","E1ECFF"),
            Availability.Background=>("No window","874108","FFF1DB"),
            Availability.Conflict=>("Other desktop","932E29","FDEAE8"),
            Availability.Unknown=>("Check failed","932E29","FDEAE8"),
            Availability.OtherUser=>("Different user","932E29","FDEAE8"),
            _=>("Not found","874108","FFF1DB")
        };
        string detail=status switch{
            Availability.Background=>"Still loading? Wait, then check again. Otherwise exit the idle tray copy.",
            Availability.Conflict=>"Close Revolution on your main desktop, then check again.",
            Availability.OtherUser=>"Close the copy running under a different Windows account here.",
            Availability.Missing=>"Download or choose "+files[i]+".",
            Availability.Unknown=>"Couldn’t verify the running user. Check again.",
            Availability.Open=>i==0?"Check that Bee Swarm has loaded.":"Check your preset in Revolution.",
            _=>chosen[i]!
        };
        var name=Text(appNames[i],16,"172641",true);
        var pill=new Border{Child=Text(label,12,ink,true),Background=Graphic.Ink(background),
            CornerRadius=new CornerRadius(7),Padding=new Thickness(9,4,9,4),Margin=new Thickness(10,0,0,0)};
        var header=new WrapPanel();header.Children.Add(name);header.Children.Add(pill);
        var info=new StackPanel{Margin=new Thickness(0,0,14,0)};
        info.Children.Add(header);
        var path=Label(detail);path.Margin=new Thickness(0,5,0,0);
        if(status==Availability.Ready){
            path.FontSize=13;path.VerticalAlignment=VerticalAlignment.Center;
            var filename=Path.GetFileName(detail);
            path.Text=filename;
            var show=new Button{Content="Show path",ToolTip="Show the full install location",
                Padding=new Thickness(7,2,7,2),Margin=new Thickness(0,4,0,0),MinHeight=30,
                FontSize=13,Background=Brushes.Transparent,BorderBrush=Brushes.Transparent,Foreground=Graphic.Ink("1D4BBC")};
            AutomationProperties.SetName(show,"Show path for "+appNames[i]);
            AutomationProperties.SetLiveSetting(path,AutomationLiveSetting.Polite);
            bool expanded=false;
            show.Click+=(_,_)=>{
                expanded=!expanded;
                path.Text=expanded?detail:filename;
                show.Content=expanded?"Hide path":"Show path";
                show.ToolTip=expanded?"Hide the install location":"Show the full install location";
                AutomationProperties.SetName(show,show.Content+" for "+appNames[i]);
            };
            var fileRow=Pair(path,show);
            info.Children.Add(fileRow);
        }
        else info.Children.Add(path);
        var controls=new StackPanel{Orientation=Orientation.Horizontal};
        if(status==Availability.Missing){
            var get=InstallButton(i,"Get "+appNames[i],()=>Go(2));
            get.Margin=new Thickness(0,0,8,0);controls.Children.Add(get);
        }
        if(status is Availability.Ready or Availability.Missing){
            var browse=ActionButton("Browse",()=>PickFile(i));
            AutomationProperties.SetName(browse,"Browse for "+appNames[i]);
            controls.Children.Add(browse);
        }
        var glyph=new Glyph(i==0?"gamepad-2":"wrench",20);
        glyph.Foreground=Graphic.Ink(i==0?"214DC5":"993F08");glyph.HorizontalAlignment=HorizontalAlignment.Center;
        var icon=new Border{Child=glyph,CornerRadius=new CornerRadius(11),Width=40,Height=40,VerticalAlignment=VerticalAlignment.Center,
            Background=Graphic.Ink(i==0?"E5EEFF":"FFEAD8"),Margin=new Thickness(0,0,14,0)};
        var row=Pair(info,controls);row.Children.Insert(0,icon);
        Panel.Children.Add(new Border{Child=row,Background=Graphic.Ink("F6F8FC"),CornerRadius=new CornerRadius(12),
            Padding=new Thickness(16,15,16,15),Margin=new Thickness(0,0,0,10)});
    }
    void LauncherFiles(int mask,Availability[] status){
        var active=Enumerable.Range(0,2).Where(i=>(mask&(1<<i))!=0).ToArray();
        int ready=active.Where(i=>status[i]==Availability.Ready).Sum(i=>1<<i);
        var subtitle=Label(active.All(i=>status[i]==Availability.Open)?"Open on Desktop 2":
            ready==mask?"Ready to launch on Desktop 2":ready!=0?"One app is ready":"Check your apps");
        subtitle.Margin=new Thickness(0,6,0,20);Panel.Children.Add(subtitle);
        foreach(int i in active)AppRow(i,status[i]);
        if((mask&2)!=0&&(ready!=0||status[1]==Availability.Open)){
            var tip=Label("After Bee Swarm loads, click Start in Revolution. Use Hide to tray to keep it connected.");
            tip.Margin=new Thickness(0,8,0,10);Panel.Children.Add(tip);
        }
        if(mask==3&&ready!=0){
            var exit=new CheckBox{Content="Close this launcher once both apps open",IsChecked=windowOptions.CloseLauncher,
                Margin=new Thickness(0,2,0,8),ToolTip="Only the launcher closes. The viewer and both apps stay open."};
            exit.Click+=(_,_)=>{
                var next=windowOptions with{CloseLauncher=exit.IsChecked==true};
                try{next.Save(dataFolder);windowOptions=next;}
                catch{exit.IsChecked=windowOptions.CloseLauncher;Alert("Could not save the launcher preference.");}
            };
            Panel.Children.Add(exit);
        }
        CleanupRow();
        if(launchMask>0&&(Different(Current.Account)||mask!=Current.Apps))
            Panel.Children.Add(ActionButton("Use my saved profile instead",()=>{launchMask=0;Go(2);}));
        var buttons=new StackPanel{Orientation=Orientation.Horizontal};
        void Add(string caption,int which,bool primary){
            var button=ActionButton(caption,()=>LaunchPair(which),primary);
            button.Margin=new Thickness(8,0,0,0);buttons.Children.Add(button);
        }
        if(ready==3){Add("Roblox only",1,false);Add("Revolution only",2,false);}
        if(ready!=0)Add(ready==3?"Launch both apps":ready==1?"Launch Roblox":"Launch Revolution",ready,true);
        var refresh=Secondary("Check again",()=>Go(2));
        ShowActions(Pair(refresh,buttons));
    }
    bool launching;
    internal static bool BothVisible(Availability game,Availability macro)=>
        game==Availability.Open&&macro==Availability.Open;
    // Only the child launcher may exit. Never close the viewer or either app.
    async Task FinishLauncher(int generation,Profiles reviewed){
        bool Valid()=>production&&remote&&IsLoaded&&!shutdown&&!quitting&&!editing&&!authenticating&&
            !opening&&!launching&&IsEnabled&&windowOptions.CloseLauncher&&Menu.SelectedIndex==2&&
            generation==scanGeneration&&Program.Remote;
        try{
            int consecutive=0;
            for(int attempt=0;attempt<10;attempt++){
                await Task.Delay(attempt==0?1500:2500);
                if(!Valid())return;
                var visible=await Task.Run(()=>BothVisible(InspectApp(0,true),InspectApp(1,true)));
                if(!Valid())return;
                consecutive=visible?consecutive+1:0;
                if(consecutive<2)continue;
                if(SameLaunchProfile(reviewed))Close();
                return;
            }
            if(Valid())Alert("Both windows could not be confirmed. The launcher will stay open.");
        }catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException){
            if(Valid())Alert("Could not check the app windows. The launcher will stay open.");
        }
    }
    async void LaunchPair(int mask){
        if(installJob!=null){Alert("Finish installing before launching.");return;}
        if(!production||!Program.Remote||!Panel.IsEnabled||!remote||mask is <1 or >3||launching)return;
        var reviewed=model;
        var request=launchMask;
        bool CurrentReview()=>IsLoaded&&!shutdown&&!quitting&&Menu.SelectedIndex==2&&request==launchMask&&
            (request>0||!Different(reviewed.Active.Account))&&SameLaunchProfile(reviewed);
        var selected=chosen.ToArray();
        var indices=Enumerable.Range(0,2).Where(i=>(mask&(1<<i))!=0).ToArray();
        foreach(int i in indices)if(selected[i]==null||!ExecutableFile(selected[i]!,files[i])){
            Alert("Missing or invalid "+files[i]+". Choose the installed file first.");return;
        }
        var generation=scanGeneration;
        launching=true;
        string[] cleanup;
        try{cleanup=await OpenCleanup();}
        finally{launching=false;}
        if(generation!=scanGeneration||!CurrentReview()||!Program.Remote)return;
        if(MessageBox.Show(this,"Open "+AppLabel(mask)+" as "+Environment.UserName+" in this session?\n\n"+string.Join("\n\n",indices.Select(i=>selected[i]))+CleanupNotice(cleanup),"Confirm app launch",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        if(!CurrentReview()){Alert("Profile changed. Reopen Launch apps to check the account.");return;}
        scanGeneration++; // Cancel an earlier post-launch check before starting again.
        launching=true;
        Root.IsEnabled=CommandBar.IsEnabled=Panel.IsEnabled=Menu.IsEnabled=Actions.IsEnabled=false;
        try{
            Alert("Checking running apps…");
            int started=0,skipped=0;
            string cleanupResult="";
            foreach(int i in indices){
                string file=selected[i]!;
                if(!Program.Remote||!ExecutableFile(file,files[i]))throw new IOException();
                // Recheck each launch independently without blocking the UI thread.
                var state=await Task.Run(()=>InspectApp(i,true));
                if(state==Availability.Background){
                    Alert(i==0?"Roblox is running without a visible window. If it is still loading, wait. Otherwise exit Roblox from the Desktop 2 tray and try again.":
                        "Revolution is running without a visible window. Check the Desktop 2 tray and close any idle copy on your main desktop.");
                    return;
                }
                if(state==Availability.Open){skipped|=1<<i;continue;}
                if(state!=Availability.Ready){Alert(state==Availability.Conflict?"Close Revolution on your main desktop and try again.":"Check the open copies of "+appNames[i]+" and the selected account, then try again.");return;}
                if(!CurrentReview()){Alert("Profile changed. Reopen Launch apps to check the account.");return;}
                if(!Program.Remote||!ExecutableFile(file,files[i]))throw new IOException();
                if(started==0&&cleanup.Length>0){
                    Alert("Checking selected Desktop 2 apps…");
                    cleanupResult=await CleanForLaunch(cleanup,CurrentReview);
                    if(!CurrentReview()||!Program.Remote||!ExecutableFile(file,files[i]))return;
                }
                Alert(i==0?"Opening Bee Swarm Simulator…":"Opening Revolution Macro…");
                var start=new ProcessStartInfo(file){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file)!};
                if(i==0)start.ArgumentList.Add("roblox://experiences/start?placeId=1537690962");
                using var proc=Process.Start(start)??throw new IOException();
                started|=1<<i;
                if(i==0&&mask==3)await Task.Delay(2500);
            }
            string feedback=started==0?"":"Requested launch of "+AppLabel(started)+". ";
            if(skipped!=0)feedback+="Already running here: "+AppLabel(skipped)+".";
            if(!CurrentReview())return;
            Go(2);
            Alert(feedback.Trim()+cleanupResult);
            if(started!=0&&windowOptions.CloseLauncher&&(request==0?Current.Apps:request)==3)
                _=FinishLauncher(scanGeneration,reviewed);
        }catch{Alert("Launch interrupted. Check file locations and permissions.");}
        finally{launching=false;Root.IsEnabled=CommandBar.IsEnabled=Panel.IsEnabled=Menu.IsEnabled=Actions.IsEnabled=true;}
    }
    internal enum AppState { Missing, Background, Visible, OtherUser, Unverified }
    internal static AppState AddWindow(AppState previous,bool visible)=>
        visible||previous==AppState.Visible?AppState.Visible:AppState.Background;
    internal static AppState WindowStateForApp(string name,int session){
        var state=AppState.Missing;
        using var identity=System.Security.Principal.WindowsIdentity.GetCurrent();
        var user=identity.User;
        if(user==null)return AppState.Unverified;
        foreach(var process in Process.GetProcessesByName(name)){
            using(process)try{
                if(state==AppState.OtherUser||process.SessionId!=session)continue;
                var match=MacroGuard.OwnerMatches(process.Id,user);
                if(match==false){state=AppState.OtherUser;continue;}
                if(match==null){state=AppState.Unverified;continue;}
                if(state==AppState.Unverified)continue;
                state=AddWindow(state,process.MainWindowHandle!=IntPtr.Zero);
            }catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception){state=AppState.Unverified;}
        }
        return state;
    }
}
