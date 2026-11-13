using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using JieTuTie;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void TestSettingsFeedback(App app)
    {
        var oldSettings=app.Settings;var oldOcr=app.Ocr;string oldPath=app.ConfigPath,oldStatus=app.ConfigStatus;
        bool oldAttention=app.ConfigNeedsAttention,oldRemembered=Field<bool>(app,"configLocationRemembered");
        var oldLocationWarning=FieldOrNull(app,"configLocationWarning");
        string root=Path.Combine(@"E:\Codex\Temp","JieTuTie-settings-feedback-tests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        string target=Path.Combine(root,"settings.json"),record=Path.Combine(AppContext.BaseDirectory,"settings-location.json");
        bool ownsRecord=false;using var ocr=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,ocr);
        try
        {
            Check(FieldOrNull(app,"hotkeys")==null,"Settings feedback tests cannot change actual registered hotkeys");
            Set(app,"configLocationWarning",null);
            typeof(App).GetProperty("ConfigPath")!.SetValue(app,target);Set(app,"configLocationRemembered",true);
            File.WriteAllText(target,"{\"Theme\":\"浅色\"}");SetConfigurationFeedback(app,SettingsSizeWarning,true);
            bool failed=false;using(var held=new FileStream(target,FileMode.Open,FileAccess.ReadWrite,FileShare.None))try{app.SaveSettings(target,false,new Settings());}catch(IOException){failed=true;}
            Check(failed&&app.ConfigNeedsAttention&&app.ConfigStatus==SettingsSizeWarning&&File.ReadAllText(target)=="{\"Theme\":\"浅色\"}","A failed repair save retains the original warning and existing configuration bytes");
            app.SaveSettings(target,false,new Settings());string savedStatus=app.ConfigStatus;
            Check(!app.ConfigNeedsAttention&&savedStatus.Contains("已保存在当前")&&SettingsValidation.ReadFile(target).CaptureKey=="Ctrl+Alt+A","Successful persistence clears the actual previous warning while keeping readable save feedback");
            app.SaveSettings(Path.Combine(root,"session.json"),false,new Settings());string sessionStatus=app.ConfigStatus;
            Check(!app.ConfigNeedsAttention&&sessionStatus.Contains("本次进程"),"Choosing a session-only location deliberately is informative rather than a configuration failure");
            try
            {
                using var held=new FileStream(record,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);ownsRecord=true;held.WriteByte(123);
                app.SaveSettings(Path.Combine(root,"unremembered.json"),true,new Settings());
            }
            finally{if(ownsRecord){File.Delete(record);ownsRecord=false;}}
            string warningStatus=app.ConfigStatus;
            Check(app.ConfigNeedsAttention&&warningStatus.Contains("无法记录新位置")&&File.Exists(app.ConfigPath),"A real isolated remembered-location write failure retains actionable warning severity after the settings file was saved");
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
                SetConfigurationFeedback(app,savedStatus,false);var saved=new HomeWindow();try
                {
                    ArrangeContent(saved,640,560);var all=LogicalDescendants(saved).ToArray();
                    Check(!all.OfType<Border>().Any(b=>AutomationProperties.GetName(b)=="设置需要检查")&&all.OfType<TextBlock>().Count(t=>t.Text==savedStatus)==1&&new WindowInteropHelper(saved).Handle==IntPtr.Zero,theme+" actual successful-save feedback appears once without a false repair card or native window");
                }
                finally{saved.Close();}
                SetConfigurationFeedback(app,sessionStatus,false);var session=new HomeWindow();try
                {
                    ArrangeContent(session,640,560);var all=LogicalDescendants(session).ToArray();var text=all.OfType<TextBlock>().Single(t=>t.Text==sessionStatus);
                    Check(!all.OfType<Border>().Any(b=>AutomationProperties.GetName(b)=="设置需要检查")&&text.TextWrapping==TextWrapping.Wrap&&text.ActualWidth<=576&&((SolidColorBrush)text.Foreground).Color==((SolidColorBrush)Application.Current.Resources["Muted"]).Color&&new WindowInteropHelper(session).Handle==IntPtr.Zero,theme+" session-only feedback wraps in the quiet status area using the shared secondary color");
                }
                finally{session.Close();}
                SetConfigurationFeedback(app,warningStatus,true);var warning=new HomeWindow();try
                {
                    ArrangeContent(warning,640,560);var all=LogicalDescendants(warning).ToArray();var card=all.OfType<Border>().Single(b=>AutomationProperties.GetName(b)=="设置需要检查");
                    Check(LogicalDescendants(card).OfType<Button>().Single().IsEnabled&&all.OfType<TextBlock>().Count(t=>t.Text==warningStatus)==1&&new WindowInteropHelper(warning).Handle==IntPtr.Zero,theme+" a genuine remembered-location failure still exposes one enabled repair card without duplicated feedback");
                }
                finally{warning.Close();}
            }
            app.SaveSettings(app.ConfigPath,false,new Settings());
            Check(app.ConfigNeedsAttention&&app.ConfigStatus==warningStatus&&!File.Exists(record),"An ordinary settings save cannot clear a remembered-location warning while that record remains unrepaired");
            ownsRecord=true;app.SaveSettings(app.ConfigPath,true,new Settings());
            Check(!app.ConfigNeedsAttention&&app.ConfigStatus.Contains("已保存在当前")&&File.Exists(record),"Explicitly repairing the remembered location clears its warning only after the actual location record is saved");
        }
        finally
        {
            if(ownsRecord)File.Delete(record);
            typeof(App).GetProperty("Settings")!.SetValue(app,oldSettings);typeof(App).GetProperty("Ocr")!.SetValue(app,oldOcr);typeof(App).GetProperty("ConfigPath")!.SetValue(app,oldPath);
            SetConfigurationFeedback(app,oldStatus,oldAttention);Set(app,"configLocationRemembered",oldRemembered);Set(app,"configLocationWarning",oldLocationWarning);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
        }
    }
}
