#if UI_PREVIEW
using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;

namespace Studio;
public partial class Shell {
    // Development-only microbenchmark. No viewer, network requests, or profile writes.
    internal static int Benchmark(){
        var folder=Directory.CreateTempSubdirectory("MultiSeatBench-").FullName;
        try{
            var app=new Application();
            var shell=new Shell(testFolder:folder);
            shell.RunBench();
            shell.Close();
            app.Shutdown();
            return 0;
        }catch(Exception e){System.Diagnostics.Debug.WriteLine(e);return 96;}finally{Directory.Delete(folder);}
    }
    void RunBench(){
        using var log=new StreamWriter(new FileStream("measurements.tsv",FileMode.CreateNew,FileAccess.Write));
        log.AutoFlush=true;
        log.WriteLine("task\tmedian_us\tp95_us\tbytes_per_op");
        void Measure(string name,int count,int repetitions,Action action){
            var t=new double[count];long bytes=0;
            for(int i=0;i<3;i++)action();
            for(int i=0;i<count;i++){
                long b=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                for(int j=0;j<repetitions;j++)action();
                t[i]=Stopwatch.GetElapsedTime(start).TotalMicroseconds/repetitions;
                bytes+=GC.GetAllocatedBytesForCurrentThread()-b;
            }
            Array.Sort(t);
            log.WriteLine(FormattableString.Invariant($"{name}\t{t[count/2]:F2}\t{t[(int)(count*.95)]:F2}\t{bytes/count/repetitions}"));
        }
        Measure("session_info",45,1,()=>{_ =Program.Child;_ =Program.Enabled;_ =Program.ClientAvailable;_ =Program.Busy();});
        if(AppPresence.Snapshot(Program.Session)!=ReadAppsLegacy(Program.Session))throw new InvalidOperationException("App state mismatch");
        Measure("process_scan",41,1,()=>_ = AppPresence.Snapshot(Program.Session));
        Measure("process_pair",41,1,()=>_ = ReadApps(Program.Session));
        Measure("find_both",31,1,()=>{_ =FindApp(0);_ =FindApp(1);});
        var size=new Size(1110,774);
        Go(0);this.Measure(size);Arrange(new Rect(size));UpdateLayout();
        plot.Measure(new Size(570,165));plot.Arrange(new Rect(0,0,570,165));
        stats.Reset();
        for(int j=0;j<60;j++)stats.Samples.Add(25+(j*37)%75);
        stats.Capacity=16;stats.Used=12;
        Measure("chart_values",51,10,RefreshCharts);
        var draw=typeof(Plot).GetMethod("OnRender",BindingFlags.Instance|BindingFlags.NonPublic)!.CreateDelegate<Action<DrawingContext>>(plot);
        var graphic=new DrawingVisual();
        int bar=0;
        if(plot.ActualWidth<100||plot.ActualHeight<50)throw new InvalidOperationException("Invalid layout");
        Measure("chart_hover",61,4,()=>{
            plot.Selected=bar++%20;
            using var dc=graphic.RenderOpen();
            draw(dc);
        });
        Measure("chart_change",61,4,()=>{
            stats.Samples.RemoveAt(0);stats.Samples.Add(25+(bar++*31)%75);
            RefreshCharts();
            using var dc=graphic.RenderOpen();
            draw(dc);
        });
        Measure("dashboard_state",51,1,Refresh);
    }
}
#endif




