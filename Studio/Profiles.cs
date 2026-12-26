using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Text.Json.Serialization;
namespace Studio;

record SeatProfile(string Name,string Account,int Color,int Width,bool Hardware,int Apps,bool ShareClipboard=false) {
    public bool Valid()=>!string.IsNullOrWhiteSpace(Name)&&Name.Length<=30&&Name==Name.Trim()&&
        !Name.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)&&
        Account!=null&&(Account==""||Shell.AccountOK(Account))&&
        Color>=0&&Color<6&&Options.Sizes.Contains(Width)&&Apps is >=1 and <=3;
    [JsonIgnore] public string Identity=>Account==""?Environment.UserName+"  ·  Current":Account;
    [JsonIgnore] public string Launch=>Apps switch {1=>"Roblox",2=>"Revolution",_=>"Roblox + Revolution"};
    [JsonIgnore] public string Size=>$"{Width} \u00d7 {Width*9/16}";
}
record Profiles(int Selected,SeatProfile[] Items,string Version){
    [JsonIgnore] public SeatProfile Active=>Items[Selected];
    public static Profiles Default(Options opt)=>new(0,[new("My desktop","",0,opt.Width,opt.Hardware,3)],"");
    public bool Valid()=>Items is {Length:>0 and <=24} && Selected>=0 && Selected<Items.Length &&
        Items.All(p=>p!=null&&p.Valid()) && Items.Select(p=>p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==Items.Length;
    public Profiles Update(int index,SeatProfile p){
        if(index<0)return this with{Selected=Items.Length,Items=[..Items,p]};
        var list=Items.ToArray();list[index]=p;
        return this with{Selected=index,Items=list};
    }
    public Profiles Remove(int i){
        if(i<0||i>=Items.Length||Items.Length==1)throw new InvalidOperationException();
        return this with{Selected=Selected==i?0:Selected>i?Selected-1:Selected,Items=Items.Where((_,k)=>k!=i).ToArray()};
    }
    internal static string FileName(string dir)=>Path.Combine(dir,"profiles.json");
    internal bool SameSnapshot(Profiles other)=>Version==other.Version&&Selected==other.Selected&&Items.SequenceEqual(other.Items);
    static readonly JsonSerializerOptions Strict=new(){AllowDuplicateProperties=false};
    public static Profiles Load(string dir){
        var f=new FileInfo(FileName(dir));
        if(!f.Exists)return Default(Options.Load(dir));
        if(f.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
        // Hold one bounded snapshot while the other desktop replaces the file.
        using var stream=new FileStream(f.FullName,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        if(stream.Length is 0 or >65536)throw new InvalidDataException();
        var data=JsonSerializer.Deserialize<Profiles>(stream,Strict);
        if(data==null||!Guid.TryParseExact(data.Version,"N",out _)||!data.Valid())throw new InvalidDataException();
        return data;
    }
    public Profiles Save(string dir,Profiles? expected=null){
        if(!Valid())throw new InvalidDataException();
        Directory.CreateDirectory(dir);
        if(File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        using var guard=new FileStream(Path.Combine(dir,"profiles.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose);
        var disk=Load(dir);
        if(disk.Version!=Version||(expected!=null&&!disk.SameSnapshot(expected)))
            throw new InvalidOperationException("Stale profile list");
        var model=this with{Version=Guid.NewGuid().ToString("N")};
        string tmp=Path.Combine(dir,model.Version+".tmp");
        try{
            using(var s=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))JsonSerializer.Serialize(s,model);
            // Replace permits existing snapshot readers to finish on the old file.
            if(Version.Length==0)File.Move(tmp,FileName(dir));
            else File.Replace(tmp,FileName(dir),null);
            return model;
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}

