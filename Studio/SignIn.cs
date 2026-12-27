using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
namespace Studio;

// Only local, enabled, ordinary users qualify. Recheck just before starting the fixed launcher.
internal record LocalAccount(string Name,string Sid){
    [StructLayout(LayoutKind.Sequential)] struct User23 {public nint name,full,comment; public uint flags; public nint sid;}
    [StructLayout(LayoutKind.Sequential)] struct User1 {public nint name,password; public uint age,privilege;}
    [DllImport("netapi32.dll",CharSet=CharSet.Unicode)] static extern int NetUserGetInfo(nint server,string name,int level,out nint data);
    [DllImport("netapi32.dll")] static extern int NetApiBufferFree(nint data);
    static T Query<T>(string name,int level) where T:struct{
        var code=NetUserGetInfo(0,name,level,out var data);
        if(code!=0)throw new Win32Exception(code);
        try{return Marshal.PtrToStructure<T>(data);}
        finally{NetApiBufferFree(data);}
    }
    internal static bool Eligible(uint flags,uint privilege,int linked)=>
        (flags&0x212)==0x200&&privilege==1&&linked==0;
    internal static LocalAccount? Check(string name,out string problem){
        problem="Enter a local Windows username, without a domain or email address.";
        if(!Shell.AccountOK(name))return null;
        try{
            var status=NetUserGetInfo(0,name,23,out var p);
            if(status!=0){
                problem=status==2221?"Account not found. Create it in Windows or check the spelling.":"Windows could not verify that account.";
                return null;
            }
            try{
                var info=Marshal.PtrToStructure<User23>(p);
                var sid=new SecurityIdentifier(info.sid);
                using var current=WindowsIdentity.GetCurrent();
                if(current.User==null||sid.Equals(current.User)){problem="This is your current sign-in. Choose This account instead.";return null;}
                problem="Choose an enabled standard local account with a password.";
                if(!Eligible(info.flags,Query<User1>(name,1).privilege,Query<int>(name,24)))return null;
                string canonical=Marshal.PtrToStringUni(info.name)??"";
                if(!canonical.Equals(name,StringComparison.OrdinalIgnoreCase))return null;
                problem="";
                return new(canonical,sid.Value);
            }finally{NetApiBufferFree(p);}
        }catch(SystemException){
            problem="Windows could not verify a standard local account. Check Other users.";return null;
        }
    }
}

// A separate DPAPI blob per Windows SID. No plaintext file, password string or command-line secret.
internal sealed class SignIns(string folder,bool desktop=false){
    string Prefix=>desktop?"desktop-signin-":"signin-";
    string Key(string sid)=>Prefix+new SecurityIdentifier(sid).Value+".dat";
    internal string FileFor(string sid)=>Path.Combine(folder,Key(sid));
    byte[] Purpose(string sid)=>Encoding.UTF8.GetBytes((desktop?"MultiSeat / local child desktop / 1 / ":"MultiSeat / local launcher / 1 / ")+sid);
    void CheckFolder(){
        if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new IOException();
    }
    internal bool Exists(string sid)=>File.Exists(FileFor(sid));
    internal bool Any(){
        try{return Directory.Exists(folder)&&Directory.EnumerateFiles(folder,Prefix+"S-*.dat").Any();}
        catch{return false;}
    }
    // A failed, cancelled or interrupted connection must not silently submit
    // the same secret on every launch. This file contains only a random ID.
    string Pending(string sid)=>FileFor(sid)+".pending";
    internal bool Paused(string sid)=>desktop&&File.Exists(Pending(sid));
    internal Guid BeginDesktopAttempt(string sid){
        if(!desktop||!Exists(sid))throw new InvalidOperationException();
        CheckFolder();
        Guid id=Guid.NewGuid();
        using var stream=new FileStream(Pending(sid),FileMode.CreateNew,FileAccess.Write,FileShare.None);
        stream.Write(id.ToByteArray());
        return id;
    }
    internal void Connected(string sid,Guid attempt){
        if(!desktop||attempt==Guid.Empty)return;
        CheckFolder();
        var f=new FileInfo(Pending(sid));
        if(!f.Exists||f.Length!=16||f.Attributes.HasFlag(FileAttributes.ReparsePoint))return;
        if(new Guid(File.ReadAllBytes(f.FullName))==attempt)File.Delete(f.FullName);
    }
    internal void Forget(string sid){
        if(!Directory.Exists(folder))return;
        CheckFolder();File.Delete(FileFor(sid));
        if(desktop)File.Delete(Pending(sid));
    }
    internal void ForgetAll(){
        if(!Directory.Exists(folder))return;
        CheckFolder();
        foreach(var f in Directory.EnumerateFiles(folder,Prefix+"S-*.dat*")){
            string name=Path.GetFileName(f);
            if(desktop&&name.EndsWith(".pending",StringComparison.Ordinal))name=name[..^8];
            if(!name.EndsWith(".dat",StringComparison.Ordinal))continue;
            string id=Path.GetFileNameWithoutExtension(name)[Prefix.Length..];
            if(System.Text.RegularExpressions.Regex.IsMatch(id,@"^S-\d+(-\d+)+$"))File.Delete(f);
        }
    }
    internal void Save(string sid,SecureString password){
        if(password.Length is <1 or >256)throw new ArgumentException();
        Directory.CreateDirectory(folder);CheckFolder();
        string target=FileFor(sid),temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        var bytes=new byte[password.Length*2];
        nint ptr=Marshal.SecureStringToGlobalAllocUnicode(password);
        byte[] encrypted;
        try{
            Marshal.Copy(ptr,bytes,0,bytes.Length);
            encrypted=ProtectedData.Protect(bytes,Purpose(sid),DataProtectionScope.CurrentUser);
        }finally{CryptographicOperations.ZeroMemory(bytes);Marshal.ZeroFreeGlobalAllocUnicode(ptr);}
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))stream.Write(encrypted);
            File.Move(temp,target,true);
            if(desktop)File.Delete(Pending(sid));
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal SecureString Open(string sid){
        CheckFolder();
        var f=new FileInfo(FileFor(sid));
        if(!f.Exists||f.Length is <1 or >16384||f.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(f.FullName),Purpose(sid),DataProtectionScope.CurrentUser);
        var password=new SecureString();
        try{
            if(bytes.Length is <2 or >512||bytes.Length%2!=0)throw new InvalidDataException();
            for(int i=0;i<bytes.Length;i+=2)password.AppendChar(BitConverter.ToChar(bytes,i));
            password.MakeReadOnly();return password;
        }catch{password.Dispose();throw;}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
}

public partial class Shell {
    readonly SignIns signIns;
    PasswordBox? entry;
    bool authenticating;
    void ClearEntry(){entry?.Clear();entry=null;}
    SignIns DesktopPasswords=>new(dataFolder,desktop:true);
    internal static string DesktopSid(){
        using var identity=WindowsIdentity.GetCurrent();
        return identity.User?.Value??throw new InvalidOperationException();
    }
    void DesktopPasswordSettings(){
        if(remote)return;
        var store=DesktopPasswords;
        var sid=DesktopSid();
        bool exists=store.Exists(sid);
        var buttons=new WrapPanel();
        var edit=Secondary(exists?"Replace":"Save password",()=>EditDesktopPassword(sid,exists));
        buttons.Children.Add(edit);
        if(exists){
            var forget=Secondary("Forget",()=>{
                if(!Confirm("Forget Desktop 2 password?","Future connections will use Windows sign-in. Your current session stays open."))return;
                try{store.Forget(sid);Go(3);Alert("Desktop 2 password removed.");}
                catch{Alert("Couldn’t remove the saved password.");}
            });
            forget.Margin=new Thickness(8,0,0,0);buttons.Children.Add(forget);
        }
        Row("\uE7F4","Desktop 2 sign-in",Environment.UserName+(exists&&store.Paused(sid)?
            " · Paused after an unfinished connection. Replace the password to try again.":exists?
            " · Saved on this PC. Anyone using your unlocked account can connect.":" · Optional. Use your Windows password if the viewer asks each time."),buttons);
    }
    void EditDesktopPassword(string sid,bool replacing){
        if(remote||authenticating)return;
        ClearEntry();
        Panel.Children.Clear();ResetActions();
        Copy("Desktop 2 sign-in",true);
        Copy("Windows account  ·  "+Environment.UserName);
        Copy("Use your Windows password, not your PIN. Windows protects it for this user on this PC. Anyone using your unlocked account can connect.");
        var field=entry=new PasswordBox{MaxLength=256,Width=320,HorizontalAlignment=HorizontalAlignment.Left,
            Padding=new Thickness(10,8,10,8),Margin=new Thickness(0,10,0,12)};
        AutomationProperties.SetName(field,"Desktop 2 Windows password");
        Panel.Children.Add(field);
        var buttons=new WrapPanel();
        var save=ActionButton(replacing?"Replace password":"Save password",()=>{
            if(!production||remote||field!=entry||sid!=DesktopSid())return;
            using var password=field.SecurePassword;
            field.Clear();
            if(password.Length==0){Alert("Enter your Windows password first.");return;}
            try{
                DesktopPasswords.Save(sid,password);
                Go(3);Alert("Saved for the next Desktop 2 connection. Windows may still ask you to sign in.");
            }catch{Alert("Couldn’t save the password. Check access to AppData.");}
        },true);
        save.IsEnabled=false;
        field.PasswordChanged+=(_,_)=>{using var p=field.SecurePassword;save.IsEnabled=p.Length!=0;};
        buttons.Children.Add(save);
        var cancel=Secondary("Cancel",()=>Go(3));cancel.Margin=new Thickness(8,0,0,0);
        buttons.Children.Add(cancel);Panel.Children.Add(buttons);
        if(production)field.Focus();
    }
    void PasswordSettings(){
        DesktopPasswordSettings();
        bool saved=signIns.Any();
        var forget=ActionButton("Forget all",()=>{
            if(!production||!Confirm("Forget saved sign-ins?","Remove saved app passwords? Your Desktop 2 connection password stays saved. Running apps will stay open."))return;
            try{signIns.ForgetAll();Go(3);Alert("Saved sign-ins removed.");}
            catch{Alert("Windows could not remove all saved sign-ins.");}
        });
        forget.IsEnabled=saved;
        Row("\uE72E","Saved app sign-ins",saved?"For launching apps on Desktop 2 only.":"No separate app passwords saved.",forget);
    }
    void AccountLauncher(string name,int mask){
        var account=LocalAccount.Check(name,out string issue);
        if(account==null){Copy(issue);Panel.Children.Add(ActionButton("Edit profile",()=>Editor(model.Selected)));return;}
        bool saved=signIns.Exists(account.Sid);
        bool reuse=saved;
        Copy("Windows sign-in for "+account.Name,true);
        var remember=new CheckBox{Content="Remember this password for the app launcher only",Padding=new Thickness(6,0,0,0),Margin=new Thickness(0,12,0,7)};
        PasswordBox? field=null;
        if(!reuse){
            Panel.Children.Add(Label("Windows password for "+name,"Sub"));
            entry=field=new PasswordBox{Width=342,MaxLength=256,Padding=new Thickness(12,9,12,9),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,8,0,0)};
            AutomationProperties.SetName(field,"Windows password for "+name);
            Panel.Children.Add(field);Panel.Children.Add(remember);
            Copy("Use the Windows password for "+account.Name+". Saved sign-ins can be reused by anyone on this unlocked PC.");
        }else Copy("A sign-in is saved for this account. Anyone using your unlocked desktop can launch it.");
        var actions=new WrapPanel();
        var open=ActionButton(reuse?"Use saved sign-in":"Open launcher",()=>SignIn(account,mask,field,remember.IsChecked==true),true);
        if(field!=null)field.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;SignIn(account,mask,field,remember.IsChecked==true);}};
        actions.Children.Add(open);
        void Other(string label,Action task){
            var b=ActionButton(label,task);b.Margin=new Thickness(8,0,0,0);actions.Children.Add(b);
        }
        if(saved)Other("Forget password",()=>{
            if(!production||!Confirm("Forget password?","Forget this sign-in for all profiles using "+name+"?"))return;
            try{signIns.Forget(account.Sid);Go(2);}catch{Alert("Could not remove the saved password.");}
        });
        Other("Use Windows RunAs",()=>{field?.Clear();RunAs(name,mask);});
        Panel.Children.Add(actions);
    }
    internal static ProcessStartInfo LauncherStart(LocalAccount user,SecureString password,int mask,string exe){
        if(mask is <1 or >3||!AccountOK(user.Name)||!ValidLocal(exe,"MultiSeat.exe"))throw new InvalidOperationException();
        var start=new ProcessStartInfo(exe){UserName=user.Name,Domain=Environment.MachineName,
            Password=password,UseShellExecute=false,LoadUserProfile=true,WorkingDirectory=Environment.SystemDirectory};
        start.ArgumentList.Add("--signed-in-apps");start.ArgumentList.Add(mask.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return start;
    }
    async void SignIn(LocalAccount user,int mask,PasswordBox? field,bool remember){
        if(authenticating||!production||!Program.Remote||!remote||Program.Admin||field!=entry)return;
        if(!SameLaunchProfile(model)){field?.Clear();Alert("Profile changed. Reopen Launch apps.");return;}
        if(LocalAccount.Check(user.Name,out var issue)!=user){Alert(issue==""?"Account changed. Reopen Launch apps.":issue);return;}
        authenticating=true;Root.IsEnabled=Menu.IsEnabled=Actions.IsEnabled=false;
        try{
            using var pass=field==null?signIns.Open(user.Sid):field.SecurePassword;
            field?.Clear();
            if(pass.Length==0){Alert("Enter the Windows password.");return;}
            var start=LauncherStart(user,pass,mask,AppUpdates.StablePath);
            Alert("Opening the launcher…");
            await Task.Run(()=>{using var process=Process.Start(start)??throw new InvalidOperationException();});
            if(remember&&field!=null&&LocalAccount.Check(user.Name,out _)==user){
                try{signIns.Save(user.Sid,pass);}
                catch{Alert("Launcher opened. Windows could not save the password.");return;}
            }
            Go(2);Alert("Check the new MultiSeat window for "+user.Name+". If already open, select it on the taskbar.");
        }catch(Win32Exception e){
            Alert(e.NativeErrorCode switch{
                1326=>"Windows rejected the sign-in. Check the password. If it changed, forget the saved password.",
                5 or 2 or 3=>"Check that both accounts can read the extracted MultiSeat folder. Try Program Files.",
                1058=>"Windows Secondary Logon is disabled. Ask the PC administrator for help.",
                _=>$"Windows could not start the launcher (error {e.NativeErrorCode}). Check the local account."});
        }catch{Alert("Could not open the launcher. Forget the saved password or try Windows RunAs.");}
        finally{authenticating=false;Root.IsEnabled=Menu.IsEnabled=Actions.IsEnabled=true;}
    }
}
