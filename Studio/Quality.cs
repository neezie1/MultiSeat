using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;
namespace Studio;

internal static class Quality {
    // Synthetic image headers and an empty section for disk discovery tests.
    // Fixtures have no instructions or entry point and are never started.
    internal static void SampleImage(string path){
        using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
        using var writer=new BinaryWriter(file);
        file.SetLength(1024);
        writer.Write((ushort)0x5a4d);
        file.Position=60;writer.Write(128);
        file.Position=128;writer.Write(0x4550);
        writer.Write((ushort)0x14c);writer.Write((ushort)1);
        file.Position=148;writer.Write((ushort)224);writer.Write((ushort)0x102);
        writer.Write((ushort)0x10b);
        file.Position=244;writer.Write(16);
        file.Position=392;writer.Write(512);writer.Write(512);
    }
    static bool Same(SecureString pass,char[] expected){
        var p=Marshal.SecureStringToGlobalAllocUnicode(pass);
        try{
            if(pass.Length!=expected.Length)return false;
            for(int i=0;i<expected.Length;i++)if((char)Marshal.ReadInt16(p,i*2)!=expected[i])return false;
            return true;
        }finally{Marshal.ZeroFreeGlobalAllocUnicode(p);}
    }
    internal static int Run(string dir){
        foreach(var work in new[]{new System.Drawing.Rectangle(0,0,1280,670),new(-1920,40,1920,1040),new(3840,-300,2560,1410)}){
            var mini=Viewer.MiniBounds(work,new System.Drawing.Size(16,39),36);
            if(!work.Contains(mini)||mini.Width<360||mini.Height-75!=(mini.Width-16)*9/16)return 149;
        }
        if(Shell.AddWindow(Shell.AppState.Missing,false)!=Shell.AppState.Background||
            Shell.AddWindow(Shell.AppState.Background,true)!=Shell.AppState.Visible||
            Shell.AddWindow(Shell.AppState.Visible,false)!=Shell.AppState.Visible||
            Shell.WindowStateForApp("MultiSeat",-1)!=Shell.AppState.Missing)return 145;
        if(Program.BeeSwarmRoute(false,false)!=(false,0)||Program.BeeSwarmRoute(false,true)!=(true,0)||
            Program.BeeSwarmRoute(true,false)!=(false,0)||Program.BeeSwarmRoute(true,true)!=(false,0))return 143;
        if(!DesktopAccounts.CheckPicker())return 146;
        foreach(var n in new[]{"1","2","3"}){
            if(Program.AppRequest(["--apps",n],true)!=0||Program.AppRequest(["--signed-in-apps",n],true)!=int.Parse(n)
                ||Program.AppRequest(["--signed-in-apps",n],false)!=-1)return 147;
        }
        if(Program.AppRequest(["--signed-in-apps","0"],true)!=-1||Program.AppRequest(["--apps","4"],true)!=-1)return 147;
        if(Shell.Assess(Shell.AppState.OtherUser,true,false)!=Shell.Availability.OtherUser||
            Shell.Assess(Shell.AppState.Unverified,true,false)!=Shell.Availability.Unknown||
            Shell.Assess(Shell.AppState.Missing,true,true)!=Shell.Availability.Conflict||
            Shell.Assess(Shell.AppState.Visible,true,false)!=Shell.Availability.Open||
            Shell.Assess(Shell.AppState.Background,false,false)!=Shell.Availability.Background)return 148;
        using(var self=System.Security.Principal.WindowsIdentity.GetCurrent()){
            if(self.User==null||!MacroGuard.SameUser(Environment.ProcessId,self.User)||
                MacroGuard.SameUser(Environment.ProcessId,new System.Security.Principal.SecurityIdentifier("S-1-0-0")))return 144;
        }
        foreach(bool other in new[]{false,true})
        foreach(bool direct in new[]{false,true})
        foreach(bool exists in new[]{false,true})
            if(Shell.FirstRun(other,direct,exists)==(other||direct||exists))return 43;
        if(!LocalAccount.Eligible(0x10200,1,0)||LocalAccount.Eligible(0x200,2,0)||
            LocalAccount.Eligible(0x202,1,0)||LocalAccount.Eligible(0x210,1,0)||
            LocalAccount.Eligible(0x200,1,1)||LocalAccount.Eligible(0x200,0,0))return 44;
        if(!Shell.AccountOK("Second User")||Shell.AccountOK("Name ")||Shell.AccountOK(" User")||
            Shell.AccountOK("a@b.com")||Shell.AccountOK(new string('a',21)))return 45;
        if(LocalAccount.Check(Environment.UserName,out _)!=null)return 46;
        var store=new SignIns(dir);
        const string id="S-1-5-21-11-12-13-1001",otherId="S-1-5-21-11-12-13-1002";
        using var value=new SecureString();
        var chars=Convert.ToHexString(RandomNumberGenerator.GetBytes(18)).ToCharArray();
        chars[1]='ñ';chars[2]='中';
        try{
            if(store.Any())return 47;
            try{store.Save(id,value);return 48;}catch(ArgumentException){}
            foreach(char letter in chars)value.AppendChar(letter);
            store.Save(id,value);
            if(!store.Exists(id)||store.Exists(otherId))return 49;
            using(var copy=store.Open(id))if(!Same(copy,chars)||!copy.IsReadOnly())return 50;
            var contents=File.ReadAllBytes(store.FileFor(id));
            if(contents.AsSpan().IndexOf(Encoding.Unicode.GetBytes(chars))>=0)return 51;
            File.WriteAllBytes(store.FileFor(otherId),contents);
            try{using var wrong=store.Open(otherId);return 52;}catch(CryptographicException){}
            File.WriteAllBytes(store.FileFor(id),new byte[]{1,2,3});
            try{using var broken=store.Open(id);return 53;}catch(CryptographicException){}
            store.Save(id,value);store.Forget(otherId);
            if(store.Exists(otherId)||!store.Any())return 54;
            var desktop=new SignIns(dir,desktop:true);
            try{
                if(desktop.Any()||desktop.Exists(id))return 204;
                File.WriteAllBytes(desktop.FileFor(id),contents);
                try{using var crossed=desktop.Open(id);return 205;}catch(CryptographicException){}
                desktop.Save(id,value);
                using(var copy=desktop.Open(id))if(!Same(copy,chars)||!copy.IsReadOnly())return 206;
                var earlierAttempt=desktop.BeginDesktopAttempt(id);
                if(!new SignIns(dir,desktop:true).Paused(id)||store.Paused(id))return 212;
                try{desktop.BeginDesktopAttempt(id);return 213;}catch(IOException){}
                desktop.Save(id,value);
                if(desktop.Paused(id))return 214;
                var next=desktop.BeginDesktopAttempt(id);
                desktop.Connected(id,earlierAttempt);
                if(!desktop.Paused(id))return 215;
                desktop.Connected(id,next);
                if(desktop.Paused(id)||!desktop.Exists(id))return 216;
                desktop.BeginDesktopAttempt(id);
                desktop.ForgetAll();
                if(desktop.Exists(id)||desktop.Paused(id)||!store.Exists(id))return 207;
                desktop.Save(id,value);desktop.BeginDesktopAttempt(id);desktop.Forget(id);
                if(desktop.Any()||desktop.Paused(id)||!store.Exists(id))return 208;
            }finally{desktop.ForgetAll();}
            var test=new LocalAccount("Test User",id);
            for(int mask=1;mask<=3;mask++){
                var start=Shell.LauncherStart(test,value,mask,Environment.ProcessPath!);
                if(start.UseShellExecute||!start.LoadUserProfile||start.Domain!=Environment.MachineName||
                    start.UserName!=test.Name||start.Password!=value||start.Arguments!=""||
                    !start.ArgumentList.SequenceEqual(new[]{"--signed-in-apps",mask.ToString()}))return 55;
            }
            try{Shell.LauncherStart(test,value,4,Environment.ProcessPath!);return 56;}catch(InvalidOperationException){}
        }finally{Array.Clear(chars);store.ForgetAll();}
        if(store.Any())return 57;
        var roblox=Path.Combine(dir,"Roblox","Versions");
        var first=Path.Combine(roblox,"one");var second=Path.Combine(roblox,"two");
        var rev=Path.Combine(dir,"Programs","RevolutionMacro");
        var a=Path.Combine(first,"RobloxPlayerBeta.exe");var b=Path.Combine(second,"RobloxPlayerBeta.exe");
        var c=Path.Combine(rev,"RevolutionMacro.exe");
        try{
            if(Shell.Detect(dir,0)!=null||Shell.Detect(dir,1)!=null||Shell.Detect(dir,-1)!=null)return 58;
            foreach(var path in new[]{first,second,rev})Directory.CreateDirectory(path);
            foreach(var path in new[]{a,b,c})SampleImage(path);
            if(Shell.LocateApp(first,0,[dir])!=b&&Shell.LocateApp(first,0,[dir])!=a)return 59;
            File.SetLastWriteTimeUtc(a,DateTime.UtcNow.AddDays(-1));
            if(Shell.Detect(dir,0)!=b||Shell.Detect(dir,1)!=c)return 59;
            using(var clipped=File.OpenWrite(b))clipped.SetLength(512);
            if(Shell.Detect(dir,0)!=a||Shell.ExecutableFile(b,"RobloxPlayerBeta.exe"))return 60;
            File.WriteAllBytes(b,[]);
            if(Shell.Detect(dir,0)!=a)return 60;
            File.Delete(b);
            if(Shell.Detect(dir,0)!=a||Shell.LocateApp(first,0,[dir])!=a)return 60;
        }finally{
            foreach(var path in new[]{a,b,c})File.Delete(path);
            foreach(var path in new[]{first,second,roblox,Path.Combine(dir,"Roblox"),rev,Path.Combine(dir,"Programs")})
                if(Directory.Exists(path))Directory.Delete(path);
        }
        return 0;
    }
}
public partial class Shell{
    // No network, sign-in, or viewer interaction. Complete checks synchronously
    // so a delayed first request is caught without sleeping in the test suite.
    internal bool CheckUpdateLaunches(string dir){
        if(production||dataFolder!=dir||File.Exists(OptOutPath))return false;
        var originalRemote=remote;
        var previousPage=settingsPage;
        int requests=0,opens=0;
        var sample=new Release("65535.0.0",1,new string('A',64),"");
        testFeed=_=>{requests++;return System.Threading.Tasks.Task.FromResult(sample);};
        try{
            remote=false;Go(0);
            if(!ScheduleUpdates().IsCompletedSuccessfully||requests!=1||updateLink?.Visibility!=Visibility.Visible)return false;
            if(CanRestart(true,-1,false)||CanRestart(false,2,false)||CanRestart(false,-1,true)||!CanRestart(false,-1,false))return false;
            ready=sample.Version;UpdateControls();
            if(updateLink.Content as string!="Update ready")return false;
            ready=null;UpdateControls();
            _=ScheduleUpdates();
            if(requests!=1)return false;
            OpenFromShortcut(()=>opens++);
            if(requests!=2||opens!=1)return false;
            fetching=true;
            OpenFromShortcut(()=>opens++);
            fetching=false;
            if(requests!=2||opens!=2)return false;
            File.WriteAllText(OptOutPath,"");
            OpenFromShortcut(()=>opens++);
            if(requests!=2||opens!=3)return false;
            if(!CheckForUpdate().IsCompletedSuccessfully||requests!=3)return false;
            File.Delete(OptOutPath);
            remote=true;updateScheduleStarted=false;
            if(!ScheduleUpdates().IsCompletedSuccessfully||requests!=4)return false;
            ShowUpdates();
            if(settingsPage!=3||updateDisplay==null)return false;
            var pending=new System.Threading.Tasks.TaskCompletionSource<Release>();
            testFeed=token=>{token.Register(()=>pending.TrySetCanceled(token));return pending.Task;};
            var checking=CheckForUpdate();
            if(!fetching||checking.IsCompleted||updateJob==null)return false;
            CancelUpdate();
            var clock=System.Diagnostics.Stopwatch.StartNew();
            while(!checking.IsCompleted&&clock.ElapsedMilliseconds<3000)
                Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            if(!checking.IsCompletedSuccessfully||fetching||updateJob!=null||!updateStatus.StartsWith("Cancelled"))return false;
            testFeed=_=>throw new System.Net.Http.HttpRequestException();
            OpenFromShortcut(()=>opens++);
            if(opens!=4||fetching||!updateStatus.Contains("unavailable"))return false;
            testFeed=_=>System.Threading.Tasks.Task.FromResult(sample with{Version=Release.Current.ToString()});
            OpenFromShortcut(()=>opens++);
            return opens==5&&update==null&&updateStatus.StartsWith("Up to date");
        }finally{
            File.Delete(OptOutPath);
            testFeed=null;update=null;ready=null;fetching=false;updateScheduleStarted=false;
            remote=originalRemote;settingsPage=previousPage;Go(0);
        }
    }
    internal bool CheckFlow(string dir){
        if(production||dataFolder!=dir)return false;
        if(remote)return true;
        IEnumerable<FrameworkElement> Children(FrameworkElement item){
            yield return item;
            foreach(var child in LogicalTreeHelper.GetChildren(item).OfType<FrameworkElement>())
                foreach(var nested in Children(child))yield return nested;
        }
        void FinishScan(){
            var limit=System.Diagnostics.Stopwatch.StartNew();
            while(discovery is {IsCompleted:false}){
                if(limit.Elapsed.TotalSeconds>8)throw new TimeoutException();
                Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                System.Threading.Thread.Sleep(1);
            }
            discovery?.GetAwaiter().GetResult();
        }
        Button ButtonFor(string title){
            if(remote)FinishScan();
            return Children(Panel).Concat(Children(PageActions)).OfType<Button>().Single(b=>b.Content as string==title);
        }
        bool HasLaunch(){FinishScan();return Children(PageActions).OfType<Button>().Any(b=>b.Content is string t&&t.StartsWith("Launch "));}
        void Click(string title)=>ButtonFor(title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var original=model;
        try{
            windowOptions=WindowPreferences.Load(dir);
            testApps=dir;model=Profiles.Default(new());Go(1);
            if(!CheckTheme())return false;
            SetCompact(true);
            if(Menu.Tag as string!="Compact"||Sidebar.Width!=71||Wordmark.Visibility!=Visibility.Collapsed)return false;
            SetCompact(false);
            if(Menu.Tag as string!="Full"||Sidebar.Width!=192||Wordmark.Visibility!=Visibility.Visible)return false;
            AdaptShell();
            Go(0);
            var ranges=Children(Overview).OfType<RadioButton>().Where(r=>r.GroupName=="CpuRange").ToArray();
            if(ranges.Length!=2||!ranges.All(b=>b.Focusable&&b.IsTabStop)||launchPicker.Child is not Button {IsTabStop:true})return false;
            ranges[0].IsChecked=true;if(plot.Span!=20)return false;
            ranges[1].IsChecked=true;if(plot.Span!=60)return false;
            Go(3);
            void Category(string text)=>Children(Panel).OfType<RadioButton>().Single(b=>b.Content as string==text).IsChecked=true;
            Category("Privacy");_=ButtonFor("Forget all");
            Click("Save password");
            if(entry==null||ButtonFor("Save password").IsEnabled)return false;
            var draftPassword=entry;
            draftPassword.Password="temporary test input";
            if(!ButtonFor("Save password").IsEnabled)return false;
            Click("Cancel");
            using(var cleared=draftPassword.SecurePassword)
                if(cleared.Length!=0||entry!=null||DesktopPasswords.Any())return false;
            Category("Display & system");_=ButtonFor("Edit profile");
            Category("App data");_=ButtonFor("Reset data");
            Category("Updates");_=ButtonFor("Check now");
            if(ButtonFor("Restart MultiSeat").Visibility!=Visibility.Collapsed)return false;
            Go(0);ShowPerformance();
            if(!ButtonFor("Compare both").IsEnabled||!Commands().Any(c=>c.Title=="Viewer performance"))return false;
            Go(4);Category("Performance");
            if(!ButtonFor("Measure open").IsEnabled||!ButtonFor("Measure hidden").IsEnabled||
               ButtonFor("Save results").IsEnabled||ButtonFor("Cancel test").Visibility==Visibility.Visible)return false;
            Click("Compare both");Click("Measure hidden");
            if(measurement!=null||openSample!=null||hiddenSample!=null)return false;
            Category("Diagnostics");Go(3);
            Category("Viewer");_=ButtonFor(windowOptions.AppAlerts?"Disable alerts":"Enable alerts");
            try{
                if(LoadCleanup().Length!=0||!CheckLaunchReview())return false;
                if(!CleanForLaunch([new ReviewItem("Spotify",new Target(1,1,"spotify",1,1,@"D:\Apps\Spotify.exe"),0)],()=>true).GetAwaiter().GetResult().Equals(""))return false;
                if(CleanupInventory.ProductMatches("ChatGPT","Codex")||CleanupInventory.ProductMatches("ChatGPT",null)||
                    !CleanupInventory.ProductMatches("ChatGPT","ChatGPT"))return false;
                var scanRoot=Path.Combine(dir,"inventory");
                var fixture=Path.Combine(scanRoot,"Discord","app-1.2.3","Discord.exe");
                var labels=new System.Collections.Generic.HashSet<string>();
                CleanupInventory.SearchFolders(labels,[scanRoot]);
                if(labels.Count!=0||CleanupInventory.FileLabel(fixture)!=null)return false;
                Directory.CreateDirectory(Path.GetDirectoryName(fixture)!);
                try{
                    File.WriteAllText(fixture,"test");
                    if(CleanupInventory.FileLabel(fixture)!=null)return false;
                    File.Delete(fixture);
                    Quality.SampleImage(fixture);
                    File.WriteAllText(fixture+".old","test");
                    CleanupInventory.SearchFolders(labels,[scanRoot]);
                    if(!labels.SetEquals(["Discord"])||CleanupInventory.FileLabel("\""+fixture+"\",0")!="Discord"||
                        CleanupInventory.FileLabel(fixture+".old")!=null)return false;
                    File.Delete(fixture);labels.Clear();CleanupInventory.SearchFolders(labels,[scanRoot]);
                    if(labels.Count!=0)return false;
                }finally{
                    File.Delete(fixture);File.Delete(fixture+".old");
                    Directory.Delete(Path.GetDirectoryName(fixture)!);
                    Directory.Delete(Path.Combine(scanRoot,"Discord"));
                    Directory.Delete(scanRoot);
                }
                var windows=new System.Collections.Generic.Dictionary<string,Usage>{
                    ["Spotify"]=new Usage{Window=new Target(1,1,"spotify",1,1,@"D:\Apps\Spotify.exe")},
                    ["Steam"]=new Usage(),
                    ["Windows"]=new Usage{Window=new Target(2,2,"explorer",1,2,@"C:\Windows\explorer.exe")}
                };
                if(!MatchingWindows(["Steam","Spotify","Discord","Windows"],windows).Select(x=>x.Key).SequenceEqual(new[]{"Spotify"}))return false;
                const string firstApp=@"exe|D:\Portable\One\Sketch.exe",otherApp=@"exe|E:\Programs\Two\Sketch.exe";
                if(!CanClean([firstApp],[firstApp],firstApp)||CanClean([firstApp],[otherApp],firstApp)||
                   SafeChoices([firstApp,otherApp]).Length!=2||CleanupInventory.Display(firstApp)!="Sketch.exe")return false;
                foreach(string invalid in new[]{@"exe|\\server\share\App.exe",@"exe|C:\Windows\System32\cmd.exe",
                    @"exe|C:\Tools\..\app.exe",@"exe|C:\Apps\RobloxPlayerBeta.exe",@"exe|D:\User\RevolutionMacro.exe",
                    @"exe|C:\Apps\MultiSeat.exe",@"exe|E:\Tools\foo.dll",@"exe|C:\Bin\MsMpEng.exe",@"exe|C:\Tools\app.exe -arg"})
                    if(SafeChoices([firstApp,invalid]).Length!=0)return false;
                var readout=new CleanupInventory.Activity();
                readout.Record(0,5,1024);
                readout.Record(1,5,7000);
                readout.Record(5,5,250);
                readout.Record(5,5,60);
                var measured=readout.Apply(new CleanupInventory.Entry("Steam","Steam","Installed"));
                if(!measured.OnSecond||!measured.Running||!measured.Elsewhere||measured.SecondBytes!=310)return false;
                sampleCleanup=[firstApp,otherApp,"Steam","Discord"];
                Click("Choose apps");
                var query=Children(Panel).OfType<TextBox>().Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Search apps");
                var mode=Children(Panel).OfType<ComboBox>().Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Filter apps");
                try{CleanupInventory.ScanPicker([],new System.Threading.CancellationToken(true));return false;}
                catch(OperationCanceledException){}
                query.Text="sketch";
                var matching=Children(Panel).OfType<CheckBox>().Where(b=>b.ToolTip is string p&&p.EndsWith("Sketch.exe")).ToArray();
                if(matching.Length!=2)return false;
                var chosenBox=matching.Single(b=>b.ToolTip as string==firstApp[4..]);
                chosenBox.IsChecked=true;
                for(int pass=0;pass<10;pass++){
                    query.Text=@"E:\Programs\Two";
                    if(Children(Panel).Contains(chosenBox))return false;
                    query.Text=@"D:\Portable";
                    if(!Children(Panel).Contains(chosenBox)||chosenBox.IsChecked!=true)return false;
                }
                query.Clear();mode.SelectedIndex=1;
                if(!Children(Panel).OfType<CheckBox>().Any(b=>b.Content as string=="Steam"))return false;
                mode.SelectedIndex=3;
                if(!Children(Panel).OfType<CheckBox>().Any(b=>b.Content as string=="Steam")||
                    Children(Panel).OfType<CheckBox>().Any(b=>b.Content as string=="Discord"))return false;
                mode.SelectedIndex=2;
                if(Children(Panel).OfType<CheckBox>().Single(b=>b.ToolTip as string==firstApp[4..]).IsChecked!=true)return false;
                Click("Save selection");
                if(!LoadCleanup().SequenceEqual(new[]{firstApp})||LaunchCleanup().Length!=0)return false;
                Click("Choose apps");Click("Clear selection");Click("Save selection");
                sampleCleanup=[];
                Click("Choose apps");
                if(ButtonFor("Save selection").IsEnabled)return false;
                sampleCleanup=["Spotify","Steam","Spotify"];
                Click("Scan again");
                bool Listed(string app)=>Children(Panel).OfType<CheckBox>().Any(b=>b.Content as string==app);
                if(Listed("Discord")||!Listed("Steam"))return false;
                var spotify=Children(Panel).OfType<CheckBox>().Single(b=>b.Content as string=="Spotify");
                spotify.IsChecked=true;
                Click("Scan again");
                if(Children(Panel).OfType<CheckBox>().Single(b=>b.Content as string=="Spotify").IsChecked!=true)return false;
                Click("Save selection");
                sampleCleanup=["Steam"];
                Click("Choose apps");
                if(Listed("Spotify")||!Listed("Steam"))return false;
                Click("Save selection");
                if(!LoadCleanup().SequenceEqual(new[]{"Spotify"})||LaunchCleanup().Length!=0)return false;
                Click("Choose apps");
                var steam=Children(Panel).OfType<CheckBox>().Single(b=>b.Content as string=="Steam");
                steam.IsChecked=true;
                sampleCleanup=[];
                Click("Scan again");
                if(!Children(Panel).OfType<TextBlock>().Any(b=>b.Text.Contains("Spotify, Steam")))return false;
                sampleCleanup=["Steam"];Click("Scan again");
                Click("Remove missing");
                if(!Children(Panel).OfType<CheckBox>().Any(b=>b.Content as string=="Steam"&&b.IsChecked==true))return false;
                Click("Cancel");
                if(!LoadCleanup().SequenceEqual(new[]{"Spotify"}))return false;
                Click("Choose apps");Click("Clear selection");Click("Save selection");
                if(File.Exists(CleanupFile))return false;
                foreach(var bad in new[]{"[","null","[null]","[\"Spotify\",\"explorer\"]",new string('x',1025)}){
                    File.WriteAllText(CleanupFile,bad);
                    if(LoadCleanup().Length!=0)return false;
                }
                foreach(var name in new[]{"Roblox","Revolution","MultiSeat","Explorer","svchost","MsMpEng","unknown"}){
                    if(CanClean([name],[name],name)||SafeChoices([name]).Length!=0)return false;
                }
                foreach(var name in CleanupChoices){
                    if(!CanClean([name],[name],name)||CanClean([],[name],name)||CanClean([name],[],name)||
                        SafeChoices([name,name]).Length!=1||CleanupInventory.Display(name)!=name)return false;
                }
            }finally{File.Delete(CleanupFile);}
            var viewerSettings=windowOptions;
            foreach(var caption in new[]{"Enable","Mute"}){
                var pref=Children(Panel).OfType<CheckBox>().Single(b=>b.Content as string==caption);
                var value=pref.IsChecked;
                pref.IsChecked=value!=true;
                pref.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(WindowPreferences.Load(dir)!=windowOptions||windowOptions==viewerSettings)return false;
                pref.IsChecked=value;
                pref.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(WindowPreferences.Load(dir)!=viewerSettings||windowOptions!=viewerSettings)return false;
            }
            var saved=model;
            foreach(var title in new[]{"Pine","Coconut","Blue"})model=model.Update(-1,Current with{Name=title});
            Go(1);
            var filter=Children(Panel).OfType<TextBox>().Single();
            filter.Text="pine";if(Children(Panel).OfType<Border>().Count(b=>b.Visibility==Visibility.Collapsed)<3)return false;
            Click("Clear");if(filter.Text!="")return false;
            model=saved;Go(1);
            Click("Duplicate selected");
            if(!editing)return false;
            Click("Create and select");
            if(model.Items.Length!=2||Current.Name!="Profile copy"||Current.ShareClipboard)return false;
            Click("Duplicate selected");
            Click("Create and select");
            if(model.Items.Length!=3||Current.Name!="Profile copy 2")return false;
            Go(4);
            if(Program.Child<=0&&!ButtonFor("Save report").IsEnabled)return false;
            bool previous=windowOptions.AppAlerts;
            Click(previous?"Disable alerts":"Enable alerts");
            if(WindowPreferences.Load(dir).AppAlerts==previous||watchTimer.IsEnabled)return false;
            Click(previous?"Enable alerts":"Disable alerts");
            if(WindowPreferences.Load(dir).AppAlerts!=previous)return false;
            File.Delete(Profiles.FileName(dir));
            model=Profiles.Default(new());Go(2);
            if(showStep==null||Current.Account!=""||Current.ShareClipboard)return false;
            FinishScan();
            if(Children(Panel).OfType<ComboBox>().Any()||!ButtonFor("Change account").IsEnabled)return false;
            if(ButtonFor("Use setup ZIP").Visibility!=Visibility.Visible||!ButtonFor("Use setup ZIP").IsEnabled)return false;
            if(ButtonFor("Get Roblox").Visibility!=Visibility.Visible||ButtonFor("Install").Visibility!=Visibility.Visible)return false;
            Click("Change account");
            if(Children(Panel).OfType<ComboBox>().Single().SelectedValue as string!="")return false;
            var current=model;
            model=model.Update(0,Current with{Account="MissingSeatTest"});
            Go(2);Click("Change account");
            var account=Children(Panel).OfType<ComboBox>().Single();
            if(account.SelectedValue as string!="MissingSeatTest")return false;
            Click("Continue");
            if(!Children(Panel).OfType<ComboBox>().Any())return false;
            model=current;Go(2);
            var boxes=Children(Panel).OfType<CheckBox>().ToList();
            FinishScan();
            if(boxes.Count!=3||boxes.Take(2).Any(b=>b.IsChecked==true)||boxes[2].Visibility!=Visibility.Collapsed)return false;
            string setupDir=Path.Combine(dir,"Programs","RevolutionMacro");
            string setupFile=Path.Combine(setupDir,"RevolutionMacro.exe");
            Directory.CreateDirectory(setupDir);
            try{
                Quality.SampleImage(setupFile);
                Click("Check again");FinishScan();
                if(boxes[0].IsChecked==true||boxes[1].IsChecked!=true||boxes[2].Visibility!=Visibility.Visible)return false;
                if(ButtonFor("Install").Visibility!=Visibility.Collapsed||ButtonFor("Get Roblox").Visibility!=Visibility.Visible)return false;
                boxes[1].IsChecked=false;
                Click("Check again");FinishScan();
                if(boxes[1].IsChecked==true)return false;
                boxes[1].IsChecked=true;
                string versions=Path.Combine(dir,"Roblox","Versions");
                string game=Path.Combine(versions,"RobloxPlayerBeta.exe");
                Directory.CreateDirectory(versions);
                try{
                    Quality.SampleImage(game);
                    Click("Check again");FinishScan();
                    if(ButtonFor("Use setup ZIP").Visibility!=Visibility.Collapsed)return false;
                }finally{
                    File.Delete(game);Directory.Delete(versions);Directory.Delete(Path.GetDirectoryName(versions)!);
                }
            }finally{
                File.Delete(setupFile);Directory.Delete(setupDir);Directory.Delete(Path.GetDirectoryName(setupDir)!);
            }
            foreach(var box in boxes)box.IsChecked=false;
            if(boxes[2].Visibility!=Visibility.Collapsed)return false;
            bool PreviewSays(string text)=>Children(Panel).OfType<TextBlock>().Any(t=>t.Text==text);
            if(!PreviewSays("None selected")||!PreviewSays("1280 × 720"))return false;
            boxes[1].IsChecked=true;boxes[2].IsChecked=true;
            if(!PreviewSays("1920 × 1080")||!PreviewSays("Revolution"))return false;
            boxes[2].IsChecked=false;boxes[1].IsChecked=false;
            if(ButtonFor("Save and continue").IsEnabled||File.Exists(Profiles.FileName(dir)))return false;
            boxes[0].IsChecked=true;
            if(!ButtonFor("Save and continue").IsEnabled)return false;
            Click("Change account");Click("Continue");FinishScan();
            boxes=Children(Panel).OfType<CheckBox>().ToList();
            if(boxes[2].IsChecked!=false||boxes[2].Visibility!=Visibility.Collapsed)return false;
            boxes[1].IsChecked=true;
            if(boxes[2].Visibility!=Visibility.Visible||boxes[2].IsChecked!=false)return false;
            boxes[1].IsChecked=false;
            Click("Save and continue");
            if(Profiles.Load(dir).Active.Apps!=1||Current.Account!=""||Current.Width!=1280)return false;
            Click("Go to overview");
            if(Menu.SelectedIndex!=0)return false;
            Go(2);FinishScan();
            boxes=Children(Panel).OfType<CheckBox>().ToList();
            if(boxes[0].IsChecked!=true||boxes[1].IsChecked==true)return false;
            SetApp(0,false,offline:true);
            if(processes[0].Text!="Offline")return false;
            SetApp(0,false);
            if(processes[0].Text!="Not running")return false;
            Go(0);
            remote=true;launchMask=3;Go(2);
            Go(1);FinishScan();
            if(launchMask!=0||CommandBar.Visibility==Visibility.Visible||Children(Panel).OfType<Button>().Any(b=>b.Content as string=="Launch both apps"))return false;
            OpenLaunchReview(3);
            if(HasLaunch())return false;
            if(Children(Panel).OfType<Button>().Any(b=>b.Content as string=="Use my saved profile instead")==false)return false;
            if(!ButtonFor("Get Roblox Player").IsEnabled||!ButtonFor("Get Revolution Macro").IsEnabled)return false;
            if(!ButtonFor("Use setup ZIP").IsEnabled)return false;
            var setupCache=Directory.CreateDirectory(Path.Combine(dir,"MultiSeat","Installers")).FullName;
            var cached=Path.Combine(setupCache,AppInstall.Name(0));
            try{
                File.WriteAllText(cached,"placeholder");
                Click("Check again");
                if(!ButtonFor("Get Roblox Player").IsEnabled||!ButtonFor("Use setup ZIP").IsEnabled)return false;
                File.Delete(cached);Quality.SampleImage(cached);
                Click("Check again");
                if(!ButtonFor("Get Roblox Player").IsEnabled)return false;
                File.SetLastWriteTimeUtc(cached,DateTime.UtcNow.AddHours(-26));
                Click("Check again");
                if(!ButtonFor("Get Roblox Player").IsEnabled)return false;
            }finally{
                File.Delete(cached);Directory.Delete(setupCache);Directory.Delete(Path.GetDirectoryName(setupCache)!);
            }
            if(!downloads.SequenceEqual(new[]{"https://www.roblox.com/download","https://revolutionmacro.com/download"}))return false;
            var mock=Path.Combine(dir,"Programs","RevolutionMacro");
            Directory.CreateDirectory(mock);
            string testFile=Path.Combine(mock,"RevolutionMacro.exe");
            try{
                Quality.SampleImage(testFile);
                Click("Check again");
                if(!ButtonFor("Launch Revolution").IsEnabled||!ButtonFor("Get Roblox Player").IsEnabled)return false;
                if(Children(Panel).OfType<CheckBox>().Any(b=>b.Content as string=="Close this launcher once both apps open"))return false;
                if(ExpectBoth(1,0)||ExpectBoth(2,0)||ExpectBoth(0,3)||!ExpectBoth(1,2)||!ExpectBoth(2,1)||!ExpectBoth(3,0))return false;
                var versions=Path.Combine(dir,"Roblox","Versions");
                var game=Path.Combine(versions,"RobloxPlayerBeta.exe");
                Directory.CreateDirectory(versions);
                try{
                    Quality.SampleImage(game);
                    Click("Check again");
                    if(!ButtonFor("Launch both apps").IsEnabled||!ButtonFor("Roblox only").IsEnabled)return false;
                    if(Children(Panel).OfType<Button>().Any(b=>b.Content as string=="Use setup ZIP"))return false;
                    var exit=Children(Panel).OfType<CheckBox>().Single(b=>b.Content as string=="Close this launcher once both apps open");
                    var initial=windowOptions.CloseLauncher;
                    // Simulate the dashboard changing macro mode after this launcher opened.
                    var external=WindowPreferences.Change(dir,p=>p with{MacroMode=!windowOptions.MacroMode});
                    foreach(bool value in new[]{!initial,initial}){
                        exit.IsChecked=value;
                        exit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if(windowOptions!=external with{CloseLauncher=value}||WindowPreferences.Load(dir)!=windowOptions)return false;
                    }
                    bool PathShown()=>Children(Panel).OfType<TextBlock>().Any(t=>t.Text==game);
                    var show=Children(Panel).OfType<Button>().First(b=>b.Content as string=="Show path");
                    if(PathShown())return false;
                    show.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(!PathShown())return false;
                    show.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(PathShown())return false;
                }finally{File.Delete(game);Directory.Delete(versions);Directory.Delete(Path.GetDirectoryName(versions)!);}
            }finally{
                File.Delete(testFile);Directory.Delete(mock);Directory.Delete(Path.GetDirectoryName(mock)!);
            }
            Click("Check again");
            if(HasLaunch())return false;
            launchMask=1;Go(2);
            if(HasLaunch())return false;
            launchMask=2;Go(2);
            if(HasLaunch())return false;
            var portable=Path.Combine(dir,"RevolutionMacro.exe");
            try{
                Quality.SampleImage(portable);
                browsed[1]=portable;
                Click("Check again");
                if(!ButtonFor("Launch Revolution").IsEnabled||chosen[1]!=portable)return false;
                Click("Remember location");FinishScan();
                if(browsed[1]!=null||ReadLocation(1)!=portable||ReadLocation(0)!=null||chosen[1]!=portable)return false;
                Go(0);OpenLaunchReview(2);FinishScan();
                if(!HasLaunch()||chosen[1]!=portable)return false;
                File.Delete(portable);
                Click("Check again");
                if(HasLaunch())return false;
                Click("Forget location");FinishScan();
                if(ReadLocation(1)!=null||File.Exists(LocationFile(1)))return false;
                File.WriteAllText(LocationFile(1),new string('a',8193));
                if(ReadLocation(1)!=null)return false;
                File.WriteAllText(LocationFile(1),Path.Combine(dir,"RobloxPlayerBeta.exe"));
                if(ReadLocation(1)!=null)return false;
            }finally{browsed[1]=null;File.Delete(portable);File.Delete(LocationFile(1));}
            model=Profiles.Default(new());launchMask=3;Go(2);FinishScan();
            if(Children(Panel).OfType<Button>().Any(b=>b.Content as string=="Use my saved profile instead"))return false;
            model=model.Update(0,Current with{Account="MissingSeatTest"});
            OpenLaunchReview(0);
            if(launchMask!=0||HasLaunch()||!ButtonFor("Use "+Environment.UserName+" once instead").IsEnabled)return false;
            if(SameLaunchProfile(model))return false;
            Go(0);
            if(CommandBar.Visibility!=Visibility.Collapsed||PageActions.Children.Count!=0)return false;
            return true;
        }finally{
            remote=false;launchMask=0;model=original;testApps=null;File.Delete(Profiles.FileName(dir));Go(0);
        }
    }
}
