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
    readonly MemoryMeter meter=new(){Height=19};
    readonly Plot plot;
    readonly TextBlock[] numbers={Text("",25),Text("",25),Text("",25)};
    readonly TextBlock ram=Text("",14,"Body"),ramPercent=Text("",15,"11805A",true);
    readonly TextBlock connection=Text("",13,"122144",true),sessionInfo=Text("",13,"505D73");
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
        b.FontSize=14;b.Background=Graphic.Ink("Surface");b.BorderBrush=Graphic.Ink("EEF0F2");b.ToolTip=title;
        AutomationProperties.SetName(b,title);
        return b;
    }
    static Border Card(UIElement content,double padding=20)=>new(){Child=content,CornerRadius=new CornerRadius(14),Padding=new Thickness(padding),Background=Graphic.Ink("Surface"),BorderBrush=Graphic.Ink("E2E3E6"),BorderThickness=new Thickness(1)};
    void Place(UIElement child,int column,int row,int span=1,int rows=1){
        Grid.SetColumn(child,column);Grid.SetRow(child,row);Grid.SetColumnSpan(child,span);Grid.SetRowSpan(child,rows);
        ((FrameworkElement)child).Margin=new Thickness(column==0?0:6,row==0?0:6,column+span==2?0:6,row+rows==3?0:6);
        Overview.Children.Add(child);
    }
    void Dashboard(){
        var chart=new DockPanel();
        void Top(DockPanel box,FrameworkElement item){DockPanel.SetDock(item,Dock.Top);box.Children.Add(item);}
        var ranges=new StackPanel{Orientation=Orientation.Horizontal};
        foreach(int seconds in new[]{20,60}){
            var choice=new RadioButton{Content=seconds+" s",Style=(Style)FindResource("WindowOption"),
                GroupName="CpuRange",IsChecked=plot.Span==seconds,ToolTip=$"Last {seconds} seconds"};
            AutomationProperties.SetName(choice,$"Show last {seconds} seconds of CPU activity");
            choice.Checked+=(_,_)=>{plot.Span=seconds;plot.Selected=-1;RefreshCharts();};
            ranges.Children.Add(choice);
        }
        Top(chart,Pair(cpuHeading,new Border{Child=ranges,CornerRadius=new CornerRadius(9),Padding=new Thickness(2),Background=Graphic.Ink("F5F7FB")}));
        var tiles=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new Thickness(0,8,0,12)};
        string[] labels={"Current","Average","Peak"};
        for(int i=0;i<3;i++){
            var tile=new StackPanel();
            tile.Children.Add(Text(labels[i],13,"656B77"));
            numbers[i].Margin=new Thickness(0,1,0,0);
            numbers[i].Foreground=Graphic.Ink(i==0?"1E51E5":"24252B");tile.Children.Add(numbers[i]);tiles.Children.Add(tile);
        }
        Top(chart,tiles);
        chart.Children.Add(plot);
        plot.MouseMove+=(_,e)=>{
            if(!SamplingAllowed||stats.Samples.Count==0)return;
            int selected=(int)((e.GetPosition(plot).X-39)/Math.Max(1,plot.ActualWidth-39)*Math.Min(20,stats.Samples.Count));
            if(plot.Selected!=selected){plot.Selected=selected;plot.InvalidateVisual();}
        };
        plot.MouseLeave+=(_,_)=>{plot.Selected=-1;plot.InvalidateVisual();};
        
        var monitor=new DockPanel();
        var name=new StackPanel{Orientation=Orientation.Horizontal};
        name.Children.Add(Text("Desktop 2",22,"Heading",true));
        badge.Child=connection;badge.Margin=new Thickness(12,0,0,0);
        badge.VerticalAlignment=VerticalAlignment.Center;name.Children.Add(badge);
        AutomationProperties.SetLiveSetting(connection,AutomationLiveSetting.Polite);
        var identity=new StackPanel();
        identity.Children.Add(name);sessionInfo.Margin=new Thickness(0,4,0,0);identity.Children.Add(sessionInfo);
        var bar=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        miniToggle=ActionButton("Mini view",()=>PostViewer(view=>view.SetMini(!view.Mini)));
        miniToggle.ToolTip="Toggle the always-on-top viewer";
        miniToggle.Margin=new Thickness(0,0,8,0);bar.Children.Add(miniToggle);
        connect=ActionButton("Connect",()=>StartViewer(this,new RoutedEventArgs()),true);
        connect.MinWidth=152;connect.MinHeight=42;bar.Children.Add(connect);
        more=IconButton("\uE712","Desktop 2 controls",()=>{});
        more.Click+=OpenControls;more.Background=Graphic.Ink("Button");more.Width=42;more.Height=42;
        more.Margin=new Thickness(8,0,0,0);bar.Children.Add(more);
        Top(monitor,Pair(identity,bar));
        Top(monitor,new Border{Height=1,Background=Graphic.Ink("Border"),Margin=new Thickness(0,13,0,11)});
        var status=new DockPanel();
        for(int i=0;i<2;i++){
            var glyph=Symbol(i==0?"\uE7FC":"\uE90F");
            glyph.FontSize=16;glyph.Foreground=Graphic.Ink("Body");glyph.Margin=new Thickness(0,1,7,0);
            appsState[i].Text=i==0?"Roblox":"Revolution";appsState[i].FontSize=14;
            appPills[i].Child=processes[i];appPills[i].Padding=new Thickness(8,3,8,3);
            appPills[i].CornerRadius=new CornerRadius(6);appPills[i].Margin=new Thickness(8,0,22,0);
            appPills[i].VerticalAlignment=VerticalAlignment.Center;
            status.Children.Add(glyph);status.Children.Add(appsState[i]);status.Children.Add(appPills[i]);
        }
        hint.TextAlignment=TextAlignment.Right;status.Children.Add(hint);monitor.Children.Add(status);
        Place(Card(monitor),0,0,2);
        Place(Card(chart),0,1);
        var mem=new StackPanel();
        var used=new StackPanel{Orientation=Orientation.Horizontal};
        ram.Margin=new Thickness(0,0,12,0);used.Children.Add(ram);used.Children.Add(ramPercent);
        mem.Children.Add(Pair(Text("Memory",17,"Heading",true),used));
        meter.Margin=new Thickness(0,13,0,0);mem.Children.Add(meter);
        Place(Card(mem),0,2);

        var actions=new DockPanel();
        Top(actions,Pair(Text("Next launch",18,"Heading",true),IconButton("\uE70F","Edit selected profile",()=>Editor(model.Selected))));
        launchPicker.Margin=new Thickness(0,14,0,14);Top(actions,launchPicker);
        void Detail(string title,TextBlock label){
            var key=Text(title,13,"Body");key.Width=87;
            label.TextAlignment=TextAlignment.Right;
            var row=new DockPanel();row.Children.Add(key);row.Children.Add(label);
            Top(actions,new Border{Child=row,BorderBrush=Graphic.Ink("Border"),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(0,10,0,10)});
        }
        Detail("Run as",nextLaunch);Detail("Apps",appSummary);Detail("Display",nextSize);Detail("Clipboard",nextClipboard);
        var launch=Secondary(remote?"Launch apps":"Set up profile",()=>Go(2));
        launch.HorizontalAlignment=HorizontalAlignment.Stretch;
        DockPanel.SetDock(launch,Dock.Bottom);actions.Children.Add(launch);
        var note=Label("Open apps keep their sign-in.");
        note.FontSize=13;note.LineHeight=17;note.VerticalAlignment=VerticalAlignment.Center;
        actions.Children.Add(note);Place(Card(actions),1,1,1,2);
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
        appSummary.Text=Current.Launch;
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
    void SetApp(int i,bool? running,bool unknown=false){
        var label=unknown?"Unknown":running switch{true=>"Running",false=>"Idle",_=>"Checking"};
        if(processes[i].Text==label)return;
        processes[i].Text=label;
        processes[i].Foreground=Graphic.Ink(running==true?"056243":"525B67");
        appPills[i].Background=Graphic.Ink(running==true?"E5F7EF":"EFF1F5");
        AutomationProperties.SetName(processes[i],appsState[i].Text+" "+label);
    }
    async void RefreshApps(int child){
        if(lastChild!=child){
            lastChild=child;nextPoll=0;
            for(int i=0;i<2;i++)SetApp(i,child>0?null:false);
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
            if(Math.Round(meter.Fraction*100)!=Math.Round(fraction*100)||(meter.Fraction>=.9)!=(fraction>=.9))meter.InvalidateVisual();
            meter.Fraction=fraction;
            ram.Text=$"{stats.Used:0.0} of {stats.Capacity:0.0} GB";ramPercent.Text=$"{meter.Fraction:P0}";ramPercent.Foreground=Graphic.Ink(meter.Fraction>=.9?"B05416":"11805A");
            if(displayedCapacity!=stats.Capacity){
                displayedCapacity=stats.Capacity;
                meter.ToolTip=$"{stats.Capacity:0.0} GB total";
            }
        }
    }
    void Refresh(){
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
        sessionInfo.Text=v?.Online==true?$"{v.Resolution}   ·   {Elapsed(v.ConnectedSeconds)} connected":child>0?$"Windows session {child}   ·   This PC":Current.Size+"   ·   Next connection";
        sessionInfo.ToolTip=sessionInfo.Text;
        AutomationProperties.SetName(connection,"Desktop 2, "+connection.Text);
        hint.Text=remote?"Open apps in this session":v?.Failed==true?"Open the viewer to check the error":v?.Online==true&&v.ShareClipboard?"Clipboard sharing on":!opening&&!busy&&Current.ShareClipboard?"Next connection · Clipboard on":parked&&v?.OutputPaused==true?"Stream minimised · Show to resume":parked?(windowOptions.OptimizeHidden?"Background mode on":"Viewer hidden · Connection active"):opening?"Minimise to keep it connected":busy?"Open in a different viewer":state==4?"Reconnect to the existing session":enabled==true?"One desktop shared by all profiles":"Complete setup to get started";
        hint.ToolTip=hint.Text;
        if(tray!=null){
            var tip="MultiSeat  |  Desktop 2 - "+connection.Text;
            if(tray.Text!=tip)tray.Text=tip;
        }
        RefreshApps(child);
    }
}
