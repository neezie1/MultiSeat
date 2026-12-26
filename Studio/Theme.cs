using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;

namespace Studio;

// Each WPF dispatcher owns its own brush instances. Only application keys enter this cache.
internal static class AppPalette {
    [ThreadStatic] static Dictionary<string,SolidColorBrush>? colors;
    [ThreadStatic] static bool dark;
    internal static bool IsDark=>dark;
    internal static string Hex(string key)=>key switch {
        "Sidebar"=>dark?"16171B":"F2F3F5",
        "SelectedRow"=>dark?"262B3B":"E2E7FC",
        "SelectedText"=>dark?"B2C2FF":"2845AF",
        "Chart"=>dark?"96A8FF":"435BE0",
        "Canvas"=>dark?"111216":"F9FAFB",
        "Surface"=>dark?"1B1D22":"FFFFFF",
        "SessionSurface"=>dark?"192943":"F6F9FF",
        "Heading"=>dark?"F2F3F6":"1B1D24",
        "Body"=>dark?"B7BCC9":"555D6B",
        "Text"=>dark?"EEF3FC":"212228",
        "Button"=>dark?"292C33":"EDF1F7",
        "Accent"=>dark?"485FD7":"374FC9",
        "Border"=>dark?"30333B":"E2E5EA",
        "Focus"=>dark?"95CBFF":"2665CA",
        "Hover"=>dark?"687F9F":"8BA4CD",
        "Selection"=>dark?"414652":"30333D",
        "Field"=>dark?"13151B":"FFFFFF",
        "FieldLine"=>dark?"484C59":"ABBACC",
        "Nav"=>dark?"C6CAD4":"454B57",
        "NavHover"=>dark?"25282F":"E6EAF1",
        "Note"=>dark?"282F44":"E1EAFE",
        "NoteText"=>dark?"DCF0FF":"123075",
        _ when !dark=>key,
        "16171A" or "19191C" or "122144" or "182035" or "172641" or "1A1C20" or
        "202126" or "212328" or "24252B"=>"EEF0F5",
        "475975" or "505D73" or "515967" or "525B67" or "565C69" or "5B606B" or
        "646A76" or "656974" or "656B77" or "696E77"=>"B7BCC9",
        "E1E4EA" or "E2E3E6" or "E3E9F1" or "E9EAEC" or "E1E8ED" or "EEF0F2" or
        "DBE4F1" or "ECEDEF"=>"30333B",
        "CEDCF3"=>"394F71",
        "EFF1F5" or "F0F1F4" or "F2F3F5" or "E7EBEC"=>"2B2F37",
        "F5F7FB" or "F6F8FB" or "F6F8FC" or "F8F8F9" or "F8FAFD"=>"22252D",
        "FBFBFC"=>"13151B",
        "AEBBCE" or "CDD1D8"=>"484C59",
        "143B90" or "18396B" or "21438C"=>"CFE3FF",
        "164DB8" or "1D4BBC" or "1E51E5" or "2054BF" or "214DC5" or "214DDF" or
        "224BD2" or "234CC0" or "2350AD" or "254CAD" or "284999" or "2859DD"=>"ABBCFF",
        "285AD4"=>"82ADFF",
        "DCE8FF" or "DEE8FD" or "E1ECFF" or "E5EEFF" or "EAF1FF" or "ECF2FF"=>"273154",
        "EEF4FF" or "EFF4FF" or "EFF5FF" or "F1F5FF"=>"252B43",
        "00603B" or "056243" or "096542" or "11805A" or "167F50"=>"7DE7BC",
        "CFF3E5" or "DEF7ED" or "DFF6ED" or "E5F7EF"=>"183F39",
        "874108" or "894317" or "993F08" or "C34E0A" or "B05416"=>"FFC383",
        "FFEAD8" or "FFF1DB"=>"4C3626",
        "932E29" or "A2271C"=>"FFABA5",
        "FDEAE8"=>"4F272D",
        "498AFE"=>"5888E8","E5F2FF"=>"283E68","ADFFFFFF"=>"3DA8C9FF",
        "1746F6"=>"7EC2FF","91CFFF"=>"3666DE","203151"=>"33558E",
        _=>key
    };
    internal static Brush BrushFor(string key){
        colors??=new(StringComparer.Ordinal);
        if(!colors.TryGetValue(key,out var value))
            colors[key]=value=new SolidColorBrush(Graphic.ColorOf(Hex(key)));
        return value;
    }
    internal static void Set(bool enabled){
        if(dark==enabled)return;
        dark=enabled;
        if(colors!=null)foreach(var pair in colors)pair.Value.Color=Graphic.ColorOf(Hex(pair.Key));
    }
}

public partial class Shell {
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    string ThemeFile=>Path.Combine(dataFolder,"theme.json");
    bool ReadTheme(){
        try{
            var f=new FileInfo(ThemeFile);
            return f.Exists&&f.Length<=32&&!f.Attributes.HasFlag(FileAttributes.ReparsePoint)
                &&File.ReadAllText(f.FullName).Trim()=="true";
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException){return false;}
    }
    void WriteTheme(bool dark){
        Directory.CreateDirectory(dataFolder);
        if(File.GetAttributes(dataFolder).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        var temp=Path.Combine(dataFolder,Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                stream.Write(dark?"true"u8:"false"u8);
            File.Move(temp,ThemeFile,true);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    void InitTheme(){
        SourceInitialized+=(_,_)=>TintCaption();
        SetAppearance(ReadTheme());
        if(production)Activated+=(_,_)=>{
            var saved=ReadTheme();
            if(saved!=AppPalette.IsDark)SetAppearance(saved);
        };
    }
    void TintCaption(){
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))return;
        var handle=new WindowInteropHelper(this).Handle;
        if(handle==IntPtr.Zero)return;
        int value=AppPalette.IsDark?1:0;
        DwmSetWindowAttribute(handle,20,ref value,sizeof(int));
    }
    void SetAppearance(bool dark){
        AppPalette.Set(dark);
        // DynamicResource updates don't recreate controls or discard edits.
        foreach(var key in new[]{"Sidebar","SelectedText","SelectedRow","Canvas","Surface","Heading","Body","Text","Button","Accent","Border","Focus","Hover",
            "Selection","Field","FieldLine","Nav","NavHover","Note","NoteText"}){
            var b=new SolidColorBrush(Graphic.ColorOf(AppPalette.Hex(key)));
            b.Freeze();
            Resources["Ui"+key]=b;
        }
        SideActions();
        var caption=dark?"Switch to light mode":"Switch to dark mode";
        ThemeButton.ToolTip=caption;
        AutomationProperties.SetName(ThemeButton,caption);
        plot?.Recolor();
        meter.InvalidateVisual();
        TintCaption();
    }
    void ChangeTheme(object sender,RoutedEventArgs args){
        var next=!AppPalette.IsDark;
        SetAppearance(next);
        try{WriteTheme(next);}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){
            Alert("Theme changed for this window. Windows could not save the preference.");
        }
    }
    void ResetTheme(){
        if(File.Exists(ThemeFile)){
            if(File.GetAttributes(dataFolder).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
            File.Delete(ThemeFile);
        }
        SetAppearance(false);
    }
    internal bool CheckTheme(){
        if(production||File.Exists(ThemeFile))return false;
        var original=AppPalette.IsDark;
        var label=Graphic.Ink("172641");
        var field=new System.Windows.Controls.TextBox{Text="Draft"};
        Panel.Children.Add(field);
        try{
            SetAppearance(true);
            WriteTheme(true);
            if(!ReadTheme()||!Panel.Children.Contains(field)||field.Text!="Draft"||label!=Graphic.Ink("172641")
                ||((SolidColorBrush)label).Color!=Graphic.ColorOf("EEF0F5"))return false;
            WriteTheme(false);
            if(ReadTheme())return false;
            File.WriteAllText(ThemeFile,"invalid");
            if(ReadTheme())return false;
            ResetTheme();
            return !File.Exists(ThemeFile)&&!AppPalette.IsDark&&((SolidColorBrush)label).Color==Graphic.ColorOf("172641");
        }finally{File.Delete(ThemeFile);Panel.Children.Remove(field);SetAppearance(original);}
    }
}
