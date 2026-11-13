using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;

internal static partial class Program
{
    private static void RenderSettingsEvidence(App app,string directory)
    {
        Directory.CreateDirectory(directory);string previous=app.ConfigPath;typeof(App).GetProperty("ConfigPath")!.SetValue(app,@"E:\Codex\Programs\JieTuTie\data\settings.json");
        void Render(Window window,string file,int width,int height)
        {
            ArrangeContent(window,width,height);var content=(FrameworkElement)window.Content;var visual=new DrawingVisual();using(var dc=visual.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,width,height));var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);bitmap.Render(content);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(Path.Combine(directory,file));encoder.Save(stream);Console.WriteLine("Rendered own never-shown settings: "+file);
        }
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});string suffix=theme=="浅色"?"light":"dark";
                var ready=new SettingsWindow(false);var duplicate=new SettingsWindow(false);var failure=new SettingsWindow(false);var storage=new SettingsWindow(true);var protectedPath=new SettingsWindow(false);
                try
                {
                    Render(ready,"settings-ready-"+suffix+".png",560,740);
                    ArrangeContent(duplicate,460,460);var fields=Field<Dictionary<string,TextBox>>(duplicate,"shortcutFields");fields["pin"].Text="Alt+Ctrl+A";Set(duplicate,"ApplyChanges",(Action<Settings,string,bool,bool>)((_,_,_,_)=>throw new InvalidOperationException("Invalid settings must not reach the service")));Invoke(duplicate,"Save");Render(duplicate,"settings-duplicate-compact-"+suffix+".png",460,460);
                    ArrangeContent(failure,460,460);Set(failure,"ApplyChanges",(Action<Settings,string,bool,bool>)((_,_,_,_)=>throw new IOException("自制只读目标：请选择其他位置后重试。")));Invoke(failure,"Save");Render(failure,"settings-save-failure-compact-"+suffix+".png",460,460);
                    Set(storage,"ChooseConfigPath",(Func<string?>)(()=>@"E:\Codex\Temp\JieTuTie-visual-fixture\settings.json"));Invoke(storage,"SelectLocation");ArrangeContent(storage,560,740);Field<ScrollViewer>(storage,"bodyScroll").ScrollToEnd();Render(storage,"settings-storage-"+suffix+".png",560,740);
                    Set(protectedPath,"ChooseConfigPath",(Func<string?>)(()=>Path.Combine(AppContext.BaseDirectory,"JieTuTie.runtimeconfig.json")));Invoke(protectedPath,"SelectLocation");ArrangeContent(protectedPath,560,740);Field<ScrollViewer>(protectedPath,"bodyScroll").ScrollToEnd();Render(protectedPath,"settings-protected-path-"+suffix+".png",560,740);
                }
                finally{ready.Close();duplicate.Close();failure.Close();storage.Close();protectedPath.Close();}
            }
        }
        finally{typeof(App).GetProperty("ConfigPath")!.SetValue(app,previous);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Own never-shown WPF settings content at 96 DPI: ready, storage and protected-path 560x740; equivalent-shortcut validation and injected write failure 460x460. Storage scrolled with own ScrollViewer command; startup state, file choice and save service injected. Self-authored displayed paths, no native HWND, file chooser, startup entry, hotkey registration, real keyboard, clipboard or desktop capture. Not real running screenshots or final visual/keyboard/DPI acceptance.\n");
    }
}
