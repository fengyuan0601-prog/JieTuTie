using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using JieTuTie;
using JieTuTie.Platform;
using JieTuTie.ScrollCapture;

internal static partial class Program
{
    private static void RenderScrollRetryEvidence(string directory)
    {
        Directory.CreateDirectory(directory);var rows=new List<object>();var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,320,260));dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(77,87,204)),null,new Rect(0,0,5,260));
            void Text(string value,double size,Brush brush,double x,double y)=>dc.DrawText(new FormattedText(value,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei"),size,brush,1),new Point(x,y));
            Text("把片段，接成完整",23,new SolidColorBrush(Color.FromRgb(30,41,65)),24,24);Text("自制测试图片 · 已确认部分",13,Brushes.SlateGray,24,62);
            for(int i=0;i<3;i++){double y=100+i*48;dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(239,241,250)),null,new Rect(24,y,272,36),6,6);Text("0"+(i+1)+"  本地记录与清晰的想法",14,Brushes.DarkSlateGray,36,y+7);}
        }
        var frame=new RenderTargetBitmap(320,260,96,96,PixelFormats.Pbgra32);frame.Render(drawing);frame.Freeze();
        try
        {
            foreach(string theme in new[]{"浅色","深色"})foreach(string state in new[]{"paused","active","failed"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
                var window=new ScrollWindow(new CaptureResult(frame,new Int32Rect(0,0,320,260)));
                try
                {
                    Set(window,"BuildPreview",(Func<BitmapSource>)(()=>throw new InvalidOperationException("Self-authored preview failure")));Invoke(window,"RefreshPreview");
                    if(state!="paused"){Set(window,"paused",false);Field<Button>(window,"pause").Content="暂停采集";Invoke(window,"UpdatePreviewActions");}
                    if(state!="failed")Set(window,"BuildPreview",(Func<BitmapSource>)(()=>Field<ScrollStitcher>(window,"stitcher").CreatePreview()));
                    Field<Button>(window,"retryPreview").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    const int width=380,height=410;ArrangeContent(window,width,height);var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,width,height));
                    var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);image.Render(background);image.Render((Visual)window.Content);
                    string name="scroll-retry-"+state+"-"+(theme=="浅色"?"light":"dark")+".png";var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var file=File.Create(Path.Combine(directory,name)))encoder.Save(file);
                    rows.Add(new{name,theme,state,width,height,paused=Field<bool>(window,"paused"),timerEnabled=Field<DispatcherTimer>(window,"timer").IsEnabled,nativeWindowAbsent=new WindowInteropHelper(window).Handle==IntPtr.Zero});Console.WriteLine("Rendered own long-capture retry feedback: "+name);
                }
                finally{window.Close();}
            }
        }
        finally{typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"SCOPE.json"),JsonSerializer.Serialize(new{scope="Own never-shown WPF long-capture content at 96 DPI using a self-authored drawing and the actual retry callback. Active state is configured via fields/button text; the timer is never started and no actual sampling occurs. Constructor reads monitor metadata only for deferred placement; no HWND is created. Not real GUI, pause/resume timing, source-app scrolling or physical display acceptance.",windowsShown=false,timerEverStarted=false,desktopCapturePerformed=false,clipboardAccessed=false,samples=rows},new JsonSerializerOptions{WriteIndented=true}));
    }
}
