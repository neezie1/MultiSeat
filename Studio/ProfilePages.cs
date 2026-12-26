using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Diagnostics;

namespace Studio;
public partial class Shell {
    Profiles model;
    SeatProfile Current=>model.Active;
    bool editing;
    int launchMask=Program.RequestedApps;
    // Set by an external edit, even when activation already refreshed the UI.
    bool reviewRequired;
    bool VerifyConnectionProfile(){
        try{
            var fresh=Profiles.Load(dataFolder);
            if(!model.SameSnapshot(fresh)){
                model=fresh;
                reviewRequired=true;
            }
        }catch{
            Restore();Alert("Cannot verify the saved profile. Check profiles.json before connecting.");return false;
        }
        if(!reviewRequired)return true;
        Restore();Go(0);
        var sharing=Current.ShareClipboard?"on":"off";
        Alert($"Profiles changed on another desktop. Review {Current.Name} · {Current.Size} · Clipboard {sharing}. Choose Open or Reconnect again to continue.");
        reviewRequired=false;
        return false;
    }
    bool Reload(bool initial=false){
        try{
            var fresh=Profiles.Load(dataFolder);
            if(model.SameSnapshot(fresh))return false;
            if(!initial&&model.Active!=fresh.Active){reviewRequired=true;launchMask=0;}
            model=fresh;
            return true;
        }catch{Alert("Could not read profiles.json. Your saved file has been left alone.");return false;}
    }
    bool Commit(Profiles change){
        try{
            if(!change.Valid()){Alert("Use a unique name of 1 to 30 characters and a valid account.");return false;}
            model=change.Save(dataFolder,model);reviewRequired=false;launchMask=0;return true;
        }catch(InvalidOperationException){
            Reload();Go(1);Alert("Profiles changed in another window. Review the updated profiles before editing again.");
        }catch{Alert("Could not save profiles. Check access to Local AppData or try again.");}
        return false;
    }
    void Select(int index){
        if(index<0||index>=model.Items.Length){Go(1);Alert("Profiles changed. Choose a profile again.");return;}
        if(!Commit(model with{Selected=index}))return;
        Go(Menu.SelectedIndex);
        if(Program.Child>0||remote)Alert($"Next launch as {(Different(Current.Account)?Current.Account:Environment.UserName)}. Open apps stay signed in.");
    }
    Button? hideBoth;
    void Switcher(){
        Actions.Children.Clear();Avatar.Content=Badge(Current,36);updateLink=null;
        if(Menu.SelectedIndex==0&&!remote){
            updateLink=Secondary("Update available",ShowUpdates);
            updateLink.Margin=new Thickness(0,0,9,0);Actions.Children.Add(updateLink);UpdateControls();
        }
        if(Menu.SelectedIndex is 3 or 4 || Menu.SelectedIndex<0)return;
        if(Menu.SelectedIndex==0&&!remote){
            hideBoth=ActionButton("Hide to tray",HideAll);
            hideBoth.ToolTip="Hide both windows and keep Desktop 2 connected (Ctrl+H)";
            hideBoth.Margin=new Thickness(0,0,9,0);hideBoth.Background=Graphic.Ink("Surface");
            hideBoth.BorderBrush=Graphic.Ink("E1E4EA");
            AutomationProperties.SetAcceleratorKey(hideBoth,"Ctrl+H");
            Actions.Children.Add(hideBoth);
        }else hideBoth=null;
        if(Menu.SelectedIndex!=0)Actions.Children.Add(ProfilePicker());
        var create=ActionButton("+   New profile",()=>Editor(-1),Menu.SelectedIndex!=0);
        if(Menu.SelectedIndex==0){
            create.Background=Graphic.Ink("Surface");create.BorderBrush=Graphic.Ink("Border");
        }else create.Margin=new Thickness(9,0,0,0);
        Actions.Children.Add(create);
    }
    Button ProfilePicker(bool wide=false){
        var picker=new Button();picker.Padding=new Thickness(9,4,9,4);
        picker.Background=Graphic.Ink("Surface");picker.BorderBrush=Graphic.Ink("E9EAEC");
        var line=new DockPanel();
        var label=Text(Current.Name,13,"212328",true);label.MaxWidth=wide?290:143;label.FontSize=wide?15:13;label.Margin=new Thickness(9,0,11,0);
        line.Children.Add(Badge(Current,wide?32:25));
        var arrow=Symbol("\uE70D");arrow.FontSize=11;arrow.Margin=new Thickness(0,2,0,0);DockPanel.SetDock(arrow,Dock.Right);line.Children.Add(arrow);line.Children.Add(label);
        picker.Content=line;
        picker.ToolTip="Switch profile · "+Current.Name;
        if(wide){
            picker.MinHeight=52;picker.HorizontalAlignment=HorizontalAlignment.Stretch;
            picker.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            picker.Background=Graphic.Ink("F5F7FB");picker.BorderBrush=Graphic.Ink("Border");
        }
        AutomationProperties.SetName(picker,"Switch profile, "+Current.Name);
        picker.Click+=(_,_)=>{
            var popup=new ContextMenu{PlacementTarget=picker,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,MinWidth=205,Padding=new Thickness(3)};
            for(int i=0;i<model.Items.Length;i++){
                int index=i;
                var entry=new MenuItem{Header=model.Items[i].Name.Replace("_","__"),IsChecked=index==model.Selected,Icon=Badge(model.Items[i],21),Padding=new Thickness(8)};
                entry.Click+=(_,_)=>Select(index);
                popup.Items.Add(entry);
            }
            popup.Items.Add(new Separator());
            var edit=new MenuItem{Header="Edit selected profile",Padding=new Thickness(8)};
            edit.Click+=(_,_)=>Editor(model.Selected);popup.Items.Add(edit);
            popup.IsOpen=true;
        };
        return picker;
    }
    void ProfileList(){
        Copy("Profiles share Desktop 2. Your selection applies to the next launch.");
        var filter=new TextBox{MinHeight=38,VerticalContentAlignment=VerticalAlignment.Center,MaxLength=64};
        bool searchable=model.Items.Length>=4;
        if(searchable){
            var label=Text("Find a profile",14,"Body",true);
            label.Margin=new Thickness(0,0,14,0);
            var find=new DockPanel{Margin=new Thickness(0,0,0,12)};
            var clear=ActionButton("Clear",()=>{filter.Clear();filter.Focus();});
            clear.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(clear,Dock.Right);
            find.Children.Add(label);find.Children.Add(clear);find.Children.Add(filter);
            AutomationProperties.SetName(filter,"Search by profile, account or app");
            filter.ToolTip="Profile name, Windows account or app";Panel.Children.Add(find);
        }
        var rows=new Border[model.Items.Length];
        foreach(int j in Enumerable.Range(0,model.Items.Length).OrderBy(i=>i==model.Selected?0:1)){
            int i=j;var p=model.Items[i];
            var actions=new StackPanel{Orientation=Orientation.Horizontal};
            if(i!=model.Selected)actions.Children.Add(ActionButton("Select",()=>Select(i),true));
            else actions.Children.Add(Text("\u2713   Selected",13,"214DDF",true));
            var edit=ActionButton("Edit",()=>Editor(i));edit.Margin=new Thickness(12,0,6,0);
            actions.Children.Add(edit);
            if(model.Items.Length>1)actions.Children.Add(IconButton("\uE74D","Delete "+p.Name,()=>{
                if(MessageBox.Show(this,"Saved passwords stay in Settings until forgotten. Remove the profile \u201c"+p.Name+"\u201d? Windows accounts and apps will stay untouched.","Delete profile",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes&&Commit(model.Remove(i)))Go(1);
            }));
            var txt=new StackPanel();txt.Children.Add(Text(p.Name,17,"1A1C20",true));
            var sub=Label(p.Identity+"    ·    "+p.Launch+"    ·    "+p.Size+(p.ShareClipboard?"    ·    Clipboard on":""));sub.Margin=new Thickness(0,4,9,0);txt.Children.Add(sub);
            var row=Pair(txt,actions);
            var avatar=Badge(p,43);avatar.Margin=new Thickness(0,0,16,0);DockPanel.SetDock(avatar,Dock.Left);row.Children.Insert(0,avatar);
            Panel.Children.Add(rows[i]=new Border{Child=row,Margin=new Thickness(0,0,0,9),Padding=new Thickness(17,15,13,15),CornerRadius=new CornerRadius(13),Background=Graphic.Ink(i==model.Selected?"F1F5FF":"F8F8F9")});
        }
        if(searchable){
            var empty=Label("No matching profiles. Try a different name or app.");
            empty.Visibility=Visibility.Collapsed;
            AutomationProperties.SetLiveSetting(empty,AutomationLiveSetting.Polite);
            Panel.Children.Add(empty);
            filter.TextChanged+=(_,_)=>{
                var term=filter.Text.Trim();bool any=false;
                for(int i=0;i<rows.Length;i++){
                    var item=model.Items[i];
                    bool match=(item.Name+" "+item.Identity+" "+item.Launch).Contains(term,StringComparison.OrdinalIgnoreCase);
                    rows[i].Visibility=match?Visibility.Visible:Visibility.Collapsed;
                    any|=match;
                }
                empty.Visibility=any?Visibility.Collapsed:Visibility.Visible;
            };
        }
        Panel.Children.Add(new Border{Height=14});
        TemplateActions();
    }
    void Editor(int index,SeatProfile? draft=null){
        if(index>=model.Items.Length){Go(1);Alert("Profiles changed. Choose a profile again.");return;}
        if(index<0&&model.Items.Length>=24){Alert("You can keep 24 profiles. Remove one before creating another.");return;}
        if(draft!=null){
            string name=draft.Name;
            for(int n=2;model.Items.Any(item=>item.Name.Equals(draft.Name,StringComparison.OrdinalIgnoreCase));n++)
                draft=draft with{Name=name+" "+n};
        }
        Go(1);editing=true;Actions.Children.Clear();Panel.Children.Clear();
        TitleBlock.Text=index<0?"New profile":"Edit profile";
        var p=index<0?draft??new SeatProfile("","",model.Items.Length%6,Current.Width,Current.Hardware,3):model.Items[index];
        int color=p.Color,width=p.Width;
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition());
        var left=new StackPanel{Margin=new Thickness(0,0,24,0)};var right=new StackPanel{Margin=new Thickness(24,0,0,0)};
        grid.Children.Add(left);grid.Children.Add(right);Grid.SetColumn(right,1);
        Panel.Children.Add(grid);
        TextBox Field(string name,string value,int length){
            var heading=Label(name,"Sub");heading.Margin=new Thickness(0,0,0,9);left.Children.Add(heading);
            var t=new TextBox{Text=value,FontSize=15,Padding=new Thickness(11,9,11,9),MaxLength=length,BorderBrush=Graphic.Ink("CDD1D8"),Background=Graphic.Ink("FBFBFC")};
            AutomationProperties.SetName(t,name);left.Children.Add(t);return t;
        }
        var username=Field("Profile name",p.Name,30);
        var swatches=new WrapPanel{Margin=new Thickness(0,15,0,22)};
        string[] tones={"396AFF","E16D11","0F9864","9750CE","CB4888","33667D"};
        string[] colors={"Blue","Orange","Green","Purple","Pink","Slate"};
        for(int j=0;j<6;j++){
            int i=j;
            var chip=new RadioButton{GroupName="Color",Margin=new Thickness(0,2,12,3),IsChecked=i==p.Color,Style=(Style)FindResource("Swatch"),Background=Graphic.Ink(tones[i]),ToolTip=colors[i],VerticalContentAlignment=VerticalAlignment.Center};
            AutomationProperties.SetName(chip,colors[i]);chip.Checked+=(_,_)=>color=i;swatches.Children.Add(chip);
        }
        left.Children.Add(swatches);
        left.Children.Add(Label("Windows account (optional)","Sub"));
        var account=AddAccountPicker(left,p.Account);
        right.Children.Add(Label("Launch in Desktop 2","Sub"));
        CheckBox Box(string text,bool check){
            var item=new CheckBox{Content=text,IsChecked=check,Margin=new Thickness(0,15,0,0),VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(7,0,0,0)};
            right.Children.Add(item);return item;
        }
        var game=Box("Roblox  /  Bee Swarm Simulator",(p.Apps&1)!=0);
        var macro=Box("Revolution Macro",(p.Apps&2)!=0);
        var resolution=Label("Display size","Sub");resolution.Margin=new Thickness(0,26,0,0);right.Children.Add(resolution);
        foreach(int w in Options.Sizes){
            var r=new RadioButton{Content=$"{w} \u00d7 {w*9/16}",GroupName="ProfileSize",IsChecked=w==width,Margin=new Thickness(0,12,0,0),Padding=new Thickness(7,0,0,0),VerticalContentAlignment=VerticalAlignment.Center};
            if(w==1280)r.Content+="  ·  Below AI Gather minimum";
            if(w==1920)r.Content+="  ·  AI Gather recommended";
            r.Checked+=(_,_)=>width=w;right.Children.Add(r);
        }
        var hw=Box("Request hardware acceleration",p.Hardware);
        var clipboard=Box("Share clipboard with Desktop 2",p.ShareClipboard);
        var warning=Label("On reconnect, both desktops can read shared clipboard data.");
        warning.Margin=new Thickness(0,5,0,0);right.Children.Add(warning);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var save=ActionButton(index<0?"Create and select":"Save and select",()=>{
            if(!account.TryGet(out string name))return;
            var edited=new SeatProfile(username.Text.Trim(),name,color,width,hw.IsChecked==true,(game.IsChecked==true?1:0)+(macro.IsChecked==true?2:0),clipboard.IsChecked==true);
            if(edited.Name.Length==0){Alert("Enter a profile name.");username.Focus();return;}
            if(edited.Apps==0){Alert("Choose at least one app to launch.");return;}
            if(model.Items.Length>=24&&index<0){Alert("You can keep up to 24 profiles. Remove one before creating another.");return;}
            if(Commit(model.Update(index,edited))){Go(1);Alert("Saved. Next launch as "+(Different(edited.Account)?edited.Account:Environment.UserName)+". Display changes apply on reconnect.");}
        },true);
        buttons.Children.Add(save);var cancel=ActionButton("Cancel",()=>{Reload();Go(1);});cancel.Margin=new Thickness(10,0,0,0);buttons.Children.Add(cancel);
        ShowActions(buttons);
        if(IsVisible){username.Focus();username.SelectAll();}
    }
}
