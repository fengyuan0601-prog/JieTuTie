using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void RenderSettingsFeedbackEvidence(App app,string directory)
    {
        Directory.CreateDirectory(directory);string root=Path.Combine(@"E:\Codex\Temp","JieTuTie-settings-feedback-render-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var oldSettings=app.Settings;var oldOcr=app.Ocr;string oldPath=app.ConfigPath,oldStatus=app.ConfigStatus;
        bool oldAttention=app.ConfigNeedsAttention,oldRemembered=Field<bool>(app,"configLocationRemembered");
        var oldLocationWarning=FieldOrNull(app,"configLocationWarning");
        using var ocr=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,ocr);var rows=new List<object>();
        try
        {
            string target=Path.Combine(root,"settings.json");typeof(App).GetProperty("ConfigPath")!.SetValue(app,target);Set(app,"configLocationRemembered",true);Set(app,"configLocationWarning",null);
            app.SaveSettings(target,false,new Settings());string saved=app.ConfigStatus;
            app.SaveSettings(Path.Combine(root,"session.json"),false,new Settings());string session=app.ConfigStatus;
            foreach(string theme in new[]{"浅色","深色"})foreach(var item in new[]{(Name:"saved",Message:saved),(Name:"session",Message:session)})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});SetConfigurationFeedback(app,item.Message,false);
                var home=new HomeWindow();try
                {
                    const int width=640,height=560;ArrangeContent(home,width,height);
                    string name="home-settings-"+item.Name+"-"+(theme=="浅色"?"light":"dark")+".png";
                    var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,width,height));
                    var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(background);bitmap.Render((Visual)home.Content);
                    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(directory,name)))encoder.Save(file);
                    rows.Add(new{name,theme,width,height,nativeWindowAbsent=new WindowInteropHelper(home).Handle==IntPtr.Zero});Console.WriteLine("Rendered own settings save feedback: "+name);
                }
                finally{home.Close();}
            }
        }
        finally
        {
            typeof(App).GetProperty("Settings")!.SetValue(app,oldSettings);typeof(App).GetProperty("Ocr")!.SetValue(app,oldOcr);typeof(App).GetProperty("ConfigPath")!.SetValue(app,oldPath);
            SetConfigurationFeedback(app,oldStatus,oldAttention);Set(app,"configLocationRemembered",oldRemembered);Set(app,"configLocationWarning",oldLocationWarning);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
        }
        File.WriteAllText(Path.Combine(directory,"SCOPE.json"),JsonSerializer.Serialize(new{scope="Own never-shown 96 DPI WPF home content after two actual App.SaveSettings calls into isolated E: files. Observes successful and deliberately session-only states. No App.Start/Run/Show, native window, real chooser, hotkey, registry, clipboard, desktop capture or input; not actual GUI or complete visual acceptance.",windowsShown=false,clipboardAccessed=false,desktopCapturePerformed=false,samples=rows},new JsonSerializerOptions{WriteIndented=true}));
    }
}
