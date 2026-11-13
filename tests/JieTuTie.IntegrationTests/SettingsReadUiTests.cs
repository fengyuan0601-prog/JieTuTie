using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;

internal static partial class Program
{
    private const string SettingsSizeWarning="设置文件超过 256 KiB，当前使用默认选项。原文件未改动，请在设置中检查或选择其他位置。";
    private static void SetConfigurationFeedback(App app,string message,bool needsAttention)
    {
        typeof(App).GetProperty("ConfigStatus")!.SetValue(app,message);
        typeof(App).GetProperty("ConfigNeedsAttention")!.SetValue(app,needsAttention);
    }
    private static void RunSettingsReadResource(App app,string path)
    {
        string previous=app.ConfigStatus;bool attention=app.ConfigNeedsAttention;SetConfigurationFeedback(app,SettingsSizeWarning,true);
        try{RunHomeResourceProbe(app,path);}finally{SetConfigurationFeedback(app,previous,attention);}
    }
    private static void TestSettingsReadUi(App app)
    {
        bool Same(Settings a,Settings b)=>a.Theme==b.Theme&&a.CaptureKey==b.CaptureKey&&a.PinKey==b.PinKey&&a.ToggleKey==b.ToggleKey;
        string root=Path.Combine(@"E:\Codex\Temp","JieTuTie-settings-ui-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        string large=Path.Combine(root,"large.json");File.WriteAllText(large,new string(' ',SettingsStorage.MaxJsonFileBytes)+"{}",new UTF8Encoding(false));
        bool rejected=false;try{SettingsValidation.ReadFile(large);}catch(InvalidDataException){rejected=true;}
        Check(rejected&&new FileInfo(large).Length==SettingsStorage.MaxJsonFileBytes+2,"Settings load rejects an oversized file before parsing and leaves its bytes intact");
        string normal=Path.Combine(root,"normal.json");File.WriteAllText(normal,"{\"Theme\":\"深色\",\"CaptureKey\":\"Alt+Ctrl+A\"}",Encoding.Unicode);var loaded=SettingsValidation.ReadFile(normal);
        Check(loaded.Theme=="深色"&&loaded.CaptureKey=="Ctrl+Alt+A","Bounded settings file loading retains BOM decoding and hotkey normalization");
        var safe=SettingsValidation.LoadFile(large);
        Check(Same(safe.Value,new Settings())&&safe.Warning==SettingsSizeWarning,"The actual startup loading policy returns defaults and a precise size warning without overwriting the oversized file");
        var success=SettingsValidation.LoadFile(normal);
        Check(Same(success.Value,loaded)&&success.Warning==null,"The startup loading policy preserves a valid file without a warning");
        string missing=Path.Combine(root,"missing.json");var absent=SettingsValidation.LoadFile(missing);
        Check(Same(absent.Value,new Settings())&&absent.Warning==null&&!File.Exists(missing),"Missing configuration uses defaults without creating a file or a false error");
        string malformed=Path.Combine(root,"malformed.json");File.WriteAllText(malformed,"{invalid");var invalid=SettingsValidation.LoadFile(malformed);
        Check(Same(invalid.Value,new Settings())&&invalid.Warning?.Contains("原文件未改动")==true&&File.ReadAllText(malformed)=="{invalid","Malformed JSON returns actionable fallback while preserving the original bytes");
        using(var held=new FileStream(normal,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){var unavailable=SettingsValidation.LoadFile(normal);Check(Same(unavailable.Value,new Settings())&&unavailable.Warning?.Contains("无法读取")==true,"Temporarily unreadable configuration uses the same bounded default policy");}
        bool textRejected=false;try{SettingsValidation.ParseJson(new string(' ',SettingsStorage.MaxJsonFileBytes)+"{}");}catch(FormatException){textRejected=true;}
        Check(textRejected,"Direct JSON settings entry also refuses oversized text before deserialization");
        var longKey=SettingsValidation.Check(new Settings{CaptureKey=new string('A',SettingsValidation.MaxGestureLength+1)});
        Check(!longKey.IsValid&&longKey.Errors["capture"].Contains("128"),"Overlong programmatic shortcut values receive a bounded field-specific error");
        var oldOcr=app.Ocr;string oldStatus=app.ConfigStatus;bool oldAttention=app.ConfigNeedsAttention;using var ocr=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,ocr);
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
                SetConfigurationFeedback(app,SettingsSizeWarning,true);
                var home=new HomeWindow();var settings=new SettingsWindow(false);
                try
                {
                    ArrangeContent(home,640,560);
                    var warning=LogicalDescendants(home).OfType<Border>().Single(b=>AutomationProperties.GetName(b)=="设置需要检查");
                    var repair=LogicalDescendants(warning).OfType<Button>().Single();var detail=LogicalDescendants(warning).OfType<TextBlock>().Single(t=>t.Text==SettingsSizeWarning);
                    var point=repair.TranslatePoint(new Point(0,0),(UIElement)home.Content);
                    Check(repair.IsEnabled&&AutomationProperties.GetName(repair).Contains("修复")&&point.X>=0&&point.Y>=0&&point.X+repair.ActualWidth<=640&&point.Y+repair.ActualHeight<=560,theme+" compact configuration recovery action remains visible, named and enabled");
                    Check(detail.TextWrapping==TextWrapping.Wrap&&detail.ActualWidth>100&&detail.DesiredSize.Width<=warning.ActualWidth,theme+" configuration warning wraps within the card instead of widening the page");
                    var title=LogicalDescendants(warning).OfType<TextBlock>().Single(t=>t.Text=="设置需要检查");
                    Check(ConfiguredContrast(((SolidColorBrush)title.Foreground).Color,((SolidColorBrush)warning.Background).Color)>=4.5,theme+" configuration warning title retains readable contrast on its tinted surface");
                    var fields=Field<Dictionary<string,TextBox>>(settings,"shortcutFields");
                    Check(fields.Values.All(f=>f.MaxLength==SettingsValidation.MaxGestureLength)&&new WindowInteropHelper(home).Handle==IntPtr.Zero&&new WindowInteropHelper(settings).Handle==IntPtr.Zero,theme+" shortcut controls enforce the same input cap without native windows");
                }
                finally{home.Close();settings.Close();}
                SetConfigurationFeedback(app,"",false);var clean=new HomeWindow();try{Check(!LogicalDescendants(clean).OfType<Border>().Any(b=>AutomationProperties.GetName(b)=="设置需要检查"),theme+" normal home does not display a configuration warning");}finally{clean.Close();}
            }
        }
        finally{SetConfigurationFeedback(app,oldStatus,oldAttention);typeof(App).GetProperty("Ocr")!.SetValue(app,oldOcr);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
    }
}
