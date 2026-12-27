using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace Studio;

public partial class Shell {
    // Review choices exist only for the lifetime of one confirmation.
    sealed class ReviewSelection(ReviewItem[] candidates){
        readonly HashSet<ReviewItem> selected=candidates.ToHashSet();
        internal void Toggle(ReviewItem item,bool value){
            if(value)selected.Add(item);else selected.Remove(item);
        }
        internal ReviewItem[] Approved()=>candidates.Where(selected.Contains).Distinct().ToArray();
    }

    ReviewItem[]? ReviewLaunch(string[] paths,ReviewItem[] matches){
        if(!production||!remote||!IsLoaded||!IsVisible||!Program.Remote||shutdown||quitting)return null;
        var dialog=new Window{
            Title=paths.Length==0?"Review cleanup":"Review launch",
            Icon=Icon,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ShowInTaskbar=false,ShowActivated=true,Width=Math.Min(608,Math.Max(420,ActualWidth-64)),
            MinWidth=410,MinHeight=300,MaxHeight=Math.Max(340,SystemParameters.WorkArea.Height-36),
            SizeToContent=SizeToContent.Height,Background=Graphic.Ink("Surface"),Foreground=Graphic.Ink("Text"),
            FontFamily=FontFamily,FontSize=14,UseLayoutRounding=true
        };
        dialog.SourceInitialized+=(_,_)=>{
            if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)){
                int dark=AppPalette.IsDark?1:0;
                DwmSetWindowAttribute(new WindowInteropHelper(dialog).Handle,20,ref dark,sizeof(int));
            }
        };
        ReviewItem[]? result=null;
        var pane=BuildReview(paths,matches,approved=>{
            result=approved;
            dialog.DialogResult=approved!=null;
        });
        dialog.Content=pane;
        dialog.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;dialog.DialogResult=false;}};
        try{
            return dialog.ShowDialog()==true?result:null;
        }finally{
            pane.Resources.MergedDictionaries.Clear();
            dialog.Content=null;
        }
    }

    DockPanel BuildReview(string[] paths,ReviewItem[] matches,Action<ReviewItem[]?> finish){
        bool launchingApps=paths.Length>0;
        var selection=new ReviewSelection(matches);
        var root=new DockPanel{Margin=new Thickness(22,18,22,18),LastChildFill=true};
        root.Resources.MergedDictionaries.Add(Resources);
        var body=new StackPanel();
        var footer=new StackPanel{Margin=new Thickness(0,12,0,0)};
        DockPanel.SetDock(footer,Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=460});
        var heading=Text(launchingApps?"Open on Desktop 2":"Clean up Desktop 2",23,"Heading",true);
        body.Children.Add(heading);
        var account=Text("Windows account  ·  "+Environment.UserName,13,"Body");
        account.Margin=new Thickness(0,4,0,12);account.ToolTip=Environment.UserName;
        body.Children.Add(account);
        foreach(var path in paths){
            var name=Path.GetFileName(path);
            int index=Array.FindIndex(files,f=>string.Equals(f,name,StringComparison.OrdinalIgnoreCase));
            var title=Text(index>=0?appNames[index]:name,15,"Heading",true);
            var file=Text(path,12,"Body");
            file.TextWrapping=TextWrapping.Wrap;file.TextTrimming=TextTrimming.None;
            var column=new StackPanel();column.Children.Add(title);column.Children.Add(file);
            body.Children.Add(new Border{Child=column,CornerRadius=new CornerRadius(8),Padding=new Thickness(12,9,12,9),
                Background=Graphic.Ink("F5F7FB"),Margin=new Thickness(0,0,0,6)});
        }
        var apply=ActionButton("",()=>finish(selection.Approved()),true);
        var cancel=Secondary("Cancel",()=>finish(null));
        cancel.Margin=new Thickness(0,0,8,0);
        // Cancel takes initial keyboard focus. Enter never approves a background prompt.
        root.Loaded+=(_,_)=>cancel.Focus();
        var count=Text("",13,"Body");
        var buttons=new StackPanel{Orientation=Orientation.Horizontal};
        buttons.Children.Add(cancel);buttons.Children.Add(apply);
        var toggle=Secondary("Keep all open",()=>{});
        var boxes=new List<CheckBox>();
        bool updating=false;
        void Update(){
            if(updating)return;
            var approved=selection.Approved();
            bool clean=approved.Length!=0;
            toggle.Content=clean?"Keep all open":"Select all";
            count.Text=matches.Length==0?"":clean?$"{approved.Length} selected":"No apps selected";
            apply.Content=launchingApps?(clean?"Close & launch":"Launch"):"Request close";
            apply.IsEnabled=launchingApps||clean;
        }
        if(matches.Length>0){
            var title=Text("Ask to close",16,"Heading",true);
            var header=Pair(title,toggle);
            header.Margin=new Thickness(0,8,0,4);body.Children.Add(header);
            var description=Label("Uncheck apps to keep them open this time. Your saved list stays the same.");
            description.Margin=new Thickness(0,0,0,8);body.Children.Add(description);
            foreach(var item in matches){
                var group=new StackPanel();
                var name=CleanupInventory.Display(item.Key);
                group.Children.Add(Text(name,14,"Heading",true));
                var path=Text(item.Window.Image,12,"Body");
                path.ToolTip=item.Window.Image;
                path.TextTrimming=TextTrimming.CharacterEllipsis;
                group.Children.Add(path);
                var box=new CheckBox{IsChecked=true,Content=group,Margin=new Thickness(0,2,8,2),
                    VerticalContentAlignment=VerticalAlignment.Center,ToolTip=item.Window.Image};
                AutomationProperties.SetName(box,"Ask to close "+name+" on Desktop 2, "+item.Window.Image);
                box.Checked+=(_,_)=>{selection.Toggle(item,true);Update();};
                box.Unchecked+=(_,_)=>{selection.Toggle(item,false);Update();};
                boxes.Add(box);
                var memory=Text(item.Bytes<=0?"":$"{item.Bytes/1048576d:N0} MB",12,"Body");
                memory.ToolTip="Private memory in this app’s processes on Desktop 2. Some may stay running.";
                body.Children.Add(new Border{Child=Pair(box,memory),BorderBrush=Graphic.Ink("Border"),
                    BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(0,6,4,6)});
            }
            toggle.Click+=(_,_)=>{
                bool choose=selection.Approved().Length==0;
                updating=true;foreach(var box in boxes)box.IsChecked=choose;updating=false;
                Update();
            };
            var warning=Label("Save your work first. Some apps may stay in the tray.");
            warning.Margin=new Thickness(0,0,0,12);footer.Children.Add(warning);
        }
        footer.Children.Add(Pair(count,buttons));
        Update();
        return root;
    }

    bool CheckLaunchReview(){
        var target=new Target(42,100,"Sketch",2,10,@"D:\Apps\Sketch.exe");
        if(!SameWindow(target,target))return false;
        foreach(var changed in new[]{target with{Pid=12},target with{Start=101},target with{Session=1},
            target with{Handle=11},target with{Image=@"E:\Other\Sketch.exe"},target with{Name="Other"}})
            if(SameWindow(target,changed))return false;
        var first=new ReviewItem("exe|"+target.Image,target,88080384);
        var second=new ReviewItem("Steam",new Target(10,101,"steam",2,11,@"D:\Apps\Steam.exe"),10485760);
        ReviewItem[] source=[first,second];
        var choice=new ReviewSelection(source);
        choice.Toggle(first,false);
        if(!choice.Approved().SequenceEqual([second])||new ReviewSelection(source).Approved().Length!=2)return false;
        var single=BuildReview([],source,_=>{});
        try{
            single.Measure(new Size(510,double.PositiveInfinity));
            single.Arrange(new Rect(0,0,510,single.DesiredSize.Height));
            if(single.DesiredSize.Height<200)return false;
        }finally{single.Resources.MergedDictionaries.Clear();}
        return true;
    }
}
