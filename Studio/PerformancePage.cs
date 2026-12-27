using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Studio;

public partial class Shell {
    CancellationTokenSource? measurement;
    UsageSample? openSample,hiddenSample;
    WeakReference<Viewer>? measuredViewer;
    void CancelMeasurement(){
        var old=measurement;
        measurement=null;
        old?.Cancel();
    }
    bool openPerformance;
    void ShowPerformance(){
        if(remote||editing||authenticating||installJob!=null||shutdown||quitting)return;
        openPerformance=true;
        try{Go(4);}finally{openPerformance=false;}
    }
    void PerformancePage(){
        if(remote)return;
        if(measuredViewer==null||!measuredViewer.TryGetTarget(out var previous)||previous!=viewer){
            openSample=hiddenSample=null;
            measuredViewer=null;
        }
        var title=Text("Viewer performance",21,"Heading",true);
        var save=Secondary("Save results",()=>{});
        Panel.Children.Add(Pair(title,save));
        var tip=Label("“Compare both” measures 15 seconds open, then 15 seconds hidden. Keep the game doing the same thing. The viewer stays hidden and Desktop 2 stays connected.");
        tip.Margin=new Thickness(0,7,0,14);
        Panel.Children.Add(tip);
        var actions=new WrapPanel();
        var compare=ActionButton("Compare both",()=>{},true);
        var open=Secondary("Measure open",()=>{});
        var tray=Secondary("Measure hidden",()=>{});
        var stop=Secondary("Cancel test",()=>measurement?.Cancel());
        var status=Label("");
        var show=Secondary("Show viewer",()=>{if(viewer is {Online:true,Failed:false})PostViewer(v=>v.Reveal());else status.Text="Connect Desktop 2 to begin.";});
        foreach(var button in new[]{compare,open,tray,show,stop}){
            button.Margin=new Thickness(0,0,9,5);
            actions.Children.Add(button);
        }
        Panel.Children.Add(actions);
        status.Margin=new Thickness(0,5,0,10);
        AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);
        Panel.Children.Add(status);
        var grid=new Grid();
        foreach(double weight in new[]{1.5,1,1})grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(weight,GridUnitType.Star)});
        Panel.Children.Add(grid);
        var notes=Label("CPU is the share of the whole PC. Stream FPS measures display delivery. Memory is private to each process. A dash means no valid reading.");
        notes.Margin=new Thickness(0,12,0,0);Panel.Children.Add(notes);
        var rows=new (string Name,Func<UsageSample,string> Format)[]{
            ("Whole PC CPU",s=>Value(s.Cpu,"%")),("MultiSeat CPU",s=>Value(s.ViewerCpu,"%",2)),
            ("Roblox CPU",s=>Value(s.GameCpu,"%")),("Revolution CPU",s=>Value(s.MacroCpu,"%")),
            ("Stream FPS",s=>Value(s.Frames,"")),("Average free RAM",s=>Value(s.FreeGiB," GiB",2)),
            ("Lowest free RAM",s=>Value(s.LowestFreeGiB," GiB",2)),
            ("MultiSeat memory",s=>Value(s.ViewerMiB," MiB",0)),("Roblox memory",s=>Value(s.GameMiB," MiB",0)),
            ("Revolution memory",s=>Value(s.MacroMiB," MiB",0))
        };
        static string Value(double? n,string unit,int places=1)=>n.HasValue?n.Value.ToString("N"+places,CultureInfo.CurrentCulture)+unit:"—";
        static string Caption(string mode,UsageSample? s)=>s==null?mode:mode+"  "+s.When.ToString("HH:mm:ss");
        string[][] Table()=>new[]{new[]{"Metric",Caption("Open",openSample),Caption("Hidden",hiddenSample)}}
            .Concat(rows.Select(row=>new[]{row.Name,openSample==null?"—":row.Format(openSample),hiddenSample==null?"—":row.Format(hiddenSample)})).ToArray();
        save.Click+=(_,_)=>{
            if(openSample==null&&hiddenSample==null)return;
            var report="MultiSeat "+Release.Current+"   ·   15-second viewer samples"+Environment.NewLine+
                string.Join(Environment.NewLine,Table().Select(row=>string.Join("\t",row)))+
                Environment.NewLine+Summary()+Environment.NewLine+notes.Text;
            SaveLocal("MultiSeat-performance.txt","Text report|*.txt",report);
        };
        void Draw(){
            grid.Children.Clear();grid.RowDefinitions.Clear();
            foreach(var values in Table()){
                int i=grid.RowDefinitions.Count;
                grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                for(int j=0;j<values.Length;j++){
                    var cell=Text(values[j],i==0?13:14,i==2?"2859DD":"Heading",i==0||i==2);
                    cell.TextAlignment=j==0?TextAlignment.Left:TextAlignment.Right;
                    cell.ToolTip=values[j];
                    var box=new Border{Child=cell,Padding=new Thickness(7,7,7,7),BorderBrush=Graphic.Ink("Border"),
                        BorderThickness=new Thickness(0,0,0,1)};
                    if(i==2)box.Background=Graphic.Ink("ECF2FF");
                    Grid.SetRow(box,i);Grid.SetColumn(box,j);grid.Children.Add(box);
                }
            }
        }
        void Busy(bool on){
            save.IsEnabled=!on&&(openSample!=null||hiddenSample!=null);
            show.Visibility=!on&&viewer is {Online:true,Failed:false}?Visibility.Visible:Visibility.Collapsed;
            compare.IsEnabled=open.IsEnabled=tray.IsEnabled=!on;
            stop.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        }
        string Summary(){
            if(openSample?.ViewerCpu is double a&&hiddenSample?.ViewerCpu is double b){
                if(openSample.CompareWarning(hiddenSample) is string warning)return warning;
                double delta=a-b;
                var result=Math.Abs(delta)<0.05?"MultiSeat CPU was similar in both samples.":
                    $"MultiSeat used {Math.Abs(delta):0.00} percentage points {(delta>0?"less":"more")} CPU while hidden.";
                if(openSample.Frames>=8&&hiddenSample.Frames<openSample.Frames*.5)
                    result+=" Display delivery fell by more than half. Check that the macro is still gathering.";
                if(openSample.LowestFreeGiB<1||hiddenSample.LowestFreeGiB<1)
                    result+=" Free RAM dipped below 1 GiB. Review unused apps.";
                return result;
            }
            if(openSample!=null||hiddenSample!=null)return "Sample complete. Measure the other view to compare.";
            return viewer?.Online==true?"Ready to measure.":"Connect Desktop 2 to begin.";
        }
        compare.Click+=(_,_)=>_=Measure(false,true);
        open.Click+=(_,_)=>_=Measure(false);
        tray.Click+=(_,_)=>_=Measure(true);
        Draw();Busy(false);status.Text=Summary();
        async Task Measure(bool hidden,bool both=false){
            if(measurement!=null)return;
            var target=viewer;
            if(!production||target is not {Online:true,Failed:false,TestingFrames:false,Verifying:false}||
                disconnecting||signingOut||quitting||target.SessionId<=0){
                status.Text="Connect Desktop 2 and finish any graphics test first.";return;
            }
            if(measuredViewer==null||!measuredViewer.TryGetTarget(out var last)||last!=target){
                openSample=hiddenSample=null;Draw();
            }
            measuredViewer=new(target);
            int session=target.SessionId;
            using var job=new CancellationTokenSource();
            measurement=job;Busy(true);
            bool Here()=>measurement==job&&!shutdown&&!quitting&&Panel.IsAncestorOf(grid);
            int revision=target.ViewRevision;
            bool Stable()=>revision==target.ViewRevision&&target==viewer&&target.SessionId==session&&target.Online&&!target.Failed&&
                !target.Verifying&&!target.TestingFrames&&target.Parked==hidden&&!target.OutputPaused;
            try{
                int passes=both?2:1;
                for(int i=0;i<passes;i++){
                    job.Token.ThrowIfCancellationRequested();
                    if(!Here())return;
                    bool hide=i==1||hidden;
                    status.Text="Preparing the viewer…";
                    var prepared=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    int expected=revision;
                    target.BeginInvoke(new Action(()=>{
                        try{
                            bool ready=!job.IsCancellationRequested&&target==viewer&&target.ViewRevision==expected&&target.PrepareSample(hide);
                            if(ready)revision=target.ViewRevision;
                            prepared.TrySetResult(ready);
                        }catch(Exception){prepared.TrySetResult(false);}
                    }));
                    if(!await prepared.Task.WaitAsync(TimeSpan.FromSeconds(5),job.Token))throw new OperationCanceledException();
                    hidden=hide;
                    if(!Stable())throw new OperationCanceledException();
                    string caption=(both?(i==0?"1/2  ·  ":"2/2  ·  "):"")+(hide?"Measuring hidden":"Measuring open");
                    status.Text=caption+"…";
                    int pass=i;
                    var progress=new Progress<int>(n=>{if(Here()&&i==pass)status.Text=$"{caption}   ·   {n} / {UsageSample.Duration} s";});
                    var sample=await Task.Run(()=>UsageSample.Measure(session,Stable,progress,job.Token),job.Token);
                    if(!Here())return;
                    if(!Stable()||job.IsCancellationRequested)throw new OperationCanceledException();
                    if(both&&i==0)hiddenSample=null;
                    if(hide)hiddenSample=sample;else openSample=sample;
                    Draw();
                }
                status.Text=Summary();
            }catch(OperationCanceledException){
                if(Here())status.Text=job.IsCancellationRequested?"Test cancelled.":"Viewer or session changed. Try again when ready.";
            }catch(Exception){
                if(Here())status.Text="Couldn’t finish the sample. Check Desktop 2 and try again.";
            }finally{
                job.Cancel(); // Invalidate queued viewer work if preparation timed out.
                if(Here())Busy(false);
                if(measurement==job)measurement=null;
            }
        }
    }
}
