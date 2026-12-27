using System.IO;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Input;
using System.Linq;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Studio;
public partial class Shell{
    readonly Readings stats=new();
    readonly TextBlock cpuHeading=Text("CPU activity",18,"16171A",true);
    readonly MemoryMeter meter=new(){Height=8};
    readonly Plot plot;
    readonly TextBlock[] numbers={Text("",23,"Heading",true),Text("",23,"Heading",true),Text("",23,"Heading",true)};
    readonly TextBlock ram=Text("",14,"Body"),ramPercent=Text("",15,"11805A",true);
    readonly TextBlock connection=Text("",13,"122144",true),sessionInfo=Text("",22,"Heading",true);
    readonly TextBlock sessionDetail=Text("",22,"Heading",true);
    readonly TextBlock displayCaption=Text("",13,"Body"),sessionCaption=Text("",13,"Body");
    readonly TextBlock[] processes={Text("",12),Text("",12)};
    readonly TextBlock[] appsState={Text("",15),Text("",15)};
    readonly Border launchPicker=new();
    Button miniToggle=null!;
    Button connect=null!,more=null!;
    readonly TextBlock hint=Text("",13,"515967");
    readonly Border badge=new(){Padding=new Thickness(8,4,8,4),CornerRadius=new CornerRadius(11)};
    readonly Border[] appPills={new(),new()};
    static TextBlock Text(string s,double size=14,string color="19191C",bool bold=false)=>new(){
        Text=s,FontSize=size,Foreground=Graphic.Ink(color),TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,
        FontFamily=new FontFamily(size>=20?"Segoe UI Variable Display, Segoe UI":"Segoe UI"),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal
    };
    static DockPanel Pair(UIElement left,UIElement right){
        var p=new DockPanel();
        DockPanel.SetDock(right,Dock.Right);p.Children.Add(right);p.Children.Add(left);return p;
    }
    static Border Badge(SeatProfile p,int size=36){
        string[] fg={"244EF2","BA4D06","05775A","9441BA","B12F6E","205C71"};
        string[] bg={"E1EBFF","FFE7CC","D1F4E5","F2E2FF","FFDFED","D9F1FA"};
        var name=System.Globalization.StringInfo.GetNextTextElement(p.Name).ToUpperInvariant();
        var text=Text(name,size*.41,fg[p.Color],true);text.HorizontalAlignment=HorizontalAlignment.Center;
        return new Border{Width=size,Height=size,Background=Graphic.Ink(bg[p.Color]),BorderBrush=Graphic.Ink("33"+fg[p.Color]),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(size),Child=text};
    }
    Button IconButton(string icon,string title,Action action){
        var b=ActionButton(icon,action);
        b.Padding=new Thickness(4);b.MinHeight=34;b.Width=34;b.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        b.FontSize=14;b.Background=Brushes.Transparent;b.BorderBrush=Brushes.Transparent;b.ToolTip=title;
        string? glyph=icon switch{"\uE712"=>"ellipsis","\uE70F"=>"pen-line","\uE74D"=>"trash-2","\uE710"=>"plus",_=>null};
        if(glyph!=null)b.Content=new Glyph(glyph,17);
        AutomationProperties.SetName(b,title);
        return b;
    }
    static Border Card(UIElement content,double padding=20)=>new(){Child=content,CornerRadius=new CornerRadius(11),Padding=new Thickness(padding),Background=Graphic.Ink("Surface"),BorderBrush=Graphic.Ink("Border"),BorderThickness=new Thickness(1)};
    void Place(UIElement child,int column,int row,int span=1,int rows=1){
        Grid.SetColumn(child,column);Grid.SetRow(child,row);Grid.SetColumnSpan(child,span);Grid.SetRowSpan(child,rows);
        ((FrameworkElement)child).Margin=new Thickness(column==0?0:6,row==0?0:6,column+span==2?0:6,row+rows==3?0:6);
        Overview.Children.Add(child);
    }
    void Dashboard(){
        var chart=new DockPanel();
        DockPanel Header(string glyph,TextBlock title){
            var row=new DockPanel();
            row.Children.Add(new Glyph(glyph,18){Foreground=Graphic.Ink("Body"),Margin=new Thickness(0,0,9,0)});
            title.FontSize=16;row.Children.Add(title);return row;
        }
        void Top(DockPanel box,FrameworkElement item){DockPanel.SetDock(item,Dock.Top);box.Children.Add(item);}
        var ranges=new StackPanel{Orientation=Orientation.Horizontal};
        foreach(int seconds in new[]{20,60}){
            var choice=new RadioButton{Content=seconds+" s",Style=(Style)FindResource("WindowOption"),
                GroupName="CpuRange",IsChecked=plot.Span==seconds,ToolTip=$"Last {seconds} seconds"};
            AutomationProperties.SetName(choice,$"Show last {seconds} seconds of CPU activity");
            choice.Checked+=(_,_)=>{plot.Span=seconds;plot.Selected=-1;RefreshCharts();};
            ranges.Children.Add(choice);
        }
        Top(chart,Pair(Header("cpu",cpuHeading),new Border{Child=ranges,CornerRadius=new CornerRadius(9),Padding=new Thickness(2),Background=Graphic.Ink("F5F7FB")}));
        var tiles=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new Thickness(0,7,0,10)};
        string[] labels={"Current","Average","Peak"};
        for(int i=0;i<3;i++){
            var tile=new StackPanel{Orientation=Orientation.Horizontal};
            tile.Children.Add(Text(labels[i],13,"656B77"));
            numbers[i].FontSize=19;numbers[i].Margin=new Thickness(7,0,0,0);
            numbers[i].Foreground=Graphic.Ink(i==0?"1E51E5":"24252B");tile.Children.Add(numbers[i]);tiles.Children.Add(tile);
        }
        Top(chart,tiles);
        plot.Focusable=true;plot.Cursor=Cursors.Cross;
        AutomationProperties.SetName(plot,"CPU activity graph");
        AutomationProperties.SetHelpText(plot,"Use Left and Right to inspect samples. Escape returns to the current reading.");
        plot.KeyDown+=(_,e)=>{
            int count=Math.Min(plot.Span,stats.Samples.Count);
            if(count<1)return;
            int i=plot.Selected<0?count-1:plot.Selected;
            if(e.Key==Key.Escape)plot.Selected=-1;
            else if(e.Key==Key.Left||e.Key==Key.Right)plot.Selected=Math.Clamp(i+(e.Key==Key.Left?-1:1),0,count-1);
            else return;
            if(plot.Selected>=0)AutomationProperties.SetName(plot,$"CPU {stats.Samples[stats.Samples.Count-count+plot.Selected]:0.0} percent, {count-1-plot.Selected} seconds ago");
            plot.InvalidateVisual();e.Handled=true;
        };
        plot.LostKeyboardFocus+=(_,_)=>{plot.Selected=-1;plot.InvalidateVisual();AutomationProperties.SetName(plot,"CPU activity graph");};
        chart.Children.Add(plot);
        plot.MouseMove+=(_,e)=>{
            if(!SamplingAllowed||stats.Samples.Count==0)return;
            int selected=plot.IndexAt(e.GetPosition(plot).X);
            if(plot.Selected!=selected){plot.Selected=selected;plot.InvalidateVisual();}
        };
        plot.MouseLeave+=(_,_)=>{plot.Selected=-1;plot.InvalidateVisual();};
        
        var monitor=new DockPanel();
        badge.Child=connection;badge.VerticalAlignment=VerticalAlignment.Center;
        badge.HorizontalAlignment=HorizontalAlignment.Left;
        AutomationProperties.SetLiveSetting(connection,AutomationLiveSetting.Polite);
        more=IconButton("\uE712","Desktop 2 controls",()=>{});
        more.Click+=OpenControls;
        var heading=new StackPanel{Orientation=Orientation.Horizontal};
        heading.Children.Add(Text("Desktop 2",21,"Heading",true));
        badge.Margin=new Thickness(12,0,0,0);heading.Children.Add(badge);
        Top(monitor,Pair(heading,more));
        var bar=new StackPanel{Orientation=Orientation.Horizontal};
        connect=ActionButton("Connect",()=>StartViewer(this,new RoutedEventArgs()),true);
        connect.MinHeight=40;connect.Padding=new Thickness(19,6,19,6);bar.Children.Add(connect);
        miniToggle=ActionButton("Mini view",()=>PostViewer(view=>view.SetMini(!view.Mini)));
        miniToggle.ToolTip="Toggle the always-on-top viewer";
        miniToggle.MinHeight=40;miniToggle.Margin=new Thickness(9,0,0,0);bar.Children.Add(miniToggle);
        DockPanel.SetDock(bar,Dock.Bottom);monitor.Children.Add(bar);
        var info=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,VerticalAlignment=VerticalAlignment.Center};
        void SessionField(TextBlock caption,TextBlock value){
            var stack=new StackPanel();
            stack.Children.Add(caption);value.Margin=new Thickness(0,3,0,0);stack.Children.Add(value);
            info.Children.Add(stack);
        }
        SessionField(displayCaption,sessionInfo);SessionField(sessionCaption,sessionDetail);
        monitor.Children.Add(info);
        Place(Card(monitor,18),0,0);

        var apps=new DockPanel();
        Top(apps,Text("Desktop apps",17,"Heading",true));
        hint.Margin=new Thickness(0,10,0,0);hint.TextWrapping=TextWrapping.Wrap;hint.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(hint,Dock.Bottom);apps.Children.Add(hint);
        var list=new System.Windows.Controls.Primitives.UniformGrid{Rows=2,Margin=new Thickness(0,7,0,0)};
        for(int i=0;i<2;i++){
            var glyph=new Glyph(i==0?"gamepad-2":"wrench",19){Foreground=Graphic.Ink(i==0?"214DC5":"993F08")};
            var mark=new Border{Child=glyph,Height=34,Width=34,Margin=new Thickness(0,0,10,0),
                CornerRadius=new CornerRadius(9),Background=Graphic.Ink(i==0?"E5EEFF":"FFEAD8")};
            appsState[i].Text=i==0?"Roblox":"Revolution";appsState[i].FontSize=14;
            appsState[i].FontWeight=FontWeights.SemiBold;
            appPills[i].Child=processes[i];appPills[i].Padding=new Thickness(8,3,8,3);
            appPills[i].CornerRadius=new CornerRadius(6);appPills[i].Margin=new Thickness(4,0,0,0);
            appPills[i].VerticalAlignment=VerticalAlignment.Center;
            var row=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
            row.Children.Add(mark);row.Children.Add(Pair(appsState[i],appPills[i]));
            list.Children.Add(new Border{Child=row,BorderBrush=Graphic.Ink("Border"),BorderThickness=new Thickness(0,0,0,1)});
        }
        apps.Children.Add(list);Place(Card(apps,18),1,0);

        var actions=new DockPanel();
        var edit=IconButton("\uE70F","Edit selected profile",()=>Editor(model.Selected));
        var launch=ActionButton(remote?"Launch apps":"Set up",()=>Go(2));
        launch.MinHeight=32;launch.Padding=new Thickness(13,3,13,3);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal};
        edit.Margin=new Thickness(0,0,8,0);buttons.Children.Add(edit);buttons.Children.Add(launch);
        Top(actions,Pair(Text("Next launch",16,"Heading",true),buttons));
        launchPicker.Margin=new Thickness(0,0,20,0);
        var details=new Grid{Margin=new Thickness(0,6,0,0)};
        foreach(double width in new[]{1.55,1.19,1.38,1,.72})details.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(width,GridUnitType.Star)});
        details.Children.Add(launchPicker);
        void Detail(string title,TextBlock label){
            var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)};
            stack.Children.Add(Text(title,12,"Body"));label.Margin=new Thickness(0,3,0,0);
            label.FontSize=13;stack.Children.Add(label);Grid.SetColumn(stack,details.Children.Count);details.Children.Add(stack);
        }
        Detail("Run as",nextLaunch);Detail("Apps",appSummary);Detail("Display",nextSize);Detail("Clipboard",nextClipboard);
        actions.Children.Add(details);
        Place(new Border{Child=actions,Padding=new Thickness(18,9,18,12),CornerRadius=new CornerRadius(11),
            Background=Graphic.Ink("Surface"),BorderBrush=Graphic.Ink("Border"),BorderThickness=new Thickness(1)},0,1,2);

        var performance=new Grid();
        performance.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        performance.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(.46,GridUnitType.Star),MinWidth=202});
        chart.Margin=new Thickness(0,0,18,0);performance.Children.Add(chart);
        var mem=new StackPanel();
        mem.Children.Add(Header("memory-stick",Text("Memory",16,"Heading",true)));
        ramPercent.Margin=new Thickness(0,19,0,0);ramPercent.FontSize=30;mem.Children.Add(ramPercent);
        ram.Margin=new Thickness(0,3,0,0);mem.Children.Add(ram);
        meter.Margin=new Thickness(0,15,0,0);mem.Children.Add(meter);
        memoryInfo.Margin=new Thickness(0,10,0,0);mem.Children.Add(memoryInfo);
        var side=new Border{Child=mem,BorderBrush=Graphic.Ink("Border"),BorderThickness=new Thickness(1,0,0,0),Padding=new Thickness(20,4,0,0)};
        Grid.SetColumn(side,1);performance.Children.Add(side);
        Place(Card(performance,18),0,2,2);
    }
    readonly TextBlock nextLaunch=Text("",14,"Heading",true);
    readonly TextBlock appSummary=Text("",14,"Heading",true);
    readonly TextBlock nextSize=Text("",14,"Heading",true);
    readonly TextBlock nextClipboard=Text("",14,"Heading",true);
    void UpdateLaunchPanel(){
        launchPicker.Child=ProfilePicker(true);
        nextLaunch.Text=Current.Identity;
        nextSize.Text=Current.Size;nextClipboard.Text=Current.ShareClipboard?"On":"Off";
        nextLaunch.ToolTip=nextLaunch.Text;
        appSummary.Text=Current.Launch;appSummary.ToolTip=appSummary.Text;
    }
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int cmd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    static bool ShowRunningViewer(){
        foreach(string name in new[]{"MultiSeat.Child","MultiSeat"}){
            foreach(var p in Process.GetProcessesByName(name)){
                using(p)try{
                    if(p.Id==Environment.ProcessId||p.SessionId!=Program.Session||p.MainWindowHandle==IntPtr.Zero)continue;
                    if(p.MainWindowTitle!="MultiSeat   /   Desktop 2"&&p.MainWindowTitle!="Desktop 2   /   MultiSeat")continue;
                    if(IsIconic(p.MainWindowHandle))ShowWindowAsync(p.MainWindowHandle,9);
                    return SetForegroundWindow(p.MainWindowHandle);
                }catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception){}
            }
        }
        return false;
    }
    static bool Running(string name,int id){
        if(id<=0)return false;
        bool yes=false;
        foreach(var p in Process.GetProcessesByName(name)){
            using(p)try{if(p.SessionId==id)yes=true;}catch(InvalidOperationException){}
        }
        return yes;
    }
    bool querying;
    int lastChild=int.MinValue;
    long nextPoll;
    void SetApp(int i,bool? running,bool unknown=false,bool offline=false){
        var label=offline?"Offline":unknown?"Unknown":running switch{true=>"Running",false=>"Not running",_=>"Checking"};
        if(processes[i].Text==label)return;
        processes[i].Text=label;
        processes[i].Foreground=Graphic.Ink(running==true?"056243":"525B67");
        appPills[i].Background=Graphic.Ink(running==true?"E5F7EF":"EFF1F5");
        AutomationProperties.SetName(processes[i],appsState[i].Text+" "+label);
    }
    async void RefreshApps(int child){
        if(lastChild!=child){
            lastChild=child;nextPoll=0;
            for(int i=0;i<2;i++)SetApp(i,child>0?null:false,offline:child<=0);
        }
        if(querying||child<=0||!SamplingAllowed||Environment.TickCount64<nextPoll)return;
        querying=true;
        try{
            var result=await QueryApps(child);
            if(IsLoaded&&SamplingAllowed&&lastChild==child&&child==(remote?Program.Session:Program.Child))
                for(int i=0;i<2;i++)SetApp(i,(result.GetValueOrDefault()&(1<<i))!=0,result==null);
        }catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){
            if(SamplingAllowed&&lastChild==child)for(int i=0;i<2;i++)SetApp(i,null,true);
        }finally{querying=false;nextPoll=lastChild==child?Environment.TickCount64+1500:0;}
    }
    readonly TextBlock memoryInfo=Text("",12,"Body");
    double displayedCapacity;
    void RefreshCharts(){
        var samples=stats.Samples;
        if(samples.Count>0){
            int start=Math.Max(0,samples.Count-plot.Span);
            double peak=0,total=0;
            for(int i=start;i<samples.Count;i++){total+=samples[i];peak=Math.Max(peak,samples[i]);}
            numbers[0].Text=$"{samples[^1]:0}%";numbers[1].Text=$"{total/(samples.Count-start):0.#}%";numbers[2].Text=$"{peak:0}%";
        }else foreach(var field in numbers)field.Text="\u2014";
        plot.InvalidateVisual();
        if(stats.Capacity>0){
            double fraction=stats.Used/stats.Capacity;
            // Repaint only when the visible fill or warning colour changes.
            if(meter.ActualWidth<=0||Math.Abs(meter.Fraction-fraction)*meter.ActualWidth>=0.5||
               (meter.Fraction>=.9)!=(fraction>=.9)){
                meter.Fraction=fraction;
                meter.InvalidateVisual();
            }
            memoryInfo.Text=$"{stats.Capacity-stats.Used:0.0} GB available";
            ram.Text=$"{stats.Used:0.0} of {stats.Capacity:0.0} GB";ramPercent.Text=$"{fraction:P0}";ramPercent.Foreground=Graphic.Ink(meter.Fraction>=.9?"B05416":"11805A");
            if(displayedCapacity!=stats.Capacity){
                displayedCapacity=stats.Capacity;
                meter.ToolTip=$"{stats.Capacity:0.0} GB total";
            }
        }
    }
    void Refresh(){
        if(Overview.Children.Count==0)return;
        if(SamplingAllowed)RefreshCharts();
        bool busy=opening||Program.Busy();
        int child=remote?Program.Session:Program.Child;
        // Settings and client installation are irrelevant once the viewer is open.
        var enabled=remote||busy?true:Program.Enabled;
        bool available=remote||busy||(enabled!=null&&Program.ClientAvailable);
        var v=viewer;
        UpdateClipboardStatus();
        int state=SessionActions.State(child);
        bool online=remote||v?.Online==true||state==0;
        if(hideBoth!=null)hideBoth.Visibility=CanHide()&&opening&&!disconnecting&&!signingOut?Visibility.Visible:Visibility.Collapsed;
        bool parked=v?.Parked==true;
        bool error=v?.Failed==true||!available;
        connection.Foreground=Graphic.Ink(error?"932E29":online?"056243":"565C69");
        badge.Background=Graphic.Ink(error?"FDEAE8":online?"DEF7ED":"F2F3F5");
        miniToggle.Visibility=!remote&&v is {Online:true,Failed:false,IsDisposed:false,IsHandleCreated:true}?Visibility.Visible:Visibility.Collapsed;
        miniToggle.Content=v?.Mini==true?"Full view":"Mini view";
        miniToggle.IsEnabled=!changing&&!disconnecting&&!signingOut&&!quitting&&v is {Verifying:false,TestingFrames:false};
        (connection.Text,connect.Content)=remote?("In session","Launch apps"):
            signingOut?("Signing out","Please wait"):
            disconnecting?("Disconnecting","Please wait"):
            v?.Failed==true?("Viewer error","Show Desktop 2"):
            v?.Verifying==true?("Verifying session","Show Desktop 2"):
            opening&&v?.Online!=true?("Connecting...","Show Desktop 2"):
            parked?("Running in tray","Show Desktop 2"):
            v?.Mini==true?("Mini view","Show Desktop 2"):
            opening||busy?("Viewer open","Show Desktop 2"):
            !available?("Unavailable","View help"):
            enabled!=true?("Setup needed","Enable Desktop 2"):
            child>0?(state==4?"Disconnected":"Session found","Reconnect"):("Ready","Open Desktop 2");
        connect.IsEnabled=!changing&&!disconnecting&&!signingOut&&(!opening||v!=null);
        connect.ToolTip=remote?"Check the Windows user and open your apps.":"All profiles share one Desktop 2. Changing the profile only affects future launches.";
        if(v?.Online==true){
            displayCaption.Text="Resolution";sessionInfo.Text=v.Resolution;
            sessionCaption.Text="Connected for";sessionDetail.Text=Elapsed(v.ConnectedSeconds);
        }else if(child>0){
            displayCaption.Text="Windows session";sessionInfo.Text=child.ToString();
            sessionCaption.Text="Location";sessionDetail.Text="This PC";
        }else{
            displayCaption.Text="Next resolution";sessionInfo.Text=Current.Size;
            sessionCaption.Text="Clipboard sharing";sessionDetail.Text=Current.ShareClipboard?"On":"Off";
        }
        AutomationProperties.SetName(connection,"Desktop 2, "+connection.Text);
        hint.Text=remote?"Open apps in this session":v?.Failed==true?"Open the viewer to check the error":parked&&v?.OutputPaused==true?"Stream minimised · Show to resume":parked?"Viewer hidden · Connection active":v?.Online==true&&v.ShareClipboard?"Clipboard sharing on":!opening&&!busy&&Current.ShareClipboard?"Next connection · Clipboard on":opening?"Minimise to keep it connected":busy?"Open in a different viewer":state==4?"Reconnect to the existing session":enabled==true?"One desktop shared by all profiles":"Complete setup to get started";
        hint.ToolTip=hint.Text;
        if(tray!=null){
            var tip="MultiSeat  |  Desktop 2 - "+connection.Text;
            if(tray.Text!=tip)tray.Text=tip;
        }
        RefreshApps(child);
    }
}
