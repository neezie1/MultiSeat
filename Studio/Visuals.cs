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
    Pen gridPen=new(Chart("ECEDEF"),1);
    LinearGradientBrush fill=new(ColorOf("498AFE"),ColorOf("E5F2FF"),90);
    LinearGradientBrush highlight=new(ColorOf("1746F6"),ColorOf("91CFFF"),90);
    Brush stripes=MakeStripes();
    internal void Recolor(){
        gridPen=new(Chart("ECEDEF"),1);
        fill=new(ColorOf(AppPalette.Hex("498AFE")),ColorOf(AppPalette.Hex("E5F2FF")),90);
        highlight=new(ColorOf(AppPalette.Hex("1746F6")),ColorOf(AppPalette.Hex("91CFFF")),90);
        stripes=MakeStripes();
        axes=null;bars=null;Array.Clear(captions);InvalidateVisual();
    }
    static Brush MakeStripes(){
        var path=new StreamGeometry();
        using(var c=path.Open()){
            for(int n=0;n<=12;n+=6){
                c.BeginFigure(new Point(-1,n+1),false,false);
                c.LineTo(new Point(7,n-7),true,false);
            }
        }
        var tile=new Rect(0,0,6,6);
        var brush=new DrawingBrush(new GeometryDrawing(null,new Pen(Chart("ADFFFFFF"),1.4),path)){
            ViewportUnits=BrushMappingMode.Absolute,ViewboxUnits=BrushMappingMode.Absolute,
            Viewport=tile,Viewbox=tile,TileMode=TileMode.Tile
        };
        brush.Freeze();return brush;
    }
    internal int Span=60;
    internal bool Paused;
    internal int Selected=-1;
    readonly Rect[] bounds=new Rect[20];
    readonly double[] values=new double[20];
    readonly DrawingGroup?[] captions=new DrawingGroup?[20];
    DrawingGroup? bars,axes;
    (double Width,double Height,double Dpi,int Count) layout;
    internal int BarsBuilt {get;private set;}
    internal int AxesBuilt {get;private set;}
    protected override void OnRender(DrawingContext d)=>DrawPlot(d);
    internal void DrawPlot(DrawingContext d){
        double w=ActualWidth,h=ActualHeight-26;
        if(w<96||h<42)return;
        int n=Math.Min(Span,data.Samples.Count);
        var key=(w,h,VisualTreeHelper.GetDpi(this).PixelsPerDip,n);
        if(axes==null||layout!=key){
            layout=key;bars=null;axes=new DrawingGroup();AxesBuilt++;
            Array.Clear(captions);
            using(var axis=axes.Open()){
                for(int j=0;j<5;j++){
                    double y=8+(h-8)*j/4;
                    axis.DrawLine(gridPen,new Point(39,y),new Point(w,y));
                    Text(axis,(100-j*25).ToString()+"%",0,y-8,"646A76");
                }
                if(n>0){
                    Text(axis,$"{n} s ago",39,h+7,"696E77");
                    Text(axis,"Now",w-26,h+7,"696E77");
                }
            }
            axes.Freeze();
        }
        d.DrawDrawing(axes);
        if(n==0){Text(d,Paused?"Sampling paused":"Reading CPU…",50,h/2,"646A76",13);return;}
        int buckets=Math.Min(n,20);
        double step=(w-39)/buckets;
        bool changed=bars==null;
        for(int j=0;j<buckets;j++){
            int from=n*j/buckets,to=n*(j+1)/buckets;
            double v=0;
            for(int k=from;k<to;k++)v+=data.Samples[data.Samples.Count-n+k];
            v/=to-from;
            if(bars!=null&&v==values[j])continue;
            values[j]=v;captions[j]=null;changed=true;
            double y=h-Math.Max(2,(h-8)*v/100);
            bounds[j]=new Rect(39+j*step,y,step-2,h-y);
        }
        if(changed){
            bars=new DrawingGroup();BarsBuilt++;
            using(var series=bars.Open()){
                for(int j=0;j<buckets;j++){
                    series.DrawRoundedRectangle(fill,null,bounds[j],3,3);
                    series.DrawRoundedRectangle(stripes,null,bounds[j],3,3);
                }
            }
            bars.Freeze();
        }
        d.DrawDrawing(bars!);
        int active=Selected<0?buckets-1:Math.Clamp(Selected,0,buckets-1);
        var r=bounds[active];
        d.DrawRoundedRectangle(highlight,null,r,3,3);
        if(Selected<0)return;
        if(captions[active]==null){
            var bubble=new DrawingGroup();
            using(var layer=bubble.Open()){
                double tx=Math.Clamp(r.Left+step/2-26,39,w-55),ty=Math.Max(0,r.Top-33);
                layer.DrawRoundedRectangle(Chart("203151"),null,new Rect(tx,ty,54,23),7,7);
                Text(layer,$"{values[active]:0.0}%",tx+7,ty+3,"FFFFFF",12);
            }
            bubble.Freeze();captions[active]=bubble;
        }
        d.DrawDrawing(captions[active]!);
    }
}
sealed class MemoryMeter:Graphic {
    internal double Fraction;
    protected override void OnRender(DrawingContext d){
        double step=ActualWidth/100;
        if(step<1)return;
        var filled=Chart(Fraction>=.9?"B05416":"11805A");
        var empty=Chart("E7EBEC");
        for(int i=0;i<100;i++){
            var bounds=new Rect(step*i,0,step*.67,ActualHeight);
            d.DrawRoundedRectangle(i<Math.Round(100*Fraction)?filled:empty,null,bounds,1,1);
        }
    }
}
