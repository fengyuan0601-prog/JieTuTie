using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Platform;

internal static partial class Program
{
    private static void RenderSurfaceEvidence(string directory)
    {
        Directory.CreateDirectory(directory);var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,600,1200));
            for(int line=0;line<20;line++)
            {
                string text=line==0?"截图贴 · 自制排版图片":$"第 {line:00} 行  留住灵感，随时参考";
                dc.DrawText(new FormattedText(text,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei"),line==0?28:23,UiBrush(line==0?"#485BC1":"#17233D"),1),new Point(30,28+line*56));
            }
        }
        var bitmap=new RenderTargetBitmap(600,1200,96,96,PixelFormats.Pbgra32);bitmap.Render(drawing);bitmap.Freeze();
        void Render(FrameworkElement element,string file,int width,int height)
        {
            for(int pass=0;pass<3;pass++){element.Measure(new Size(width,height));element.Arrange(new Rect(0,0,width,height));element.UpdateLayout();}
            var visual=new DrawingVisual();using(var dc=visual.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,width,height));
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);image.Render(visual);image.Render(element);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var stream=File.Create(Path.Combine(directory,file));encoder.Save(stream);Console.WriteLine("Rendered own never-shown surface: "+file);
        }
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});string suffix=theme=="浅色"?"light":"dark";
                var scroll=new ScrollWindow(new CaptureResult(bitmap,new Int32Rect(0,0,600,1200)));var pin=new PinWindow(new CaptureDocument(bitmap,"自制排版图片"));
                try
                {
                    Render((FrameworkElement)scroll.Content,"scroll-ready-"+suffix+".png",440,600);
                    Set(scroll,"SaveImage",(Func<BitmapSource,bool>)(_=>throw new IOException("目标位置只读，请选择其他位置后重试。")));AwaitInProcess(InvokeTask(scroll,"SaveAsync"));
                    Render((FrameworkElement)scroll.Content,"scroll-failure-compact-"+suffix+".png",380,410);
                    Field<MenuItem>(pin,"lockMenu").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Field<MenuItem>(pin,"opacityMenu").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    // Lay out the real menu item controls without creating/opening a Popup/HWND.
                    var rows=new StackPanel();var items=pin.ContextMenu.Items.Cast<UIElement>().ToArray();pin.ContextMenu.Items.Clear();foreach(var item in items)rows.Children.Add(item);
                    var frame=new Border{Child=rows,Padding=new Thickness(5),CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),Background=(Brush)Application.Current.Resources["Card"],BorderBrush=(Brush)Application.Current.Resources["Line"],Margin=new Thickness(12)};
                    Render(frame,"pin-menu-items-"+suffix+".png",280,365);rows.Children.Clear();foreach(var item in items)pin.ContextMenu.Items.Add(item);
                }
                finally{scroll.Close();pin.Close();}
            }
        }
        finally{typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Own unshown WPF content only at 96 DPI. Long-capture ready (440x600) and injected save-failure compact (380x410), plus real pin MenuItem controls temporarily laid out in a standalone Border (280x365). Self-authored image; no actual scrolling, Popup opening, native window title bar, desktop frames, input injection, clipboard or file chooser. Menu layout is a component preview and does not verify ContextMenu placement, focus or native popup behavior. These are not real running screenshots or final visual acceptance.\n");
    }
    private static Brush UiBrush(string color)=>(Brush)new BrushConverter().ConvertFromString(color)!;
}
