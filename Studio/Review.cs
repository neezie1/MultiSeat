#if UI_PREVIEW
using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.IO;
namespace Studio;
public partial class Shell {
    internal async void Previews(){
        static System.Windows.Controls.Button FindButton(DependencyObject root,string text){
            System.Windows.Controls.Button? Walk(DependencyObject node){
                if(node is System.Windows.Controls.Button button&&button.Content as string==text)return button;
                foreach(var item in LogicalTreeHelper.GetChildren(node))
                    if(item is DependencyObject child&&Walk(child) is {} result)return result;
                return null;
            }
            return Walk(root)??throw new InvalidOperationException();
        }
        Directory.CreateDirectory("runs");
        Directory.CreateDirectory(dataFolder);
        testApps=dataFolder;
        model=Profiles.Default(new()).Update(-1,new SeatProfile("Pine Tree","",2,1600,true,3));
        using(var probe=new Viewer(new Options(),true)){
            probe.ShowDialog();
            File.WriteAllText("runs/v19-monitor.txt",$"Windows event registrations {probe.WatchSuccess}/{probe.WatchChecks}, failed probe {probe.Failed}");
            if(probe.Failed)throw new InvalidOperationException();
        }
        if(Program.Child>0){
            try{
                using var counter=new FrameCounter(Program.Child);
                var rate=await System.Threading.Tasks.Task.Run(()=>counter.Read(default));
                File.WriteAllText("runs/v19-fps.txt",$"Display frames per second {rate:F2}");
            }catch(Exception e){File.WriteAllText("runs/v17-fps.txt",e.ToString());}
        }
        windowOptions=new(true,false);
        pulse.Stop();
        for(int i=0;i<12;i++){await Task.Delay(300);stats.Sample();}
        void SyncPreviewMenu(){
            var item=(System.Windows.Controls.ListBoxItem)Menu.Items[2];
            item.Content=names[2];item.Tag=new Glyph(remote?"app-window":"sliders-horizontal");
        }
        for(int i=0;i<35;i++){
            if(i==12||i==19)SetAppearance(true);
            if(i==17)SetAppearance(false);
            if(i==0){
                Go(0);
                stats.Reset();
                for(int j=0;j<60;j++)stats.Samples.Add(24+(j*37)%58);
            }
            else if(i==7){
                tray=new System.Windows.Forms.NotifyIcon();
                viewer=new Viewer(new Options(),true,shareClipboard:true){Online=true,Parked=true};
                opening=true;
            }
            if(i==5){Width=842;Height=708;}
            if(i==8){Width=1110;Height=774;}
            if(i==0){RefreshCharts();}else if(i>=8&&i<=10){
                Go(2);
                showStep?.Invoke(i-8);
                if(i==8)File.WriteAllText("runs/v19-local.txt",LocalAccount.Check(Current.Account,out var issue)==null?issue:"Verified standard local account");
            }else if(i==11){remote=true;names[2]="Launch apps";SyncPreviewMenu();Go(2);}
            else if(i==12){remote=true;launchMask=3;Go(2);}
            else if(i==13){remote=false;names[2]="Set up";SyncPreviewMenu();launchMask=0;model=Profiles.Default(new());Go(2);}
            else if(i==14){Width=815;Height=610;Go(2);showStep?.Invoke(1);}
            else if(i==15){Width=815;Height=635;Go(4);}
            else if(i==16){Go(1);}
            else if(i==17){Width=1110;Height=774;Go(4);}
            else if(i==18){Go(3);}
            else if(i==19){Go(0);stats.Reset();for(int j=0;j<60;j++)stats.Samples.Add(16+(j*31)%57);RefreshCharts();}
            else if(i==20){Editor(0);}
            else if(i==21){Width=815;Height=610;Go(2);}
            else if(i==22){Go(3);}
            else if(i==23){Go(4);}
            else if(i==24){
                remote=true;names[2]="Launch apps";SyncPreviewMenu();
                var rb=Path.Combine(dataFolder,"Roblox","Versions");
                var rev=Path.Combine(dataFolder,"Programs","RevolutionMacro");
                Directory.CreateDirectory(rb);Directory.CreateDirectory(rev);
                foreach(var path in new[]{Path.Combine(rb,files[0]),Path.Combine(rev,files[1])}){
                    using var stub=new FileStream(path,FileMode.OpenOrCreate,FileAccess.Write);
                }
                launchMask=3;Go(2);
            }
            else if(i==33||i==34){
                SetAppearance(i==33);Width=i==33?815:1110;Height=i==33?690:774;
                Go(3);settingsPage=0;Go(3);
                sampleCleanup=["Spotify","Discord","Steam","Firefox","Chrome","Microsoft Edge"];
                var pick=FindButton(Panel,"Choose apps");
                pick.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            }
            else if(i==32){
                Width=815;Height=610;Go(4);
                var tabs=(System.Windows.Controls.WrapPanel)Panel.Children[0];
                ((System.Windows.Controls.RadioButton)tabs.Children[2]).IsChecked=true;
            }
            else if(i>=30){
                // Public screenshots must not expose the build machine's user or live readings.
                SetAppearance(i==30);
                model=Profiles.Default(new()).Update(-1,new SeatProfile("Pine Tree","Player",2,1920,true,3,true));
                Go(0);
                stats.Reset();
                var noise=new Random(337);
                for(int j=0;j<60;j++)stats.Samples.Add(46+Math.Sin(j*.33)*11+Math.Sin(j*.14)*8+noise.Next(-9,10));
                stats.Capacity=16;stats.Used=10.3;RefreshCharts();
                sessionInfo.Text="1920 × 1080";sessionDetail.Text="18m 42s";
            }
            else if(i>=25){
                remote=false;names[2]="Set up";SyncPreviewMenu();
                if(i==25){Width=815;Height=540;ShowUpdates();}
                if(i==26){Width=1110;Height=774;settingsPage=1;Go(3);}
                if(i==27){settingsPage=2;Go(3);}
                if(i==28){settingsPage=3;Go(3);}
                if(i==29){
                    foreach(var label in new[]{"Pine Tree","Blue Flower","Mountain Top","Coconut"})
                        model=model.Update(-1,Current with{Name=label,Color=model.Items.Length%6});
                    Go(1);
                }
            }
            else if(i==2||i==6)Editor(0);
            else Go(i switch {1=>1,3=>2,4=>3,_=>0});
            await Task.Delay(160);
            if(i>=30){SetApp(0,true);SetApp(1,true);}
            var element=(FrameworkElement)Content;
            element.UpdateLayout();
            var image=new RenderTargetBitmap((int)element.ActualWidth,(int)element.ActualHeight,96,96,PixelFormats.Pbgra32);
            image.Render(element);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
            using var output=File.Create($"runs/v19-screen{i}.png");encoder.Save(output);
        }
        viewer?.Dispose();viewer=null;opening=false;DisposeTray();Close();
    }
}
#endif
