using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

// Query only the local child. Never treat a missing or stale counter as zero FPS.
sealed class FrameCounter : IDisposable {
    [DllImport("wtsapi32.dll",ExactSpelling=true)]
    static extern bool WTSQuerySessionInformationW(nint server,int session,int kind,out nint data,out int length);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(nint data);
    [DllImport("pdh.dll",ExactSpelling=true)] static extern uint PdhOpenQueryW(nint source,nuint tag,out nint query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint PdhAddEnglishCounterW(nint query,string path,nuint tag,out nint counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterValue(nint counter,uint format,nint type,out Value result);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(nint query);
    [StructLayout(LayoutKind.Sequential)] struct Value { public uint Status; public double Number; }
    nint query,counter;
    readonly int session;
    static string Instance(int session){
        if(session<=0||session!=Program.Child||!WTSQuerySessionInformationW(0,session,6,out var ptr,out int bytes))
            throw new InvalidOperationException();
        try{
            var name=bytes>2?Marshal.PtrToStringUni(ptr):null;
            if(string.IsNullOrWhiteSpace(name)||name.Length>128||name.IndexOfAny(new[]{'(',')','*','\\','/'})>=0)
                throw new InvalidOperationException();
            return name.Replace('#',' ');
        }finally{WTSFreeMemory(ptr);}
    }
    internal FrameCounter(int id){
        session=id;
        var path=@"\RemoteFX Graphics("+Instance(id)+@")\Output Frames/Second";
        if(PdhOpenQueryW(0,0,out query)!=0)throw new InvalidOperationException();
        if(PdhAddEnglishCounterW(query,path,0,out counter)!=0){Dispose();throw new InvalidOperationException();}
    }
    void Collect(){
        if(query==0||session!=Program.Child||PdhCollectQueryData(query)!=0)throw new InvalidOperationException();
    }
    internal void BeginSample()=>Collect();
    internal double NextSample(){
        Collect();
        if(PdhGetFormattedCounterValue(counter,0x200,0,out var v)!=0||v.Status>1||
            !double.IsFinite(v.Number)||v.Number<0)throw new InvalidOperationException();
        return v.Number;
    }
    internal async Task<double> Read(CancellationToken stop){
        // Discard the transition interval, then measure three complete seconds.
        await Task.Delay(1100,stop);
        Collect();
        double total=0;
        for(int i=0;i<3;i++){
            await Task.Delay(1000,stop);
            total+=NextSample();
        }
        return total/3;
    }
    public void Dispose(){if(query!=0){PdhCloseQuery(query);query=0;}}
    internal static bool Reduced(double open,double hidden,double restored)=>
        double.IsFinite(open)&&double.IsFinite(hidden)&&double.IsFinite(restored)&&
        open>=8&&restored>=Math.Max(8,open*0.7)&&hidden>=0&&hidden<=Math.Min(open,restored)*0.5;
}
