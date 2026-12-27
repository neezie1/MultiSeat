using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

// Data exists only for a user-requested run. No periodic process enumeration.
internal sealed record UsageSample(DateTime When,double Seconds,double? Cpu,double? FreeGiB,
    double? ViewerCpu,double? GameCpu,double? MacroCpu,double? Frames,double? ViewerMiB,double? GameMiB,double? MacroMiB){
    internal readonly record struct Counter(int Id,long Start,long Ticks,long Bytes);
    // Keep process identity in memory only. Reports contain measurements, never PIDs.
    readonly record struct Identity(int Id,long Start);
    Identity[]? gameIdentity,macroIdentity;
    internal double? LowestFreeGiB {get;private init;}
    static Identity[]? StableGroup(Counter[]? before,Counter[]? after){
        if(before==null||after==null||before.Length!=after.Length)return null;
        var ids=new Identity[before.Length];
        for(int i=0;i<before.Length;i++){
            var a=before[i];var b=after[i];
            if(a.Id!=b.Id||a.Start!=b.Start||a.Ticks<0||b.Ticks<a.Ticks)return null;
            ids[i]=new(a.Id,a.Start);
        }
        return ids;
    }
    internal string? CompareWarning(UsageSample other){
        if(gameIdentity==null||macroIdentity==null||other.gameIdentity==null||other.macroIdentity==null)
            return "An app changed or could not be measured. Repeat with the same apps running.";
        if(!gameIdentity.SequenceEqual(other.gameIdentity)||!macroIdentity.SequenceEqual(other.macroIdentity))
            return "Different apps or restarts detected between tests. Repeat the comparison.";
        if(Math.Abs((When-other.When).TotalMinutes)>5)
            return "These samples are over five minutes apart. Run Compare both for a fresh pair.";
        return null;
    }
    static Counter Read(Process process)=>new(process.Id,process.StartTime.ToFileTimeUtc(),process.TotalProcessorTime.Ticks,
        process.PrivateMemorySize64);

    static Counter[]? ReadGroup(string name,int session){
        Process[] processes=[];
        try{
            processes=Process.GetProcessesByName(name);
            return processes.Where(p=>p.SessionId==session).Select(Read).OrderBy(p=>p.Id).ToArray();
        }catch(Exception e) when(e is InvalidOperationException or Win32Exception or UnauthorizedAccessException or NotSupportedException){
            // Missing permission, PID turnover or a process in the middle of exiting.
            return null;
        }finally{foreach(var p in processes)p.Dispose();}
    }

    internal static double? Load(Counter[]? before,Counter[]? after,double seconds,int cores){
        if(before is not {Length:>0}||after==null||before.Length!=after.Length||
           !double.IsFinite(seconds)||seconds<=0||cores<1)return null;
        double ticks=0;
        for(int i=0;i<before.Length;i++){
            var a=before[i];var b=after[i];
            if(a.Id!=b.Id||a.Start!=b.Start||a.Ticks<0||b.Ticks<a.Ticks)return null;
            ticks+=b.Ticks-a.Ticks;
        }
        return Math.Min(100,100*ticks/TimeSpan.TicksPerSecond/seconds/cores);
    }
    static double? MiB(Counter[]? counts)=>counts is {Length:>0}?counts.Sum(c=>(double)c.Bytes)/1048576:null;
    internal const int Duration=15;
    internal static async Task<UsageSample> Measure(int session,Func<bool> valid,IProgress<int>? progress,CancellationToken token){
        void Check(){
            token.ThrowIfCancellationRequested();
            if(session<=0||session!=Program.Child||!valid())throw new OperationCanceledException();
        }
        Check();
        FrameCounter? stream=null;
        try{
            try{stream=new FrameCounter(session);}
            catch(Exception e) when(e is InvalidOperationException or DllNotFoundException or EntryPointNotFoundException){}
            // Ignore the first interval so switching views does not skew the result.
            await Task.Delay(1300,token).ConfigureAwait(false);Check();
            using var me=Process.GetCurrentProcess();
            var stats=new Readings();
            var game=ReadGroup("RobloxPlayerBeta",session);
            var macro=ReadGroup("RevolutionMacro",session);
            double sum=0,ram=0,minimum=double.PositiveInfinity;
            int available=0;
            try{stream?.BeginSample();}
            catch(InvalidOperationException){stream?.Dispose();stream=null;}
            var start=DateTime.Now;
            stats.Sample();
            var viewer=Read(me);
            var watch=Stopwatch.StartNew();
            for(int i=1;i<=Duration;i++){
                await Task.Delay(1000,token).ConfigureAwait(false);Check();
                stats.Sample();
                if(stats.Capacity>0){
                    double free=stats.Capacity-stats.Used;
                    minimum=Math.Min(minimum,free);ram+=free;available++;
                }
                if(stream!=null){
                    try{sum+=stream.NextSample();}
                    catch(InvalidOperationException){stream.Dispose();stream=null;}
                }
                progress?.Report(i);
            }
            me.Refresh();
            var last=Read(me);
            var elapsed=watch.Elapsed.TotalSeconds;
            if(elapsed>Duration+4)throw new TimeoutException();
            var gameAfter=ReadGroup("RobloxPlayerBeta",session);
            var macroAfter=ReadGroup("RevolutionMacro",session);
            Check();
            int cores=Environment.ProcessorCount;
            return new UsageSample(start,elapsed,stats.Samples.Count==Duration?stats.Samples.Average():null,
                available>0?ram/available:null,Load([viewer],[last],elapsed,cores),
                Load(game,gameAfter,elapsed,cores),Load(macro,macroAfter,elapsed,cores),
                stream!=null?sum/Duration:null,MiB([last]),MiB(gameAfter),MiB(macroAfter)){
                    gameIdentity=StableGroup(game,gameAfter),macroIdentity=StableGroup(macro,macroAfter),
                    LowestFreeGiB=available>0?minimum:null
                };
        }finally{stream?.Dispose();}
    }
    internal static bool SelfTest(){
        Counter[] a=[new(3,1,0,100),new(9,2,300,200)];
        Counter[] b=[new(3,1,20000000,200),new(9,2,10000300,400)];
        if(Load(a,b,10,6)!=5||Load(a,a,2,6)!=0||Load(a,b,0,2)!=null||Load(a,b,10,0)!=null||
           Load(a,null,10,6)!=null||Load([],[],10,6)!=null||Load(a,[b[0]],10,6)!=null||Load(b,a,10,6)!=null||
           Load(a,[b[0],b[1] with{Start=77}],10,6)!=null||Load(a,[b[0],b[1] with{Id=22}],10,6)!=null)return false;
        var row=new UsageSample(DateTime.Today,15,10,3,1,2,3,30,20,100,200){
            gameIdentity=StableGroup(a,b),macroIdentity=StableGroup([],[])
        };
        if(row.CompareWarning(row with{When=row.When.AddSeconds(18)})!=null||
           row.CompareWarning(row with{When=row.When.AddMinutes(6)})==null||
           row.CompareWarning(row with{gameIdentity=StableGroup([],[])})==null||
           row.CompareWarning(row with{macroIdentity=StableGroup(null,[])})==null||
           row.CompareWarning(row with{gameIdentity=StableGroup(b,a)})==null||
           row.CompareWarning(row with{gameIdentity=StableGroup(a,[a[0],a[1] with{Start=12}])})==null||
           row.CompareWarning(row with{gameIdentity=StableGroup([a[1]],[b[1]])})==null)return false;
        using var stop=new CancellationTokenSource();
        stop.Cancel();
        try{Measure(0,()=>true,null,stop.Token).GetAwaiter().GetResult();return false;}
        catch(OperationCanceledException){return true;}
    }
}
