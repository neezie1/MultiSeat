using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using static Studio.ConnectionResult;

namespace Studio;

internal static class StressChecks {
    internal static int Health(){
        var h=new ConnectionHealth();
        if(h.Observe(0,0,-1,0)!=Waiting||h.Observe(3999,0,-1,0)!=Waiting||
           h.Observe(4000,0,-1,0)!=Ended||h.Observe(89999,2,-1,0)!=Waiting||
           h.Observe(90000,2,-1,0)!=TimedOut||h.Observe(90000,1,4,0)!=Ready)return 81;
        for(long i=0;i<10000;i++){
            long t=90001+i*10000;
            if(h.Observe(t,1,-1,4)!=Retry||h.Observe(t+4999,2,4,4)!=Retry||
               h.Observe(t+5000,1,4,4)!=Ready)return 82;
        }
        if(h.Observe(200000000,1,0,4)!=Retry||h.Observe(200005000,1,0,4)!=Unverified||
           h.Observe(200005100,1,7,4)!=Changed||h.Observe(200005200,0,-1,4)!=Ended)return 83;
        for(int mask=0;mask<16;mask++)
        foreach(int id in new[]{-1,0,4,7}){
            bool B(int bit)=>(mask&(1<<bit))!=0;
            bool allowed=Shell.MatchesViewer(B(0),B(1),B(2),B(3),id,4);
            if(allowed!=(!B(0)||(mask==3&&id==4)))return 84;
        }
        return 0;
    }
    // Independent per-app reference model, compared with the two-bit monitor.
    static int Alerts(){
        var random=new Random(181);
        var device=new AppWatch();
        int last=0;
        int[] misses={-1,-1};
        for(int n=0;n<100000;n++){
            int id=random.Next(12)==0?random.Next(0,4):last;
            int? mask=random.Next(9)==0?null:random.Next(4);
            int expected=0;
            if(id!=last||id==0)Array.Fill(misses,-1);
            last=id;
            for(int j=0;j<2&&id>0;j++){
                if(mask==null){if(misses[j]>0)misses[j]=0;continue;}
                if((mask.Value&(1<<j))!=0)misses[j]=0;
                else if(misses[j]>=0&&++misses[j]==2){expected|=1<<j;misses[j]=-1;}
            }
            if(device.Sample(id,mask)!=expected)return 85;
        }
        return 0;
    }
    static int Files(string root){
        var initial=Profiles.Default(new Options());
        for(int i=1;i<24;i++)initial=initial.Update(-1,initial.Active with{Name="Seat "+i});
        if(!initial.Valid()||initial.Update(-1,initial.Active with{Name="Extra"}).Valid())return 86;
        var book=initial.Save(root);
        string name=Profiles.FileName(root);
        for(int n=0;n<64;n++){
            var baseVersion=book;
            int wins=0;
            Parallel.For(0,4,i=>{
                try{
                    (baseVersion with{Selected=i}).Save(root);
                    Interlocked.Increment(ref wins);
                }catch(InvalidOperationException){}
                catch(IOException){}
                catch(UnauthorizedAccessException){}
            });
            book=Profiles.Load(root);
            if(wins!=1||book.Version==baseVersion.Version||book.Selected>=4||book.Items.Length!=24)return 87;
        }
        string json=File.ReadAllText(name);
        foreach(var damaged in new[]{"null","{}",json[..^1],new string(' ',65537),
            json.Insert(1,"\"Selected\":0,"),json.Replace("Seat 12","Seat 11"),
            json.Replace("\"Width\":1280","\"Width\":1299"),json.Replace(book.Version,"bad")}){
            File.WriteAllText(name,damaged);
            try{Profiles.Load(root);return 88;}catch(Exception ex) when(ex is InvalidDataException or JsonException){}
            try{book.Save(root);return 89;}catch(Exception ex) when(ex is InvalidDataException or JsonException){}
            if(File.ReadAllText(name)!=damaged)return 90;
        }
        File.WriteAllText(name,json);
        var altered=book.Update(book.Selected,book.Active with{ShareClipboard=true});
        File.WriteAllText(name,JsonSerializer.Serialize(altered));
        try{book.Save(root,book);return 94;}catch(InvalidOperationException){}
        if(!Profiles.Load(root).SameSnapshot(altered))return 95;
        File.WriteAllText(name,json);
        using(var reader=new FileStream(name,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
            var next=(book with{Selected=7}).Save(root);
            var old=JsonSerializer.Deserialize<Profiles>(reader);
            if(old==null||!old.SameSnapshot(book)||!Profiles.Load(root).SameSnapshot(next))return 91;
        }
        return Directory.EnumerateFiles(root).Count()==1?0:92;
    }
    internal static int Run(){
        string? root=null;
        try{
            var result=Health();if(result!=0)return result;
            result=Alerts();if(result!=0)return result;
            root=Directory.CreateTempSubdirectory("MultiSeatStress-").FullName;
            result=Files(root);
            File.Delete(Profiles.FileName(root));
            Directory.Delete(root);
            root=null;
            return result;
        }catch{return 93;}
        finally{
            if(root!=null)try{File.Delete(Profiles.FileName(root));Directory.Delete(root);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
