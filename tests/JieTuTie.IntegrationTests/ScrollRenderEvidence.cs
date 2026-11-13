using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Platform;
using JieTuTie.ScrollCapture;

internal static partial class Program
{
    private static void RenderScrollEvidence(string directory)
    {
        Directory.CreateDirectory(directory);var visual=new DrawingVisual();using(var dc=visual.RenderOpen()){dc.DrawRectangle(Brushes.White,null,new Rect(0,0,600,1400));for(int row=0;row<24;row++)dc.DrawText(new FormattedText($"第 {row+1:00} 行 · 截图贴拼接记录 {row*73+19}",CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei"),23,Brushes.Black,1),new Point(70,25+row*56));}var sheet=new RenderTargetBitmap(600,1400,96,96,PixelFormats.Pbgra32);sheet.Render(visual);var pixels=new byte[600*1400*4];new FormatConvertedBitmap(sheet,PixelFormats.Bgra32,null,0).CopyPixels(pixels,2400,0);var random=new Random(7241);for(int y=0;y<1400;y++)for(int x=0;x<56;x++){int i=(y*600+x)*4;pixels[i]=(byte)random.Next(50,230);pixels[i+1]=(byte)random.Next(50,230);pixels[i+2]=(byte)random.Next(50,230);pixels[i+3]=255;}
        BitmapSource Frame(int top,bool changed=false){var bytes=new byte[600*600*4];Buffer.BlockCopy(pixels,top*2400,bytes,0,bytes.Length);if(changed)bytes[(600*10+100)*4]^=255;var image=BitmapSource.Create(600,600,96,96,PixelFormats.Bgra32,null,bytes,2400);image.Freeze();return image;}
        void Render(ScrollWindow window,string name,int width,int height){ArrangeContent(window,width,height);var root=(FrameworkElement)window.Content;var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,width,height));var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);image.Render(background);image.Render(root);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var file=File.Create(Path.Combine(directory,name));encoder.Save(file);}
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});string suffix=theme=="浅色"?"light":"dark";var window=new ScrollWindow(new CaptureResult(Frame(0),new Int32Rect(0,0,600,600)));
                try
                {
                    var stitch=Field<ScrollStitcher>(window,"stitcher");var appended=stitch.TryAppend(Frame(200));if(appended!=AppendResult.Appended)throw new InvalidOperationException("Self-authored exact frame did not append");Set(window,"paused",false);Field<Button>(window,"pause").Content="暂停采集";Invoke(window,"ApplySampleResult",appended);Render(window,"scroll-overview-"+suffix+".png",440,600);
                    Invoke(window,"TogglePreview");Render(window,"scroll-recent-compact-"+suffix+".png",380,410);
                    var rejected=stitch.TryAppend(Frame(400,true));if(rejected!=AppendResult.NoMatch)throw new InvalidOperationException("Changed overlap was accepted");Invoke(window,"ApplySampleResult",rejected);Render(window,"scroll-mismatch-compact-"+suffix+".png",380,410);
                    Set(window,"BuildPreview",(Func<BitmapSource>)(()=>throw new InvalidOperationException("Self-authored preview failure")));Invoke(window,"RefreshPreview");Render(window,"scroll-preview-failure-compact-"+suffix+".png",380,410);
                }
                finally{window.Close();}
            }
        }
        finally{typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Own never-shown WPF long-capture content at 96 DPI. Self-authored Chinese drawing with synthetic texture strip; exact append and overlap rejection use the real stitcher, preview failure uses an injected callback. Sampling labels are programmatically configured; timer is never started. Overview 440x600; recent/rejected/failure 380x410. No desktop frames, source applications, native HWND, keyboard/mouse, chooser, clipboard or actual memory exhaustion. Not real running screenshots or physical scrolling/DPI acceptance.\n");
    }
}
