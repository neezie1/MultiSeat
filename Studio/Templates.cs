using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

// Deliberately separate wire format from private profile storage.
internal record SeatTemplate(int Format,int Color,int Width,bool Hardware,int Apps){
    internal static string Encode(SeatProfile p)=>JsonSerializer.Serialize(new SeatTemplate(1,p.Color,p.Width,p.Hardware,p.Apps));
    internal static SeatProfile Read(Stream input){
        Span<byte> bytes=stackalloc byte[2049];
        int count=input.ReadAtLeast(bytes,bytes.Length,false);
        if(count==0||count>2048)throw new InvalidDataException();
        var item=JsonSerializer.Deserialize<SeatTemplate>(bytes[..count],new JsonSerializerOptions{
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,AllowDuplicateProperties=false,
            RespectRequiredConstructorParameters=true,MaxDepth=2
        });
        if(item is not {Format:1})throw new InvalidDataException();
        var draft=new SeatProfile("Imported profile","",item.Color,item.Width,item.Hardware,item.Apps);
        if(!draft.Valid())throw new InvalidDataException();
        return draft;
    }
}
public partial class Shell {
    void TemplateActions(){
        var actions=new WrapPanel();
        void Add(string name,Action onClick){
            var button=Secondary(name,onClick);
            button.Margin=new Thickness(0,0,8,10);
            actions.Children.Add(button);
        }
        Add("Duplicate selected",()=>Editor(-1,Current with{Name="Profile copy",ShareClipboard=false}));
        Add("Export selected",()=>SaveLocal("MultiSeat-template.json","MultiSeat template|*.json",SeatTemplate.Encode(Current)));
        Add("Import template",()=>{
            var picker=new Microsoft.Win32.OpenFileDialog{Title="Review a MultiSeat template",Filter="MultiSeat template|*.json",CheckFileExists=true};
            if(picker.ShowDialog(this)!=true)return;
            try{
                using var f=File.OpenRead(picker.FileName);
                var draft=SeatTemplate.Read(f);
                Editor(-1,draft);
            }catch(Exception){Alert("Choose a valid MultiSeat template under 2 KB. Your profiles are unchanged.");}
        });
        Panel.Children.Add(actions);
        Copy("Templates leave out accounts and passwords. Review imported settings before saving.");
    }
}
