using System;
using System.IO;
namespace Studio;

static class Checks {
    internal static int Run(bool headless=false){
        var dir=Directory.CreateTempSubdirectory("MultiSeatTests-").FullName;
        var file=Path.Combine(dir,"display.json");
        try{
            if(!Viewer.IsMinimize(0x0112,0xf022)||Viewer.IsMinimize(0x0112,0xf060)||Viewer.IsMinimize(0x0010,0xf020))return 34;
            if(Shell.Elapsed(7)!="7s"||Shell.Elapsed(61)!="1m 01s"||Shell.Elapsed(3660)!="1h 01m")return 35;
            if(!WindowPreferences.Load(dir).MinimiseToTray)return 36;
            File.WriteAllText(WindowPreferences.PathFor(dir),"{\"MinimiseToTray\":false}");
            if(WindowPreferences.Load(dir)!=new WindowPreferences(false,true))return 62;
            new WindowPreferences(true,false).Save(dir);
            if(WindowPreferences.Load(dir)!=new WindowPreferences(true,false))return 63;
            if(!FrameCounter.Reduced(32,0,32)||!FrameCounter.Reduced(32,14,30)||
                FrameCounter.Reduced(32,31,32)||FrameCounter.Reduced(32,0,2)||
                FrameCounter.Reduced(1,0,32)||FrameCounter.Reduced(32,double.NaN,32)||
                FrameCounter.Reduced(32,-1,32)||FrameCounter.Reduced(32,0,double.PositiveInfinity))return 68;
            new WindowPreferences(false,true,true).Save(dir);
            if(WindowPreferences.Load(dir)!=new WindowPreferences(false,true,true))return 69;
            if(Viewer.PollMs(true,true,true,true)!=15000||Viewer.PollMs(true,true,true,false)!=3000||
               Viewer.PollMs(false,true,true,true)!=500||Viewer.PollMs(true,false,true,true)!=1000||
               Viewer.PollMs(true,true,false,true)!=3000)return 64;
            foreach(int code in new[]{2,4,6})if(!Viewer.RelevantChange(3,3,code)||Viewer.RelevantChange(3,1,code))return 65;
            if(Viewer.RelevantChange(3,3,5)||Viewer.RelevantChange(0,0,4))return 66;
            for(int i=0;i<32;i++){
                bool B(int bit)=>(i&(1<<bit))!=0;
                bool expected=B(0)&&!B(1)&&B(2)&&(B(3)||!B(4));
                if(Shell.ShouldSample(B(0),B(1),B(2),B(3),B(4))!=expected)return 67;
            }
            foreach(var game in Enum.GetValues<Shell.Availability>())
            foreach(var macro in Enum.GetValues<Shell.Availability>())
                if(Shell.BothVisible(game,macro)!=(game==Shell.Availability.Open&&macro==Shell.Availability.Open))return 160;
            foreach(var name in new[]{"explorer","svchost","RobloxPlayerBeta","RevolutionMacro","MultiSeat","MsMpEng","unknown","steamwebhelper"})
                if(Shell.MayCloseApp(true,2,2,true,name))return 161;
            foreach(bool inside in new[]{true,false})
            foreach(bool owned in new[]{true,false})
            foreach(int session in new[]{0,1,2})
                if(Shell.MayCloseApp(inside,session,2,owned,"Spotify")!=(inside&&owned&&session==2))return 162;
            int testSession=int.MaxValue-Environment.ProcessId;
            using(var marker=new MacroSession()){
                if(MacroSession.Active(testSession))return 163;
                marker.Sync(testSession,true);
                if(!MacroSession.Active(testSession)||MacroSession.Active(testSession-1))return 164;
                marker.Sync(testSession,false);
                if(MacroSession.Active(testSession))return 165;
                marker.Sync(testSession,true);
            }
            if(MacroSession.Active(testSession))return 166;
            var macroSettings=new WindowPreferences(MacroMode:true,SilentDesktop:true,CloseLauncher:false);
            macroSettings.Save(dir);
            if(WindowPreferences.Load(dir)!=macroSettings)return 155;
            if(Viewer.PollMs(true,false,true,true,true)!=5000||Viewer.PollMs(true,false,true,false,true)!=1000||
               Viewer.PollMs(false,false,true,true,true)!=500||Viewer.PollMs(true,true,true,true,true)!=15000)return 156;
            if(Viewer.OpeningWidth(1920,1920,true)!=960||Viewer.OpeningWidth(1920,1920,false)!=1920||
               Viewer.OpeningWidth(1920,800,true)!=800)return 157;
            new WindowPreferences(false).Save(dir);
            if(WindowPreferences.Load(dir).MinimiseToTray)return 37;
            File.WriteAllText(WindowPreferences.PathFor(dir),"{invalid}");
            if(!WindowPreferences.Load(dir).MinimiseToTray)return 38;
            if(Options.Load(dir)!=new Options())return 11;
            new Options(1600,false).Save(dir);
            if(Options.Load(dir)!=new Options(1600,false))return 12;
            if(File.ReadAllText(file)!="{\"Width\":1600,\"Hardware\":false}")return 13;
            new Options(1920,true).Save(dir);
            if(Options.Load(dir).Width!=1920)return 14;
            foreach(var text in new[]{"null","not json","{\"Width\":18000}",new string('a',4096)}){
                File.WriteAllText(file,text);
                if(Options.Load(dir)!=new Options())return 15;
            }
            var defaults=Profiles.Load(dir);
            if(defaults.Items.Length!=1||defaults.Active.Account!="")return 22;
            if(defaults.Active.ShareClipboard)return 40;
            var alt=new SeatProfile("Test seat","Player_2",3,1600,false,1,ShareClipboard:true);
            var book=defaults.Update(-1,alt).Save(dir);
            if(Profiles.Load(dir).Active!=alt)return 23;
            var first=(book with{Selected=0}).Save(dir);
            try{book.Save(dir);return 24;}catch(InvalidOperationException){}
            if(Profiles.Load(dir).Active.Name!=defaults.Active.Name||Profiles.Load(dir).Active.ShareClipboard||!Profiles.Load(dir).Items[1].ShareClipboard)return 25;
            var edit=first.Update(1,alt with{Apps=2,Name="Evening",Width=1920}).Save(dir);
            if(Profiles.Load(dir).Active.Apps!=2||edit.Active.Width!=1920)return 26;
            if(edit.Update(-1,edit.Active).Valid()||edit.Update(-1,alt with{Account="bad /args"}).Valid()||edit.Update(-1,alt with{Apps=4}).Valid())return 27;
            var last=edit.Remove(1).Save(dir);
            if(last.Items.Length!=1||last.Selected!=0)return 28;
            try{last.Remove(0);return 29;}catch(InvalidOperationException){}
            var saved=File.ReadAllText(Profiles.FileName(dir));
            if(saved.Contains("Player_2")||saved.Contains("Password")||saved.Contains("exe"))return 30;
            File.WriteAllText(Profiles.FileName(dir),saved.Replace(",\"ShareClipboard\":false",""));
            if(Profiles.Load(dir).Active.ShareClipboard)return 41;
            File.WriteAllText(Profiles.FileName(dir),"{}");
            try{Profiles.Load(dir);return 31;}catch(InvalidDataException){}
            if(!Shell.AccountOK("Player_2"))return 16;
            foreach(var bad in new[]{"","a\\b","a /savecred","a\"","\n","-","user.","a&b","test\n"})
                if(Shell.AccountOK(bad))return 17;
            if(Shell.ValidLocal(@"\\server\game\RobloxPlayerBeta.exe","RobloxPlayerBeta.exe")||
               Shell.ValidLocal("RevolutionMacro.exe","RevolutionMacro.exe")||
               Shell.ValidLocal(Environment.ProcessPath!,"RevolutionMacro.exe"))return 18;
            if(!SessionActions.Allowed(2,2,1,1,false,0)||!SessionActions.Allowed(2,2,1,1,false,4))return 32;
            if(SessionActions.Allowed(1,1,1,1,false,0)||SessionActions.Allowed(0,0,1,1,false,0)||
               SessionActions.Allowed(3,2,1,1,false,0)||SessionActions.Allowed(2,2,1,1,true,0)||
               SessionActions.Allowed(2,2,1,1,false,-1)||SessionActions.Allowed(2,2,1,2,false,0))return 33;
            if(Shell.SetupWidth(1280,1,true)!=1280||Shell.SetupWidth(1280,2,true)!=1920||
               Shell.SetupWidth(1280,3,true)!=1920||Shell.SetupWidth(1280,3,false)!=1280||
               Shell.SetupWidth(1600,3,true)!=1600||Shell.SetupWidth(1920,3,false)!=1920)return 142;
            if(!headless)foreach(int width in Options.Sizes)
            foreach(bool sharing in new[]{false,true}){
                using var v=new Viewer(new Options(width,width!=1600),true,shareClipboard:sharing,macroMode:sharing,silent:width!=1600);
                if(v.ShareClipboard!=sharing)return 42;
                v.ShowDialog();
                if(v.Failed)return 19;
                if(!v.ScaleRequested)return 141;
                if(v.EffectsReduced!=sharing)return 158;
                if(v.AudioDisabled!=(width!=1600))return 159;
            }
            var app=new System.Windows.Application();
            File.Delete(Profiles.FileName(dir));
            File.Delete(file);
            var shell=new Shell(testFolder:dir){
                ShowInTaskbar=false,ShowActivated=false,Left=-9000,Top=-9000,
                WindowStartupLocation=System.Windows.WindowStartupLocation.Manual
            };
            int perf=PerformanceChecks.Run();
            if(perf!=0)return perf;
            int health=StressChecks.Health();
            if(health!=0)return health;
            if(!shell.Smoke())return 21;
            int release=ReleaseChecks.Run(dir);
            if(release!=0)return release;
            int extra=Quality.Run(dir);
            if(extra!=0)return extra;
            if(!UsageSample.SelfTest())return 211;
            if(Viewer.KeepFrames(0)||Viewer.KeepFrames(1)||!Viewer.KeepFrames(2)||
                !Viewer.KeepFrames(3)||!Viewer.KeepFrames(null))return 210;
            if(!Shell.ParkOverview(0,true,false)||Shell.ParkOverview(3,true,false)||
                Shell.ParkOverview(0,false,false)||Shell.ParkOverview(0,true,true))return 209;
            if(!shell.CheckUpdateLaunches(dir))return 154;
            if(!shell.CheckFlow(dir))return 61;
            if(!headless&&!shell.CheckWindows())return 39;
            shell.Close();
            app.Shutdown();
            return 0;
        }catch{return 20;}
        finally{File.Delete(WindowPreferences.PathFor(dir));File.Delete(Profiles.FileName(dir));File.Delete(file);Directory.Delete(dir);}
    }
}

public partial class Shell {
    internal bool CheckWindows(){
        if(production||remote)return true;
        // Exercise both paths off screen. Never register an icon or talk to a running viewer.
        ShowInTaskbar=false;ShowActivated=false;hinted=true;
        WindowStartupLocation=System.Windows.WindowStartupLocation.Manual;
        Left=-9000;Top=-9000;
        tray=new System.Windows.Forms.NotifyIcon();
        trayList=new System.Windows.Forms.ContextMenuStrip();
        windowOptions=new(true);
        void Drain()=>Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        try{
            Show();Drain();
            string dir=dataFolder;
            var original=model;
            model=Profiles.Default(new()).Save(dir);
            try{
                var before=model;
                var external=model.Update(model.Selected,Current with{ShareClipboard=true}).Save(dir);
                Restore();
                if(!Current.ShareClipboard||VerifyConnectionProfile()||!Message.Text.Contains("Clipboard on"))return false;
                if(!VerifyConnectionProfile())return false;
                // A hand edit can preserve the revision. Compare actual content as well.
                var modified=external.Update(external.Selected,external.Active with{Width=1920});
                File.WriteAllText(Profiles.FileName(dir),System.Text.Json.JsonSerializer.Serialize(modified));
                if(VerifyConnectionProfile()||Current.Width!=1920||!VerifyConnectionProfile())return false;
                File.WriteAllText(Profiles.FileName(dir),"{");
                if(VerifyConnectionProfile())return false;
                File.WriteAllText(Profiles.FileName(dir),System.Text.Json.JsonSerializer.Serialize(before));
                if(VerifyConnectionProfile()||Current.ShareClipboard||!VerifyConnectionProfile())return false;
            }finally{
                File.Delete(Profiles.FileName(dir));model=original;reviewRequired=false;Go(0);
            }
            Drain();
            if(pulse.IsEnabled!=IsActive)return false;
            using(var parked=new Viewer(new Options(),true){Online=true,Parked=true}){
                viewer=parked;
                UpdateSampling();
                if(!IsActive&&pulse.IsEnabled)return false;
                windowOptions=new(true,false);UpdateSampling();
                if(!pulse.IsEnabled)return false;
                windowOptions=new(true,false);viewer=null;UpdateSampling();
                if(!pulse.IsEnabled)return false;
            }
            for(int cycle=0;cycle<5;cycle++){
                windowOptions=new(true,false);
                System.Windows.SystemCommands.MinimizeWindow(this);Drain();
                if(IsVisible||pulse.IsEnabled||stats.Samples.Count!=0)return false;
                Restore();Drain();
                if(!IsVisible||!pulse.IsEnabled)return false;
                Go(3);
                if(pulse.IsEnabled)return false;
                Go(0);
                windowOptions=new(false,false);
                System.Windows.SystemCommands.MinimizeWindow(this);Drain();
                if(WindowState!=System.Windows.WindowState.Minimized||!IsVisible||pulse.IsEnabled)return false;
                Restore();Drain();
                if(!IsVisible||!pulse.IsEnabled||WindowState==System.Windows.WindowState.Minimized)return false;
            }
            Go(4);Drain();
            if(watchTimer.IsEnabled)return false;
            Go(0);Drain();
            PopulateTray();
            if(trayList.Items.Count<6)return false;
            Close();Drain();
            return !IsVisible&&!pulse.IsEnabled;
        }finally{DisposeTray();}
    }
}
