using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace Studio;

internal static class PerformanceChecks {
    internal static int Run(){
        if(AppPresence.AppBit("robloxplayerbeta.EXE")!=1||AppPresence.AppBit("RevolutionMacro.exe")!=2||
           AppPresence.AppBit("RobloxPlayerBeta.exe.old")!=0||AppPresence.AppBit("FakeRevolutionMacro.exe")!=0)return 100;
        using(var signal=new ManualResetEvent(false)){
            if(!AppPresence.Alive(signal.SafeWaitHandle))return 101;
            signal.Set();
            if(AppPresence.Alive(signal.SafeWaitHandle))return 102;
        }
        using(var monitor=new AppPresence()){
            if(monitor.Read(0)!=null||monitor.Read(-1)!=null)return 103;
            if(monitor.Read(int.MaxValue)!=0)return 104;
            monitor.Dispose();
            if(monitor.Read(Program.Session)!=null)return 105;
        }
        var random=new Random(19);
        for(int i=0;i<10000;i++){
            int w=random.Next(16,8193),h=random.Next(16,4321);
            var r=Viewer.FitBounds(new System.Drawing.Size(w,h));
            if(r.X<0||r.Y<0||r.Width>w||r.Height>h||r.Width<16||r.Height!=r.Width*9/16||
                Math.Abs(w-r.Width-2*r.X)>1||Math.Abs(h-r.Height-2*r.Y)>1)return 106;
        }
        if(!Viewer.FitBounds(System.Drawing.Size.Empty).IsEmpty)return 107;
        var samples=new Readings();
        var plot=new Plot(samples);
        var visual=new DrawingVisual();
        void Draw(int selected){
            plot.Selected=selected;
            using var dc=visual.RenderOpen();
            plot.DrawPlot(dc);
        }
        void Layout(int width){
            plot.Measure(new Size(width,165));plot.Arrange(new Rect(0,0,width,165));
        }
        Layout(570);
        if(plot.IndexAt(40)!=-1)return 153;
        Draw(-1);
        for(int i=0;i<60;i++)samples.Samples.Add(i);
        Draw(-1);
        if(plot.IndexAt(40)!=0||plot.IndexAt(570)!=59)return 153;
        int bars=plot.BarsBuilt,axes=plot.AxesBuilt;
        if(bars<1||axes<1)return 108;
        for(int i=0;i<400;i++)Draw(i%20);
        if(plot.BarsBuilt!=bars||plot.AxesBuilt!=axes)return 109;
        samples.Samples[^1]=100;
        Draw(19);
        if(plot.BarsBuilt!=bars+1||plot.AxesBuilt!=axes)return 110;
        plot.Span=20;
        Draw(5);
        if(plot.BarsBuilt!=bars+2||plot.AxesBuilt!=axes+1)return 111;
        Layout(350);
        if(plot.IndexAt(0)!=0||plot.IndexAt(350)!=19)return 153;
        Draw(100);
        if(plot.BarsBuilt!=bars+3||plot.AxesBuilt!=axes+2)return 112;
        samples.Reset();
        Draw(-1);
        if(plot.AxesBuilt!=axes+3)return 113;
        return 0;
    }
}
