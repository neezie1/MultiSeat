using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Studio;

// One process snapshot covers both apps. Never use a cached status to launch or sign out.
internal sealed class AppPresence : IDisposable {
    // Synchronisation only. These handles cannot read memory or control processes.
    [DllImport("kernel32.dll")]
    static extern SafeWaitHandle OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll")]
    static extern uint WaitForSingleObject(SafeWaitHandle handle,uint milliseconds);
    readonly object gate=new();
    SafeWaitHandle? game,macro;
    int tracked;
    bool disposed;
    internal static bool Alive(SafeWaitHandle? handle)=>
        handle is {IsClosed:false,IsInvalid:false}&&WaitForSingleObject(handle,0)==258; // WAIT_TIMEOUT
    internal int? Read(int id){
        lock(gate){
            if(disposed||id<=0)return null;
            if(tracked==id&&Alive(game)&&Alive(macro))return 3;
            Release();
            var mask=Snapshot(id,out var gamePid,out var macroPid);
            if(mask==3){
                game=OpenProcess(0x00100000,false,gamePid);
                macro=OpenProcess(0x00100000,false,macroPid);
                if(Alive(game)&&Alive(macro)&&ProcessIdToSessionId(gamePid,out var first)&&
                   ProcessIdToSessionId(macroPid,out var second)&&first==id&&second==id)tracked=id;
                else Release();
            }
            return mask;
        }
    }
    void Release(){
        game?.Dispose();macro?.Dispose();
        game=null;macro=null;tracked=0;
    }
    public void Dispose(){lock(gate){disposed=true;Release();}}

    [InlineArray(260)] struct NameBuffer { private ushort element; }
    [StructLayout(LayoutKind.Sequential)]
    struct Entry {
        public uint Size,Usage,Pid;
        public nuint Heap;
        public uint Module,Threads,Parent;
        public int Priority;
        public uint Flags;
        public NameBuffer Name;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags,uint pid);
    [DllImport("kernel32.dll",ExactSpelling=true,SetLastError=true)]
    static extern bool Process32FirstW(SafeFileHandle snapshot,ref Entry entry);
    [DllImport("kernel32.dll",ExactSpelling=true,SetLastError=true)]
    static extern bool Process32NextW(SafeFileHandle snapshot,ref Entry entry);
    [DllImport("kernel32.dll")]
    static extern bool ProcessIdToSessionId(uint pid,out int session);
    internal static int AppBit(ReadOnlySpan<char> name){
        if(name.Equals("RobloxPlayerBeta.exe",StringComparison.OrdinalIgnoreCase))return 1;
        if(name.Equals("RevolutionMacro.exe",StringComparison.OrdinalIgnoreCase))return 2;
        return 0;
    }
    internal static int? Snapshot(int id)=>Snapshot(id,out _,out _);
    static int? Snapshot(int id,out uint gamePid,out uint macroPid){
        gamePid=macroPid=0;
        if(id<=0)return null;
        using var snapshot=CreateToolhelp32Snapshot(2,0);
        Entry item=new(){Size=(uint)Unsafe.SizeOf<Entry>()};
        if(snapshot.IsInvalid||!Process32FirstW(snapshot,ref item))return null;
        int result=0,uncertain=0;
        do {
            ReadOnlySpan<ushort> name=item.Name;
            int end=name.IndexOf((ushort)0);
            if(end<=0)continue;
            int bit=AppBit(MemoryMarshal.Cast<ushort,char>(name[..end]));
            if(bit==0||(result&bit)!=0)continue;
            if(!ProcessIdToSessionId(item.Pid,out int session)){uncertain|=bit;continue;}
            if(session==id){
                result|=bit;
                if(bit==1)gamePid=item.Pid;else macroPid=item.Pid;
            }
            if(result==3)return result;
        }while(Process32NextW(snapshot,ref item));
        // ERROR_NO_MORE_FILES is normal completion. A failed lookup is never an exit.
        return Marshal.GetLastPInvokeError()==18&&(uncertain&~result)==0?result:null;
    }
}
