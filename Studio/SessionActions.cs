using System;
using System.Runtime.InteropServices;

namespace Studio;

internal static class SessionActions {
    [DllImport("wtsapi32.dll",SetLastError=true)]
    static extern bool WTSLogoffSession(nint server,int session,bool wait);
    [DllImport("wtsapi32.dll",SetLastError=true)]
    static extern bool WTSQuerySessionInformationW(nint server,int session,int kind,out nint data,out int length);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(nint data);
    [DllImport("kernel32.dll")] static extern uint WTSGetActiveConsoleSessionId();

    internal static int State(int id){
        if(id<1||!WTSQuerySessionInformationW(0,id,8,out var p,out var length))return -1;
        try{return length>=4?Marshal.ReadInt32(p):-1;}finally{WTSFreeMemory(p);}
    }
    internal static bool Allowed(int target,int currentChild,int processSession,uint console,bool remote,int state)=>
        !remote && target>0 && target==currentChild && target!=processSession && target!=console &&
        processSession==console && state is 0 or 4;
    internal static bool CanSignOut(int id)=>Allowed(id,Program.Child,Program.Session,WTSGetActiveConsoleSessionId(),Program.Remote,State(id));
    // Called only after explicit confirmation. Never accept a session ID on the command line.
    internal static int SignOut(int id){
        if(!CanSignOut(id)||id!=Program.Child)return -1;
        return WTSLogoffSession(0,id,false)?0:Math.Max(1,Marshal.GetLastWin32Error());
    }
}
