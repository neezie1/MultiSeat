using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Studio;

internal static class DesktopAccounts {
    [DllImport("netapi32.dll",ExactSpelling=true)]
    static extern int NetUserEnum(nint server,uint level,uint filter,out nint buffer,
        uint preferredSize,out uint read,out uint total,ref uint resume);
    [DllImport("netapi32.dll")] static extern int NetApiBufferFree(nint buffer);

    // Local SAM only. Level zero returns a single name pointer per user.
    internal static string[] Read(){
        const int moreData=234;
        const uint normalAccounts=2;
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        uint resume=0;
        while(true){
            int result=NetUserEnum(0,0,normalAccounts,out var buffer,uint.MaxValue,out var count,out _,ref resume);
            try{
                if(result!=0&&result!=moreData)throw new Win32Exception(result);
                for(int i=0;i<count;i++){
                    var name=Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer,checked(i*IntPtr.Size)));
                    if(name!=null&&LocalAccount.Check(name,out _) is {} user)names.Add(user.Name);
                }
                if(result==0)return names.OrderBy(name=>name,StringComparer.OrdinalIgnoreCase).ToArray();
                if(count==0)throw new Win32Exception(result);
            }finally{if(buffer!=0)NetApiBufferFree(buffer);}
        }
    }
    internal record Choice(string Name,string Caption,bool Available=true);
    internal static List<Choice> Options(string current,string selected,IEnumerable<string> local){
        var choices=new List<Choice>{new("",current+"  ·  Current account")};
        foreach(var name in local)
            if(!current.Equals(name,StringComparison.OrdinalIgnoreCase))
                choices.Add(new(name,name+"  ·  Local account"));
        // Never turn an unavailable saved account into a current-user launch.
        if(!choices.Any(c=>c.Name.Equals(selected,StringComparison.OrdinalIgnoreCase)))
            choices.Add(new(selected,selected+"  ·  Unavailable",false));
        return choices;
    }
    internal static bool CheckPicker(){
        var basic=Options("Current","",[]);
        var active=Options("Current","player",["Current","Player","Desk 2"]);
        var lost=Options("Current","Player",["Desk 2"]);
        var restored=Options("Current","Player",["Desk 2","Player"]);
        return basic.Count==1&&basic[0].Name==""&&basic[0].Caption.Contains("Current")&&
            active.Count==3&&active[1].Name=="Player"&&active.All(item=>item.Available)&&
            lost[^1].Name=="Player"&&!lost[^1].Available&&restored[^1].Available&&restored[^1].Name=="Player";
    }
}

public partial class Shell {
    sealed class AccountPicker(ComboBox box,TextBlock feedback) {
        internal bool TryGet(out string name){
            name="";
            if(box.SelectedItem is DesktopAccounts.Choice choice){
                if(choice.Name=="")return true;
                if(!choice.Available){
                    feedback.Text="Choose another account or refresh the list.";
                    box.Focus();
                    return false;
                }
                if(LocalAccount.Check(choice.Name,out var problem) is {} account){
                    name=account.Name;
                    return true;
                }
                feedback.Text=problem;
            }else feedback.Text="Select an account.";
            box.Focus();
            return false;
        }
    }
    AccountPicker AddAccountPicker(StackPanel parent,string initial,Action<string>? changed=null){
        var combo=new ComboBox{
            SelectedValuePath="Name",DisplayMemberPath="Caption",MinHeight=42,MaxDropDownHeight=260,
            VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(12,7,12,7),
            IsSynchronizedWithCurrentItem=false
        };
        AutomationProperties.SetName(combo,"Windows account for apps");
        var feedback=Label("");
        feedback.Margin=new Thickness(0,8,0,0);
        AutomationProperties.SetLiveSetting(feedback,AutomationLiveSetting.Polite);
        bool creating=false;
        void Describe(){
            if(combo.SelectedItem is not DesktopAccounts.Choice option)return;
            changed?.Invoke(!option.Available?"Unavailable":option.Name==""?Environment.UserName:option.Name);
            feedback.Text=!option.Available?"Choose another account or refresh the list.":
                option.Name==""?"Uses your installed apps and saved sign-ins.":"Apps run as "+option.Name+". Desktop 2 stays signed in as "+Environment.UserName+".";
        }
        void Populate(IEnumerable<string> accounts){
            string selected=combo.SelectedValue as string??(Different(initial)?initial:"");
            var items=DesktopAccounts.Options(Environment.UserName,selected,accounts);
            combo.ItemsSource=items;
            combo.SelectedItem=items.First(item=>item.Name.Equals(selected,StringComparison.OrdinalIgnoreCase));
            Describe();
        }
        combo.SelectionChanged+=(_,_)=>Describe();
        Populate([]);
        int version=0;
        async void RefreshList(){
            if(!production)return;
            int request=++version;
            feedback.Text="Checking local accounts…";
            string[] local;
            try{local=await Task.Run(DesktopAccounts.Read);}
            catch(SystemException){
                if(request==version)feedback.Text="Couldn’t load local accounts. Try Refresh.";
                return;
            }
            if(request!=version||!combo.IsLoaded)return;
            Populate(local);
            if(creating){
                creating=false;
                feedback.Text="Select your new account above. Refresh if it’s missing.";
            }
        }
        void OnReturn(object? sender,EventArgs e){if(creating)RefreshList();}
        combo.Loaded+=(_,_)=>{Activated+=OnReturn;RefreshList();};
        combo.Unloaded+=(_,_)=>{Activated-=OnReturn;version++;};
        var refresh=ActionButton("Refresh",RefreshList);
        refresh.Margin=new Thickness(8,0,0,0);
        AutomationProperties.SetName(refresh,"Refresh Windows accounts");
        var create=Secondary("+ Create New Desktop Account",()=>{
            creating=true;
            feedback.Text="In Windows, add a standard local user with a password. Return here to select it.";
            Link("ms-settings:otherusers");
        });
        create.ToolTip="Opens Other users in Windows Settings. Add a standard local account with a password.";
        create.Margin=new Thickness(0,10,0,0);
        parent.Children.Add(Pair(combo,refresh));parent.Children.Add(feedback);parent.Children.Add(create);
        return new(combo,feedback);
    }
}
