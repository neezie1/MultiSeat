using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Collections.Generic;

namespace Studio;

sealed class Readings {
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory m);
    [StructLayout(LayoutKind.Sequential)]
    struct Memory { public uint size,load; public ulong total,free,page,availablePage,virtualSize,availableVirtual,extended; }
    ulong idle,total;
    public double Used,Capacity;
    public readonly List<double> Samples=new();
    public void Reset(){Samples.Clear();idle=total=0;}
    public void Sample(){
        if(GetSystemTimes(out var i,out var k,out var u)){
            if(total!=0&&k+u>total&&i>=idle){
                Samples.Add(Math.Clamp(100-100.0*(i-idle)/(k+u-total),0,100));
                if(Samples.Count>60)Samples.RemoveAt(0);
            }
            idle=i;total=k+u;
        }
        Memory m=new(){size=(uint)Marshal.SizeOf<Memory>()};
        if(GlobalMemoryStatusEx(ref m)){Capacity=m.total/1073741824.0;Used=(m.total-m.free)/1073741824.0;}
    }
}
abstract class Graphic:FrameworkElement {
    internal static Color ColorOf(string hex)=>(Color)ColorConverter.ConvertFromString("#"+hex);
    // UI colors update in place, preserving form contents and keyboard focus.
    internal static Brush Ink(string key)=>AppPalette.BrushFor(key);
    // Keep chart resources frozen and independent from control brushes.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string,Brush> chart=new();
    protected static Brush Chart(string key)=>chart.GetOrAdd(AppPalette.Hex(key),static hex=>{
        var brush=new SolidColorBrush(ColorOf(hex));brush.Freeze();return brush;
    });
    protected void Text(DrawingContext d,string text,double x,double y,string color,double font=11){
        var ft=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),font,Chart(color),VisualTreeHelper.GetDpi(this).PixelsPerDip);
        d.DrawText(ft,new Point(x,y));
    }
}
sealed class Plot(Readings data):Graphic{
    internal int Span=60;
    internal bool Paused;
    internal int Selected=-1;
    DrawingGroup? line,axes;
    readonly Point[] points=new Point[60];
    readonly double[] values=new double[60];
    readonly DrawingGroup?[] labels=new DrawingGroup?[60];
    (double Width,double Height,double Dpi,int Count) layout;
    internal int BarsBuilt {get;private set;}
    internal int AxesBuilt {get;private set;}
    internal void Recolor(){
        axes=null;line=null;Array.Clear(labels);InvalidateVisual();
    }
    internal int IndexAt(double x){
        int n=Math.Min(Span,data.Samples.Count);
        if(n<1||ActualWidth<100)return -1;
        return Math.Clamp((int)Math.Round((x-40)*(n-1)/(ActualWidth-49)),0,n-1);
    }
    protected override void OnRender(DrawingContext d)=>DrawPlot(d);
    internal void DrawPlot(DrawingContext d){
        double w=ActualWidth,h=ActualHeight-25;
        if(w<110||h<45)return;
        int n=Math.Min(Span,data.Samples.Count),offset=data.Samples.Count-n;
        var key=(w,h,VisualTreeHelper.GetDpi(this).PixelsPerDip,n);
        if(axes==null||layout!=key){
            layout=key;line=null;axes=new DrawingGroup();AxesBuilt++;
            using(var axis=axes.Open()){
                var grid=new Pen(Chart("Border"),1){DashStyle=new DashStyle(new double[]{3,4},0)};
                for(int i=0;i<5;i++){
                    double y=10+(h-10)*i/4;
                    axis.DrawLine(grid,new Point(40,y),new Point(w-9,y));
                    Text(axis,(100-i*25)+"%",0,y-8,"Body",11);
                }
                if(n>0){
                    if(n>1)Text(axis,$"{n-1}s ago",40,h+7,"Body",11);
                    Text(axis,"Now",w-30,h+7,"Body",11);
                }
            }
            axes.Freeze();
        }
        d.DrawDrawing(axes);
        if(n==0){Text(d,Paused?"Sampling paused":"Measuring CPU…",52,h/2,"Body",13);return;}
        bool changed=line==null;
        for(int i=0;i<n;i++){
            double v=data.Samples[offset+i];
            if(!changed&&values[i]==v)continue;
            changed=true;values[i]=v;
            points[i]=new Point(n==1?w-9:40+i*(w-49)/(n-1),h-(h-10)*v/100);
        }
        if(changed){
            line=new DrawingGroup();BarsBuilt++;Array.Clear(labels);
            using(var draw=line.Open()){
                var trace=new StreamGeometry();
                var area=new StreamGeometry();
                using(var path=trace.Open())
                using(var shade=area.Open()){
                    path.BeginFigure(points[0],false,false);
                    shade.BeginFigure(new Point(points[0].X,h),true,true);
                    shade.LineTo(points[0],true,false);
                    for(int i=1;i<n;i++){
                        path.LineTo(points[i],true,false);shade.LineTo(points[i],true,false);
                    }
                    shade.LineTo(new Point(w-9,h),true,false);
                }
                var color=ColorOf(AppPalette.Hex("Chart"));
                var wash=color;wash.A=49;color.A=2;
                draw.DrawGeometry(new LinearGradientBrush(wash,color,90),null,area);
                draw.DrawGeometry(null,new Pen(Chart("Chart"),2.1){LineJoin=PenLineJoin.Round},trace);
                draw.DrawEllipse(Chart("Chart"),new Pen(Chart("Surface"),2),points[n-1],4.5,4.5);
            }
            line.Freeze();
        }
        d.DrawDrawing(line!);
        if(Selected<0)return;
        int active=Math.Clamp(Selected,0,n-1);
        if(labels[active]==null){
            var marker=new DrawingGroup();
            using(var layer=marker.Open()){
                var point=points[active];
                layer.DrawLine(new Pen(Chart("FieldLine"),1),new Point(point.X,8),new Point(point.X,h));
                layer.DrawEllipse(Chart("Chart"),new Pen(Chart("Surface"),2),point,5,5);
                double x=Math.Clamp(point.X-55,36,w-106),y=point.Y<40?point.Y+10:point.Y-35;
                layer.DrawRoundedRectangle(Chart("203151"),null,new Rect(x,y,105,25),6,6);
                string age=active==n-1?"Now":$"-{n-1-active}s";
                Text(layer,$"{age}   {values[active]:0.0}%",x+9,y+4,"FFFFFF",12);
            }
            marker.Freeze();labels[active]=marker;
        }
        d.DrawDrawing(labels[active]!);
    }
}
sealed class MemoryMeter:Graphic {
    internal double Fraction;
    protected override void OnRender(DrawingContext d){
        if(ActualWidth<1)return;
        d.DrawRoundedRectangle(Chart("E7EBEC"),null,new Rect(RenderSize),4,4);
        if(Fraction>0)d.DrawRoundedRectangle(Chart(Fraction>=.9?"B05416":"11805A"),null,new Rect(0,0,ActualWidth*Fraction,ActualHeight),4,4);
    }
}
