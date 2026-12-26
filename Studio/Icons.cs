// Adapted from lucide-static 1.96.0. See Lucide-LICENSE.txt for ISC and MIT notices.
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Studio;

// Only the geometry is shared. The stroke inherits the nearest control foreground.
sealed class Glyph:Control {
    readonly string name;
    internal Glyph(string name,double size=18){
        this.name=name;Width=Height=size;Focusable=false;IsTabStop=false;IsHitTestVisible=false;
        VerticalAlignment=VerticalAlignment.Center;HorizontalAlignment=HorizontalAlignment.Center;
    }
    protected override void OnRender(DrawingContext context){
        double factor=ActualWidth/24;
        var pen=new Pen(Foreground,1.9){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        context.PushTransform(new ScaleTransform(factor,factor));
        foreach(var path in paths[name])context.DrawGeometry(null,pen,path);
        context.Pop();
    }
    static Glyph(){foreach(var set in paths.Values)foreach(var path in set)path.Freeze();}
    static readonly Dictionary<string,Geometry[]> paths=new(){
        ["layout-dashboard"]=[
            new RectangleGeometry(new Rect(3,3,7,9),1,1),
            new RectangleGeometry(new Rect(14,3,7,5),1,1),
            new RectangleGeometry(new Rect(14,12,7,9),1,1),
            new RectangleGeometry(new Rect(3,16,7,5),1,1),
        ],
        ["users-round"]=[
            Geometry.Parse("M18 21a8 8 0 0 0-16 0"),
            new EllipseGeometry(new Point(10,8),5,5),
            Geometry.Parse("M22 20c0-3.37-2-6.5-4-8a5 5 0 0 0-.45-8.3"),
        ],
        ["sliders-horizontal"]=[
            Geometry.Parse("M10 5H3"),
            Geometry.Parse("M12 19H3"),
            Geometry.Parse("M14 3v4"),
            Geometry.Parse("M16 17v4"),
            Geometry.Parse("M21 12h-9"),
            Geometry.Parse("M21 19h-5"),
            Geometry.Parse("M21 5h-7"),
            Geometry.Parse("M8 10v4"),
            Geometry.Parse("M8 12H3"),
        ],
        ["settings"]=[
            Geometry.Parse("M9.671 4.136a2.34 2.34 0 0 1 4.659 0 2.34 2.34 0 0 0 3.319 1.915 2.34 2.34 0 0 1 2.33 4.033 2.34 2.34 0 0 0 0 3.831 2.34 2.34 0 0 1-2.33 4.033 2.34 2.34 0 0 0-3.319 1.915 2.34 2.34 0 0 1-4.659 0 2.34 2.34 0 0 0-3.32-1.915 2.34 2.34 0 0 1-2.33-4.033 2.34 2.34 0 0 0 0-3.831A2.34 2.34 0 0 1 6.35 6.051a2.34 2.34 0 0 0 3.319-1.915"),
            new EllipseGeometry(new Point(12,12),3,3),
        ],
        ["circle-help"]=[
            new EllipseGeometry(new Point(12,12),10,10),
            Geometry.Parse("M9 9.5a3 2.5 0 0 1 6 0c0 2-2 2-3 3.5"),
            Geometry.Parse("M12 17h.01"),
        ],
        ["moon"]=[
            Geometry.Parse("M20.985 12.486a9 9 0 1 1-9.473-9.472c.405-.022.617.46.402.803a6 6 0 0 0 8.268 8.268c.344-.215.825-.004.803.401"),
        ],
        ["sun"]=[
            new EllipseGeometry(new Point(12,12),4,4),
            Geometry.Parse("M12 2v2"),
            Geometry.Parse("M12 20v2"),
            Geometry.Parse("m4.93 4.93 1.41 1.41"),
            Geometry.Parse("m17.66 17.66 1.41 1.41"),
            Geometry.Parse("M2 12h2"),
            Geometry.Parse("M20 12h2"),
            Geometry.Parse("m6.34 17.66-1.41 1.41"),
            Geometry.Parse("m19.07 4.93-1.41 1.41"),
        ],
        ["power"]=[
            Geometry.Parse("M12 2v10"),
            Geometry.Parse("M18.4 6.6a9 9 0 1 1-12.77.04"),
        ],
        ["panels-top-left"]=[
            new RectangleGeometry(new Rect(3,3,18,18),2,2),
            Geometry.Parse("M3 9h18"),
            Geometry.Parse("M9 21V9"),
        ],
        ["activity"]=[
            Geometry.Parse("M22 12h-2.48a2 2 0 0 0-1.93 1.46l-2.35 8.36a.25.25 0 0 1-.48 0L9.24 2.18a.25.25 0 0 0-.48 0l-2.35 8.36A2 2 0 0 1 4.49 12H2"),
        ],
        ["cpu"]=[
            Geometry.Parse("M12 20v2"),
            Geometry.Parse("M12 2v2"),
            Geometry.Parse("M17 20v2"),
            Geometry.Parse("M17 2v2"),
            Geometry.Parse("M2 12h2"),
            Geometry.Parse("M2 17h2"),
            Geometry.Parse("M2 7h2"),
            Geometry.Parse("M20 12h2"),
            Geometry.Parse("M20 17h2"),
            Geometry.Parse("M20 7h2"),
            Geometry.Parse("M7 20v2"),
            Geometry.Parse("M7 2v2"),
            new RectangleGeometry(new Rect(4,4,16,16),2,2),
            new RectangleGeometry(new Rect(8,8,8,8),1,1),
        ],
        ["memory-stick"]=[
            Geometry.Parse("M12 12v-2"),
            Geometry.Parse("M12 18v-2"),
            Geometry.Parse("M16 12v-2"),
            Geometry.Parse("M16 18v-2"),
            Geometry.Parse("M2 11h1.5"),
            Geometry.Parse("M20 18v-2"),
            Geometry.Parse("M20.5 11H22"),
            Geometry.Parse("M4 18v-2"),
            Geometry.Parse("M8 12v-2"),
            Geometry.Parse("M8 18v-2"),
            new RectangleGeometry(new Rect(2,6,20,10),2,2),
        ],
        ["gamepad-2"]=[
            Geometry.Parse("M6 11L10 11"),
            Geometry.Parse("M8 9L8 13"),
            Geometry.Parse("M15 12L15.01 12"),
            Geometry.Parse("M18 10L18.01 10"),
            Geometry.Parse("M17.32 5H6.68a4 4 0 0 0-3.978 3.59l-.017.152C2.604 9.416 2 14.456 2 16a3 3 0 0 0 3 3c1 0 1.5-.5 2-1l1.414-1.414A2 2 0 0 1 9.828 16h4.344a2 2 0 0 1 1.414.586L17 18c.5.5 1 1 2 1a3 3 0 0 0 3-3c0-1.545-.604-6.584-.685-7.258q-.01-.075-.017-.151A4 4 0 0 0 17.32 5"),
        ],
        ["wrench"]=[
            Geometry.Parse("M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.106-3.105c.32-.322.863-.22.983.218a6 6 0 0 1-8.259 7.057l-7.91 7.91a1 1 0 0 1-2.999-3l7.91-7.91a6 6 0 0 1 7.057-8.259c.438.12.54.662.219.984z"),
        ],
        ["user-round"]=[
            new EllipseGeometry(new Point(12,8),5,5),
            Geometry.Parse("M20 21a8 8 0 0 0-16 0"),
        ],
        ["app-window"]=[
            new RectangleGeometry(new Rect(2,4,20,16),2,2),
            Geometry.Parse("M14 4v4"),
            Geometry.Parse("M18 4v4"),
            Geometry.Parse("M2 8h20"),
        ],
        ["scaling"]=[
            Geometry.Parse("M12 3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-7"),
            Geometry.Parse("M14 15H9v-5"),
            Geometry.Parse("M16 3h5v5"),
            Geometry.Parse("M21 3 9 15"),
        ],
        ["clipboard"]=[
            new RectangleGeometry(new Rect(8,2,8,4),1,1),
            Geometry.Parse("M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2"),
        ],
        ["pen-line"]=[
            Geometry.Parse("M13 21h8"),
            Geometry.Parse("M21.174 6.812a1 1 0 0 0-3.986-3.987L3.842 16.174a2 2 0 0 0-.5.83l-1.321 4.352a.5.5 0 0 0 .623.622l4.353-1.32a2 2 0 0 0 .83-.497z"),
        ],
        ["plus"]=[
            Geometry.Parse("M5 12h14"),
            Geometry.Parse("M12 5v14"),
        ],
        ["chevron-down"]=[
            Geometry.Parse("m6 9 6 6 6-6"),
        ],
        ["ellipsis"]=[
            new EllipseGeometry(new Point(12,12),1,1),
            new EllipseGeometry(new Point(19,12),1,1),
            new EllipseGeometry(new Point(5,12),1,1),
        ],
        ["panel-left"]=[
            new RectangleGeometry(new Rect(3,3,18,18),2,2),
            Geometry.Parse("M9 3v18"),
        ],
        ["panel-left-close"]=[
            new RectangleGeometry(new Rect(3,3,18,18),2,2),
            Geometry.Parse("M9 3v18"),
            Geometry.Parse("m16 15-3-3 3-3"),
        ],
        ["arrow-up-right"]=[
            Geometry.Parse("M7 7h10v10"),
            Geometry.Parse("M7 17 17 7"),
        ],
        ["panel-left-open"]=[
            new RectangleGeometry(new Rect(3,3,18,18),2,2),
            Geometry.Parse("M9 3v18"),
            Geometry.Parse("m14 9 3 3-3 3"),
        ],
        ["circle-check"]=[
            new EllipseGeometry(new Point(12,12),10,10),
            Geometry.Parse("m16 9-5.5 5.5L8 12"),
        ],
        ["check"]=[
            Geometry.Parse("M20 6 9 17l-5-5"),
        ],
        ["refresh-cw"]=[
            Geometry.Parse("M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8"),
            Geometry.Parse("M21 3v5h-5"),
            Geometry.Parse("M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16"),
            Geometry.Parse("M8 16H3v5"),
        ],
        ["arrow-right"]=[
            Geometry.Parse("M5 12h14"),
            Geometry.Parse("m12 5 7 7-7 7"),
        ],
        ["download"]=[
            Geometry.Parse("M12 15V3"),
            Geometry.Parse("M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"),
            Geometry.Parse("m7 10 5 5 5-5"),
        ],
        ["trash-2"]=[
            Geometry.Parse("M10 11v6"),
            Geometry.Parse("M14 11v6"),
            Geometry.Parse("M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6"),
            Geometry.Parse("M3 6h18"),
            Geometry.Parse("M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2"),
        ],
        ["lock-keyhole"]=[
            new EllipseGeometry(new Point(12,16),1,1),
            new RectangleGeometry(new Rect(3,10,18,12),2,2),
            Geometry.Parse("M7 10V7a5 5 0 0 1 10 0v3"),
        ],
        ["monitor"]=[
            new RectangleGeometry(new Rect(2,3,20,14),2,2),
            Geometry.Parse("M8 21L16 21"),
            Geometry.Parse("M12 17L12 21"),
        ],
        ["play"]=[
            Geometry.Parse("M5 5a2 2 0 0 1 3.008-1.728l11.997 6.998a2 2 0 0 1 .003 3.458l-12 7A2 2 0 0 1 5 19z"),
        ],
        ["search"]=[
            Geometry.Parse("m21 21-4.34-4.34"),
            new EllipseGeometry(new Point(11,11),8,8),
        ],
        ["copy"]=[
            new RectangleGeometry(new Rect(8,8,14,14),2,2),
            Geometry.Parse("M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2"),
        ],
        ["folder-open"]=[
            Geometry.Parse("m6 14 1.5-2.9A2 2 0 0 1 9.24 10H20a2 2 0 0 1 1.94 2.5l-1.54 6a2 2 0 0 1-1.95 1.5H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h3.9a2 2 0 0 1 1.69.9l.81 1.2a2 2 0 0 0 1.67.9H18a2 2 0 0 1 2 2v2"),
        ],
        ["inbox"]=[
            Geometry.Parse("M22 12 16 12 14 15 10 15 8 12 2 12"),
            Geometry.Parse("M5.45 5.11 2 12v6a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-6l-3.45-6.89A2 2 0 0 0 16.76 4H7.24a2 2 0 0 0-1.79 1.11"),
        ],
    };
}