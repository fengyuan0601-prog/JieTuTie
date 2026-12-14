using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void RenderHomeEvidence(App app,string directory,bool includePins=true)
    {
        Directory.CreateDirectory(directory);var previous=app.History.ToArray();var oldOcr=app.Ocr;using var ocr=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,ocr);app.History.Clear();
        var visual=new DrawingVisual();using(var dc=visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(236,241,255)),null,new Rect(0,0,600,360));dc.DrawRoundedRectangle(Brushes.White,null,new Rect(28,28,544,304),18,18);
            dc.DrawText(new FormattedText("截图贴 · 自制会话图片",CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei"),30,new SolidColorBrush(Color.FromRgb(23,35,61)),1),new Point(52,48));
            foreach(var p in new[]{(x:60.0,y:120.0,w:150.0),(x:240.0,y:120.0,w:130.0),(x:400.0,y:120.0,w:135.0)}){dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(232,236,255)),null,new Rect(p.x,p.y,p.w,110),10,10);dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(72,91,193)),4),new Point(p.x+20,p.y+30),new Point(p.x+p.w-20,p.y+30));}
            dc.DrawText(new FormattedText("只在本机保留 · 未保存到用户目录",CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei"),20,Brushes.SlateGray,1),new Point(55,270));
        }
        var image=new RenderTargetBitmap(600,360,96,96,PixelFormats.Pbgra32);image.Render(visual);image.Freeze();var doc=new CaptureDocument(image,"自制预览");doc.Add(new Annotation{Kind=AnnotationKind.Arrow,Start=new Point(180,250),End=new Point(300,180)});var crop=new CaptureDocument(image,"自制裁剪");crop.SetCrop(new Rect(28,28,350,260));
        void Render(Window window,string name,int width,int height,bool bottom=false)
        {
            ArrangeContent(window,width,height);if(bottom){((ScrollViewer)window.Content).ScrollToEnd();ArrangeContent(window,width,height);}var root=(FrameworkElement)window.Content;var bg=new DrawingVisual();using(var dc=bg.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,width,height));var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(bg);bitmap.Render(root);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(Path.Combine(directory,name));encoder.Save(file);
        }
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});string suffix=theme=="浅色"?"light":"dark";app.History.Clear();var empty=new HomeWindow();try{Render(empty,"home-empty-"+suffix+".png",890,750);}finally{empty.Close();}
                app.History.Add(doc);app.History.Add(crop);var home=new HomeWindow();
                try
                {
                    Render(home,"home-session-"+suffix+".png",890,750);
                    Render(home,"home-default-"+suffix+".png",824,640);
                    Render(home,"home-session-first-"+suffix+".png",624,520);
                    Render(home,"home-session-compact-"+suffix+".png",640,560,true);
                    var items=(IDictionary)FieldOrNull(home,"historyItems")!;var item=items[doc]!;Set(item,"RenderThumbnail",(Func<CaptureDocument,BitmapSource>)(_=>throw new InvalidOperationException("Self-authored preview failure")));Invoke(item,"Refresh");Render(home,"home-preview-failure-compact-"+suffix+".png",640,560,true);
                }
                finally{home.Close();}
                if(includePins){var pinDoc=new CaptureDocument(image,"自制贴图恢复");var pin=new PinWindow(pinDoc);try{Set(pin,"RenderImage",(Func<CaptureDocument,BitmapSource>)(_=>throw new InvalidOperationException("Self-authored preview failure")));pinDoc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(600,360),Color=Colors.Black});Render(pin,"pin-preview-failure-"+suffix+".png",320,210);}finally{pin.Close();}}
            }
        }
        finally{app.History.Clear();app.History.AddRange(previous);typeof(App).GetProperty("Ocr")!.SetValue(app,oldOcr);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Own never-shown WPF home content, 96 DPI. Self-authored drawings. Empty/populated 890x750, first view 824x640 and 624x520, session/preview failure 640x560 scrolled to end. "+(includePins?"Includes pin preview failure 320x210. ":"Home-only scope. ")+"Preview failures injected. No desktop capture, physical input, clipboard, chooser, tray or startup. Hotkey registration was not attempted. OCR preflight available: "+ocr.IsAvailable+". No OCR inference. Not device acceptance.\n");
    }
}
