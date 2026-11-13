using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void RenderSettingsReadEvidence(App app,string directory)
    {
        Directory.CreateDirectory(directory);var oldOcr=app.Ocr;string oldStatus=app.ConfigStatus;bool oldAttention=app.ConfigNeedsAttention;using var ocr=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,ocr);var rows=new List<object>();
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});SetConfigurationFeedback(app,SettingsSizeWarning,true);
                foreach(var size in new[]{(Width:890,Height:750),(Width:640,Height:560)})
                {
                    var home=new HomeWindow();try
                    {
                        ArrangeContent(home,size.Width,size.Height);string name="home-settings-warning-"+(size.Width==640?"compact-":"")+(theme=="浅色"?"light":"dark")+".png";
                        var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,size.Width,size.Height));
                        var bitmap=new RenderTargetBitmap(size.Width,size.Height,96,96,PixelFormats.Pbgra32);bitmap.Render(background);bitmap.Render((Visual)home.Content);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(directory,name)))encoder.Save(file);
                        rows.Add(new{name,theme,width=size.Width,height=size.Height,nativeWindowAbsent=new WindowInteropHelper(home).Handle==IntPtr.Zero});Console.WriteLine("Rendered own settings recovery content: "+name);
                    }
                    finally{home.Close();}
                }
            }
        }
        finally{SetConfigurationFeedback(app,oldStatus,oldAttention);typeof(App).GetProperty("Ocr")!.SetValue(app,oldOcr);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"SCOPE.json"),JsonSerializer.Serialize(new{scope="Own never-shown WPF home content at 96 DPI with a self-assigned configuration warning. No App.Start, real config, native window, chooser, hotkey, registry, clipboard, desktop capture or input. Button is not invoked; not actual GUI or complete visual acceptance.",windowsShown=false,clipboardAccessed=false,desktopCapturePerformed=false,samples=rows},new JsonSerializerOptions{WriteIndented=true}));
    }
}
