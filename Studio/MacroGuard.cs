using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Studio;

// Revolution's WebView2 data is shared across sessions of one Windows user.
// Only compare SIDs. Do not close processes or read another user's files.
internal static class MacroGuard {
    [DllImport("kernel32.dll", EntryPoint="OpenProcess")]
    static extern SafeProcessHandle QueryProcess(uint access,bool inherit,int id);
    [DllImport("advapi32.dll")]
    static extern bool OpenProcessToken(SafeProcessHandle process,uint access,out SafeAccessTokenHandle token);

    internal static bool SameUser(int pid,SecurityIdentifier user)=>OwnerMatches(pid,user)==true;
    internal static bool? OwnerMatches(int pid,SecurityIdentifier user){
        using var process=QueryProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if(process.IsInvalid||!OpenProcessToken(process,8,out var token))return null; // TOKEN_QUERY
        using(token){
            using var owner=new WindowsIdentity(token.DangerousGetHandle());
            return owner.User==user;
        }
    }

    internal static bool Conflict(int session){
        using var me=WindowsIdentity.GetCurrent();
        if(me.User is not {} user)return false;
        bool conflict=false;
        foreach(var p in Process.GetProcessesByName("RevolutionMacro")){
            using(p)try{
                if(!conflict&&p.SessionId>0&&p.SessionId!=session)
                    conflict=SameUser(p.Id,user);
            }catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception
                or ArgumentException or System.Security.SecurityException or UnauthorizedAccessException){
                // A process can exit or be inaccessible during inspection.
            }
        }
        return conflict;
    }
}
