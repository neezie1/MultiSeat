using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.IO;
using System.Linq;
using System.Reflection.PortableExecutable;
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
    // A path alone can point to an empty placeholder, a DLL or a partial update.
    // This checks file structure only. It does not authenticate the publisher.
    internal static bool ExecutableFile(string file,string expected){
        if(!ValidLocal(file,expected))return false;
        try{
            using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
            if(stream.Length<512)return false;
            var headers=new PEHeaders(stream);
            if(headers.PEHeader==null||headers.IsDll||!headers.IsExe||headers.SectionHeaders.Length==0)return false;
            return headers.SectionHeaders.All(s=>s.SizeOfRawData>=0&&s.PointerToRawData>=0&&
                (long)s.PointerToRawData+s.SizeOfRawData<=stream.Length);
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or BadImageFormatException or
            ArgumentException or OverflowException or System.Security.SecurityException){return false;}
    }
    internal static string? Detect(string local,int index){
        if(index is <0 or >1||!Path.IsPathFullyQualified(local))return null;
        return SearchInstall(Path.Combine(local,index==0?@"Roblox\Versions":@"Programs\RevolutionMacro"),index);
    }
    static string? SearchInstall(string root,int index){
        var filename=index==0?"RobloxPlayerBeta.exe":"RevolutionMacro.exe";
        try{
            // Validate the common parent once. Order candidates by file metadata,
            // then run the complete path and PE checks on each finalist in order.
            // Old Roblox versions often leave many sibling directories behind.
            if(!ValidLocalFolder(root))return null;
            var parent=new DirectoryInfo(root);
            var candidates=parent.EnumerateDirectories().Take(300).Prepend(parent)
                .Where(d=>(d.Attributes&FileAttributes.ReparsePoint)==0)
                .Select(d=>new FileInfo(Path.Combine(d.FullName,filename)))
                .Where(f=>f.Exists&&(f.Attributes&FileAttributes.ReparsePoint)==0&&f.Length>=512)
                .OrderByDescending(f=>f.LastWriteTimeUtc);
            foreach(var item in candidates)
                if(ExecutableFile(item.FullName,filename))return item.FullName;
            return null;
        }catch{return null;}
    }
    internal static string? LocateApp(string local,int index,string[] shared){
        var personal=Detect(local,index);
        if(personal!=null||index is <0 or >1)return personal;
        foreach(var dir in shared.Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase)){
            var hit=SearchInstall(Path.Combine(dir,index==0?@"Roblox\Versions":"RevolutionMacro"),index);
            if(hit!=null)return hit;
        }
        return null;
    }
    string[] SharedInstalls()=>testApps!=null||!production?[]:[
        Environment.GetEnvironmentVariable("ProgramW6432")??Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)];
    string? FindApp(int index)=>LocateApp(testApps??Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),index,SharedInstalls());
    string? testApps;
    bool HasSavedSetup()=>AppInstall.InstallerSaved(testApps??Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    int scanGeneration;
    Task? discovery;
    // Capture inputs on the UI thread. A late disk scan must not redraw a different page.
    async Task Discover(int mask,string?[] choices,Action<string?[]> ready,Action<string?[]>? inspect=null,string?[]? remembered=null){
        int version=++scanGeneration;
        string root=testApps??Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var shared=SharedInstalls();
        await Task.Run(()=>{
            for(int i=0;i<2;i++){
                if((mask&(1<<i))==0)continue;
                var saved=ReadLocation(i);
                if(remembered!=null)remembered[i]=saved;
                if(choices[i]!=null&&ExecutableFile(choices[i]!,files[i]))continue;
                choices[i]=saved!=null&&ExecutableFile(saved,files[i])?saved:LocateApp(root,i,shared);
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
    static bool Installed=>AppUpdates.Managed;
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
        var rail=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new Thickness(0,0,0,18)};
        string[] labels={"Choose apps","Open Desktop 2"};
        for(int j=0;j<2;j++){
            bool selected=j==index,done=j<index;
            var line=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,10)};
            var digit=Text(done?"✓":(j+1).ToString(),13,selected?"FFFFFF":done?"056243":"475975",true);
            digit.HorizontalAlignment=HorizontalAlignment.Center;
            line.Children.Add(new Border{Child=digit,Width=24,Height=24,Background=Graphic.Ink(selected?"Accent":done?"CFF3E5":"EFF1F5"),CornerRadius=new CornerRadius(12),Margin=new Thickness(0,0,9,0)});
            line.Children.Add(Text(labels[j],14,selected?"1D4BBC":"475975",true));
            var step=new Border{Child=line,Margin=new Thickness(j==0?0:4,0,j==1?0:4,0),BorderThickness=new Thickness(0,0,0,2),BorderBrush=Graphic.Ink(selected?"Accent":done?"2ABB82":"Border")};
            AutomationProperties.SetName(step,$"Step {j+1} of 2, {labels[j]}"+(selected?", current":done?", complete":""));
            rail.Children.Add(step);
        }
        Panel.Children.Add(rail);
    }
    // Place the launch details beside the form. The form keeps its
    // logical children and tab order when the window is resized.
    void SetupSummary(TextBlock user,TextBlock apps,TextBlock size,Action? change=null){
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
        if(change!=null){
            var edit=Secondary("Change account",change);
            edit.Margin=new Thickness(0,6,0,0);
            body.Children.Add(edit);
        }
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
        bool fresh=!File.Exists(Profiles.FileName(dataFolder));
        int apps=fresh&&!separate?0:draft.Apps;
        int touched=0,detected=-1;
        bool scanned=false;
        bool preferFullHD=fresh||draft.Width==1920;
        void Page(int step){
            installJob?.Cancel();
            scanGeneration++;
            ResetActions();
            Panel.Children.Clear();Scroll.ScrollToTop();Notice.Visibility=Visibility.Collapsed;
            Steps(step==2?1:0);
            var user=Text(separate?account:Environment.UserName,13,"Heading",true);
            var selectedApps=Text("",13,"Heading",true);
            var size=Text("",13,"Heading",true);
            void UpdateSummary(){
                int width=SetupWidth(draft.Width,apps,preferFullHD);
                selectedApps.Text=fresh&&!separate&&!scanned?(step==0?"Check in next step":"Checking…"):apps switch {1=>"Roblox",2=>"Revolution",3=>"Roblox + Revolution",_=>"None selected"};
                size.Text=$"{width} × {width*9/16}";
                foreach(var field in new[]{user,selectedApps,size})field.ToolTip=field.Text;
            }
            UpdateSummary();
            if(step==0){
                Heading("Windows account","Your current account works. Choose another for separate app sign-ins.");
                var tag=Text("Run apps as",14,"Heading",true);tag.Margin=new Thickness(0,0,0,8);Panel.Children.Add(tag);
                var picker=AddAccountPicker(Panel,account,value=>{
                    user.Text=value;user.ToolTip=value;
                    if(!string.Equals(value,separate?account:Environment.UserName,StringComparison.OrdinalIgnoreCase)){
                        selectedApps.Text="Review next";size.Text="Review next";
                    }else UpdateSummary();
                });
                SetupSummary(user,selectedApps,size);
                Footer(ActionButton("Continue",()=>{
                    if(!picker.TryGet(out var selected))return;
                    if(account!=selected){
                        touched=0;scanned=false;detected=-1;
                        apps=fresh&&selected==""?0:draft.Apps;
                    }
                    account=selected;
                    separate=account!="";
                    Page(1);
                },true),()=>Page(1));
                return;
            }
            if(step==1){
                var title=Text("Your apps",22,"Heading",true);
                var found=new TextBlock[2];
                var flags=new CheckBox[2];
                bool updating=false;
                var links=new Button[2];
                Button save=null!;
                Button check=null!;
                check=Secondary("Check again",()=>{});
                check.Visibility=separate?Visibility.Collapsed:Visibility.Visible;
                bool staged=false;
                var kit=Secondary("Use setup ZIP",()=>{});
                kit.Visibility=Visibility.Collapsed;
                kit.Margin=new Thickness(0,0,8,0);
                kit.ToolTip="Choose the MultiSeat 1.11.8 ZIP to add missing apps for this Windows account. Nothing starts automatically.";
                var tools=new StackPanel{Orientation=Orientation.Horizontal};
                tools.Children.Add(kit);tools.Children.Add(check);
                var appHeader=Pair(title,tools);
                // The step label already says "Choose apps" in compact windows.
                void FitHeader()=>title.Visibility=appHeader.ActualWidth-tools.ActualWidth<116?
                    Visibility.Collapsed:Visibility.Visible;
                appHeader.SizeChanged+=(_,_)=>FitHeader();
                tools.SizeChanged+=(_,_)=>FitHeader();
                Panel.Children.Add(appHeader);
                var detail=Label(separate?"Check and install apps after signing in as "+account+".":"Looking for apps on this PC…");
                detail.Margin=new Thickness(0,2,0,10);Panel.Children.Add(detail);
                var fullHd=new CheckBox{Content="Use 1080p for AI Gather",IsChecked=preferFullHD,
                    Margin=new Thickness(4,6,0,6),Padding=new Thickness(8,0,0,0)};
                fullHd.Checked+=(_,_)=>{preferFullHD=true;UpdateSummary();};
                fullHd.Unchecked+=(_,_)=>{preferFullHD=false;UpdateSummary();};
                void ShowResolutionChoice(){
                    fullHd.Visibility=draft.Width==1280&&(apps&2)!=0?Visibility.Visible:Visibility.Collapsed;
                    if(save!=null){
                        save.IsEnabled=apps!=0&&(separate||scanned);
                        save.ToolTip=apps==0?"Choose at least one app above.":null;
                    }
                    UpdateSummary();
                }
                for(int j=0;j<2;j++){
                    int i=j;
                    var flag=flags[i]=new CheckBox{Content=appNames[i],FontSize=16,FontWeight=FontWeights.SemiBold,IsChecked=(apps&(1<<i))!=0,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(9,0,0,0)};
                    flag.Checked+=(_,_)=>{if(!updating)touched|=1<<i;apps|=1<<i;ShowResolutionChoice();};
                    flag.Unchecked+=(_,_)=>{if(!updating)touched|=1<<i;apps&=~(1<<i);ShowResolutionChoice();};
                    var left=new StackPanel();left.Children.Add(flag);
                    var status=found[i]=Label(separate?"Check after sign-in":"Looking for installed apps…");
                    status.Margin=new Thickness(27,4,0,0);left.Children.Add(status);
                    var guide=links[i]=separate?Secondary("Guide",()=>Guide(i)):InstallButton(i,i==0?"Get Roblox":"Install",Rescan);
                    guide.Padding=new Thickness(9,6,9,6);
                    guide.Visibility=separate?Visibility.Visible:Visibility.Collapsed;
                    AutomationProperties.SetName(guide,appNames[i]+" installation guide");
                    Panel.Children.Add(new Border{Child=Pair(left,guide),Background=Graphic.Ink("F6F8FB"),CornerRadius=new CornerRadius(11),Padding=new Thickness(14,10,14,10),Margin=new Thickness(0,0,0,8)});
                }
                ShowResolutionChoice();
                Panel.Children.Add(fullHd);
                void Rescan(){
                    scanned=false;save.IsEnabled=false;
                    foreach(var status in found){status.Text="Checking…";status.ToolTip=null;}
                    kit.IsEnabled=false;
                    check.IsEnabled=false;check.Content="Checking…";
                    foreach(var link in links)link.IsEnabled=false;
                    discovery=Discover(3,new string?[2],results=>{
                        check.Content="Check again";check.IsEnabled=save.IsEnabled=true;
                        detected=0;scanned=true;updating=true;
                        for(int i=0;i<2;i++){
                            if(results[i]!=null)detected|=1<<i;
                            if(fresh&&(touched&(1<<i))==0)flags[i].IsChecked=results[i]!=null;
                            found[i].Text=results[i]==null?(i==0?"From Roblox":"From GitHub"):"Installed";
                            found[i].Foreground=Graphic.Ink(results[i]!=null?"096542":"894317");
                            found[i].ToolTip=results[i];
                            bool missing=results[i]==null;
                            links[i].Visibility=missing?Visibility.Visible:Visibility.Collapsed;
                            if(missing)links[i].Content=i==0?(staged?"Run installer":"Get Roblox"):"Install";
                            if(i==0&&missing&&!staged)links[i].ToolTip="Get the Windows installer from Roblox.";
                            if(i==0&&missing&&staged){
                                found[i].Text="Installer saved";
                                links[i].ToolTip="Confirm to start Roblox setup. Internet required.";
                            }
                            AutomationProperties.SetName(links[i],appNames[i]+" "+links[i].Content);
                            links[i].IsEnabled=true;
                        }
                        kit.Visibility=(detected|(staged?1:0))==3?Visibility.Collapsed:Visibility.Visible;
                        kit.IsEnabled=true;
                        updating=false;ShowResolutionChoice();
                        detail.Text=staged&&(detected&1)==0?"Choose Run installer to finish Roblox setup.":detected switch{
                            3=>"Both apps are ready. Keep the ones you want.",
                            0=>"Get an app below, or tick one to find it later.",
                            _=>"One app is ready. You can add the other now or later."
                        };
                    },items=>staged=items[0]==null&&HasSavedSetup());
                }
                SetupSummary(user,selectedApps,size,()=>Page(0));
                Footer(save=ActionButton("Save and continue",()=>{
                    if(installJob!=null){Alert("Wait for the installation to finish first.");return;}
                    if(!separate&&!scanned)return;
                    if(apps==0){Alert("Tick Roblox Player or Revolution Macro to continue.");return;}
                    if(separate&&LocalAccount.Check(account,out var issue)==null){Alert(issue+" Select Change account to choose another.");return;}
                    var next=draft with{Account=separate?account:"",Apps=apps,
                        Width=SetupWidth(draft.Width,apps,fullHd.IsChecked==true)};
                    if(!Commit(model.Update(model.Selected,next)))return;
                    draft=next;fresh=false;
                    Page(2);
                },true));
                kit.Click+=(_,_)=>UseSetupZip(kit,3&~(detected|(staged?1:0)),Rescan);
                check.Click+=(_,_)=>{if(installJob==null)Rescan();else Alert("The app will be checked after installation.");};
                if(!separate)Rescan();else ShowResolutionChoice();
                return;
            }
            Heading("Open your second desktop","Use your current Windows sign-in for Desktop 2. Your apps open inside it.");
            bool available=Program.ClientAvailable&&Program.Enabled.HasValue;
            bool enabled=available&&Program.Enabled==true;
            if(!enabled)Row("\uE7F4","Windows child sessions",available?"Enable once with administrator approval.":"Unavailable on this PC. See Help.");
            if(Installed)Row("\uE8A7","Inside Desktop 2","Double-click MultiSeat - Bee Swarm on the desktop.");
            else Row("\uE8A7","Inside Desktop 2","Open MultiSeat.exe or its shortcut.",ActionButton("Create shortcut",Shortcut));
            if(separate)Row("\uE77B","Open the launcher as "+account,"Use the Windows password for "+account+". Only your apps switch accounts.");
            int unresolved=apps&~detected;
            if(separate)Row("\uE73E","Check apps after sign-in","The launcher checks the selected account before opening apps.");
            else if(unresolved!=0)Row("\uE73E","Still needed · "+AppLabel(unresolved),"Install or browse for the missing app in Desktop 2.");
            else Row("\uE73E",apps==3?"Choose Launch both apps":"Review and launch",(apps&2)!=0?"Press Start in Revolution when ready. Hide to tray keeps Desktop 2 connected.":"Hide to tray keeps Desktop 2 connected.");
            SetupSummary(user,selectedApps,size);
            Footer(ActionButton(!available?"Get help":!enabled?"Enable and open Desktop 2":opening||Program.Busy()?"Show Desktop 2":"Open Desktop 2",()=>{
                if(!available){Go(4);return;}
                if(!enabled){
                    if(!changing){
                        afterFeature=()=>{
                            if(Program.Enabled==true&&IsVisible&&IsActive&&WindowState!=WindowState.Minimized){Go(0);StartViewer(this,new RoutedEventArgs());}
                            else Page(2);
                        };
                        ChangeFeature(true);
                    }
                    return;
                }
                Go(0);StartViewer(this,new RoutedEventArgs());
            },true),()=>Page(1));
        }
        showStep=Page;
        Page(1);
    }
}
