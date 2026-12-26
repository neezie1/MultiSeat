using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
namespace Studio;

public partial class Shell {
    static readonly string[] appNames={"Roblox Player","Revolution Macro"};
    static readonly string[] downloads={"https://www.roblox.com/download","https://revolutionmacro.com/download"};
    static readonly string[] guides={"https://en.help.roblox.com/hc/en-us/articles/204473560-How-to-Install-and-Play-Roblox","https://revolutionmacro.com/docs/getting-started/install-windows/"};
    static bool Different(string name)=>name!=""&&!name.Equals(Environment.UserName,StringComparison.OrdinalIgnoreCase);
    internal static bool FirstRun(bool other,bool direct,bool profilesExist)=>!other&&!direct&&!profilesExist;
    internal static string? Detect(string local,int index){
        if(index is <0 or >1||!Path.IsPathFullyQualified(local))return null;
        var root=Path.Combine(local,index==0?@"Roblox\Versions":@"Programs\RevolutionMacro");
        var filename=index==0?"RobloxPlayerBeta.exe":"RevolutionMacro.exe";
        try{
            if(!Directory.Exists(root)||File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))return null;
            return Directory.EnumerateDirectories(root).Take(300).Prepend(root)
                .Select(d=>Path.Combine(d,filename)).Where(f=>ValidLocal(f,filename))
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        }catch{return null;}
    }
    string? FindApp(int index)=>Detect(testApps??Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),index);
    string? testApps;
    int scanGeneration;
    Task? discovery;
    // Capture inputs on the UI thread. A late disk scan must not redraw a different page.
    async Task Discover(int mask,string?[] choices,Action<string?[]> ready,Action<string?[]>? inspect=null){
        int version=++scanGeneration;
        string root=testApps??Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        await Task.Run(()=>{
            for(int i=0;i<2;i++){
                if((mask&(1<<i))==0)continue;
                if(choices[i]==null||!ValidLocal(choices[i]!,files[i]))choices[i]=Detect(root,i);
            }
            inspect?.Invoke(choices);
        }).ConfigureAwait(false);
        if(Dispatcher.HasShutdownStarted)return;
        try{
            await Dispatcher.InvokeAsync(()=>{
                if(version==scanGeneration&&!quitting&&!shutdown)ready(choices);
            }).Task.ConfigureAwait(false);
        }catch(TaskCanceledException){}
    }
    static bool Installed=>AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar).Equals(
        Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432")??Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"MultiSeat"),StringComparison.OrdinalIgnoreCase);
    void Link(string url){
        if(!production)return;
        if(url!=Release.Repository&&url!="ms-settings:otherusers"&&!guides.Contains(url)&&!downloads.Contains(url))return;
        try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
        catch{Alert("Open this address manually in Windows or your browser. "+url);}
    }
    void Guide(int index){
        var url=guides[index];
        if(Confirm("Open installation guide?","Open "+url+" in your browser?"))Link(url);
    }
    void DownloadPage(int index){
        var url=downloads[index];
        if(Confirm("Get "+appNames[index]+"?","Open "+url+" in your browser?\n\nInstall the Windows version, then choose Check again."))Link(url);
    }
    Button Secondary(string text,Action task){
        var button=ActionButton(text,task);
        button.Foreground=Graphic.Ink("SelectedText");button.Background=Graphic.Ink("Surface");button.BorderBrush=Graphic.Ink("Border");
        return button;
    }
    void Heading(string title,string detail){
        var t=Text(title,23,"172641",true);
        t.TextWrapping=TextWrapping.Wrap;t.Margin=new Thickness(0,0,0,5);
        Panel.Children.Add(t);Copy(detail);
    }
    void Steps(int index){
        var rail=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new Thickness(0,0,0,17)};
        string[] labels={"Account","Apps","Open desktop"};
        for(int j=0;j<3;j++){
            bool selected=j==index,done=j<index;
            var line=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(1,0,0,11)};
            var digit=Text(done?"✓":(j+1).ToString(),13,selected?"FFFFFF":done?"056243":"475975",true);
            digit.HorizontalAlignment=HorizontalAlignment.Center;
            line.Children.Add(new Border{Child=digit,Width=25,Height=25,Background=Graphic.Ink(selected?"Accent":done?"CFF3E5":"EFF1F5"),CornerRadius=new CornerRadius(13),Margin=new Thickness(0,0,9,0)});
            line.Children.Add(Text(labels[j],14,selected?"1D4BBC":"475975",true));
            var step=new Border{Child=line,Margin=new Thickness(j==0?0:4,0,j==2?0:4,0),BorderThickness=new Thickness(0,0,0,3),BorderBrush=Graphic.Ink(selected?"Accent":done?"2ABB82":"Border")};
            AutomationProperties.SetName(step,$"Step {j+1} of 3, {labels[j]}"+(selected?", current":done?", complete":""));
            rail.Children.Add(step);
        }
        Panel.Children.Add(rail);
    }
    // Place a non-interactive summary beside the form. The form keeps its
    // logical children and tab order when the window is resized.
    void SetupSummary(TextBlock user,TextBlock apps,TextBlock size){
        var form=new StackPanel();
        while(Panel.Children.Count>1){
            var child=Panel.Children[1];Panel.Children.RemoveAt(1);form.Children.Add(child);
        }
        var body=new StackPanel();
        var title=Text("Next launch",16,"Heading",true);
        body.Children.Add(title);
        var profileName=Text(Current.Name,15,"Heading",true);
        profileName.ToolTip=Current.Name;
        var avatar=Badge(Current,32);avatar.Margin=new Thickness(0,0,10,0);
        var identity=new DockPanel{Margin=new Thickness(0,15,0,8)};
        identity.Children.Add(avatar);identity.Children.Add(profileName);body.Children.Add(identity);
        void Fact(string field,TextBlock value){
            var row=new DockPanel();
            var key=Text(field,13,"Body");key.Width=55;
            value.TextAlignment=TextAlignment.Right;
            row.Children.Add(key);row.Children.Add(value);
            body.Children.Add(new Border{Child=row,BorderBrush=Graphic.Ink("Border"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(0,10,0,10)});
        }
        Fact("Run as",user);Fact("Apps",apps);Fact("Display",size);
        var summary=Card(body,18);
        summary.Background=Graphic.Ink("F5F7FB");summary.VerticalAlignment=VerticalAlignment.Top;
        summary.Margin=new Thickness(24,0,0,0);summary.Width=288;
        var grid=Pair(form,summary);
        grid.SizeChanged+=(_,_)=>{
            bool compact=grid.ActualWidth<770;
            summary.Width=compact?221:288;
            summary.Margin=new Thickness(compact?16:24,0,0,0);
            summary.Padding=compact?new Thickness(13,15,13,7):new Thickness(18,18,18,8);
        };
        Panel.Children.Add(grid);
    }
    void Footer(Button next,Action? back=null){
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        if(back!=null){
            var b=ActionButton("Back",back);b.Margin=new Thickness(0,0,9,0);buttons.Children.Add(b);
        }
        buttons.Children.Add(next);
        var skip=ActionButton("Go to overview",()=>Go(0));skip.Background=Graphic.Ink("Surface");skip.Foreground=Graphic.Ink("284999");
        ShowActions(Pair(skip,buttons));
    }
    Action? afterFeature;
    Action<int>? showStep;
    internal static int SetupWidth(int width,int apps,bool useFullHD)=>
        width==1280 && (apps&2)!=0 && useFullHD ? 1920 : width;
    void Setup(){
        editing=true;
        var draft=Current;
        bool separate=Different(draft.Account);
        string account=separate?draft.Account:"";
        int apps=draft.Apps;
        bool preferFullHD=true;
        void Page(int step){
            scanGeneration++;
            ResetActions();
            Panel.Children.Clear();Scroll.ScrollToTop();Notice.Visibility=Visibility.Collapsed;
            Steps(step);
            var user=Text(separate?account:Environment.UserName,13,"Heading",true);
            var selectedApps=Text("",13,"Heading",true);
            var size=Text("",13,"Heading",true);
            void UpdateSummary(){
                int width=SetupWidth(draft.Width,apps,preferFullHD);
                selectedApps.Text=apps switch {1=>"Roblox",2=>"Revolution",3=>"Roblox + Revolution",_=>"None selected"};
                size.Text=$"{width} × {width*9/16}";
                foreach(var field in new[]{user,selectedApps,size})field.ToolTip=field.Text;
            }
            UpdateSummary();
            if(step==0){
                Heading("Choose a Windows account","Keep your current sign-in or choose another account for your apps.");
                var tag=Text("Run apps as",14,"Heading",true);tag.Margin=new Thickness(0,0,0,8);Panel.Children.Add(tag);
                var picker=AddAccountPicker(Panel,account,value=>{user.Text=value;user.ToolTip=value;});
                SetupSummary(user,selectedApps,size);
                Footer(ActionButton("Continue",()=>{
                    if(!picker.TryGet(out var selected))return;
                    account=selected;
                    separate=account!="";
                    Page(1);
                },true));
                return;
            }
            if(step==1){
                var title=Text("Choose your apps",23,"Heading",true);
                var found=new TextBlock[2];
                var links=new Button[2];
                var missing=new bool[2];
                Button check=null!;
                check=Secondary("Check again",Rescan);
                check.Visibility=separate?Visibility.Collapsed:Visibility.Visible;
                Panel.Children.Add(Pair(title,check));
                var detail=Label(separate?"Install missing apps as "+account+".":"Install missing apps separately, then check again.");
                detail.Margin=new Thickness(0,2,0,10);Panel.Children.Add(detail);
                var fullHd=new CheckBox{Content="Use 1920 × 1080 for AI Gather",IsChecked=preferFullHD,
                    Margin=new Thickness(4,6,0,6),Padding=new Thickness(8,0,0,0)};
                fullHd.Checked+=(_,_)=>{preferFullHD=true;UpdateSummary();};
                fullHd.Unchecked+=(_,_)=>{preferFullHD=false;UpdateSummary();};
                void ShowResolutionChoice(){fullHd.Visibility=draft.Width==1280&&(apps&2)!=0?Visibility.Visible:Visibility.Collapsed;UpdateSummary();}
                for(int j=0;j<2;j++){
                    int i=j;
                    var flag=new CheckBox{Content=appNames[i],FontSize=16,FontWeight=FontWeights.SemiBold,IsChecked=(apps&(1<<i))!=0,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(9,0,0,0)};
                    flag.Checked+=(_,_)=>{apps|=1<<i;ShowResolutionChoice();};
                    flag.Unchecked+=(_,_)=>{apps&=~(1<<i);ShowResolutionChoice();};
                    var left=new StackPanel();left.Children.Add(flag);
                    var status=found[i]=Label(separate?"Check after sign-in":"Looking for installed apps…");
                    status.Margin=new Thickness(27,4,0,0);left.Children.Add(status);
                    var guide=links[i]=Secondary("Install guide",()=>{if(missing[i])DownloadPage(i);else Guide(i);});
                    guide.IsEnabled=separate;
                    AutomationProperties.SetName(guide,appNames[i]+" installation guide");
                    Panel.Children.Add(new Border{Child=Pair(left,guide),Background=Graphic.Ink("F6F8FB"),CornerRadius=new CornerRadius(11),Padding=new Thickness(14,10,14,10),Margin=new Thickness(0,0,0,8)});
                }
                ShowResolutionChoice();
                Panel.Children.Add(fullHd);
                void Rescan(){
                    check.IsEnabled=false;check.Content="Checking…";
                    foreach(var link in links)link.IsEnabled=false;
                    discovery=Discover(3,new string?[2],results=>{
                    check.Content="Check again";check.IsEnabled=true;
                    for(int i=0;i<2;i++){
                        found[i].Text=results[i]==null?"Not found · Install or browse later":"Installed for "+Environment.UserName;
                        found[i].Foreground=Graphic.Ink(results[i]!=null?"096542":"894317");
                        found[i].ToolTip=results[i];
                        missing[i]=results[i]==null;
                        links[i].Content=results[i]==null?"Download page":"Install guide";
                        AutomationProperties.SetName(links[i],appNames[i]+" "+links[i].Content);
                        links[i].IsEnabled=true;
                    }
                    });
                }
                if(!separate)Rescan();
                SetupSummary(user,selectedApps,size);
                Footer(ActionButton("Save and continue",()=>{
                    if(apps==0){Alert("Choose an app or go to Overview.");return;}
                    if(separate&&LocalAccount.Check(account,out var issue)==null){Alert(issue);return;}
                    var next=draft with{Account=separate?account:"",Apps=apps,
                        Width=SetupWidth(draft.Width,apps,fullHd.IsChecked==true)};
                    if(!Commit(model.Update(model.Selected,next)))return;
                    draft=next;
                    Page(2);
                },true),()=>Page(0));
                return;
            }
            Heading("Your profile is saved","All profiles share Desktop 2. Apps that are already open keep their current sign-in.");
            bool available=Program.ClientAvailable&&Program.Enabled.HasValue;
            bool enabled=available&&Program.Enabled==true;
            if(!enabled)Row("\uE7F4","Windows child sessions",available?"Enable once with administrator approval.":"Unavailable on this PC. See Help.");
            if(Installed)Row("\uE8A7","Inside Desktop 2","Open MultiSeat - Bee Swarm from the desktop or Start.");
            else Row("\uE8A7","Inside Desktop 2","Open MultiSeat.exe or its shortcut.",ActionButton("Create shortcut",Shortcut));
            if(separate)Row("\uE77B","Open the launcher as "+account,"Use the Windows password for "+account+". Only your apps switch accounts.");
            Row("\uE73E",apps==3?"Choose Launch both apps":"Review and launch",(apps&2)!=0?"Press Start in Revolution when ready. Hide to tray keeps Desktop 2 connected.":"Hide to tray keeps Desktop 2 connected.");
            SetupSummary(user,selectedApps,size);
            Footer(ActionButton(!available?"Get help":!enabled?"Enable Desktop 2":opening||Program.Busy()?"Show Desktop 2":"Open Desktop 2",()=>{
                if(!available){Go(4);return;}
                if(!enabled){if(!changing){afterFeature=()=>Page(2);ChangeFeature(true);}return;}
                Go(0);StartViewer(this,new RoutedEventArgs());
            },true),()=>Page(1));
        }
        showStep=Page;
        Page(0);
    }
}
