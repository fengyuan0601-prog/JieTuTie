using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void RenderUiEvidence(App app,string directory)
    {
        Directory.CreateDirectory(directory);var previousOcr=app.Ocr;var previousHistory=app.History.ToArray();using var ocr=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,ocr);app.History.Clear();
        var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,1000,360));
            foreach(var line in new[]{(text:"截图贴 中文识别测试",y:40),(text:"JieTuTie OCR 2026 A12345",y:125),(text:"SECRET 987654",y:220)})dc.DrawText(new FormattedText(line.text,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei"),40,Brushes.Black,1),new Point(40,line.y));
        }
        var image=new RenderTargetBitmap(1000,360,96,96,PixelFormats.Pbgra32);image.Render(drawing);image.Freeze();var doc=new CaptureDocument(image,"自制测试图");doc.Add(new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(25,30),End=new Point(440,105),Color=Color.FromRgb(240,82,82),StrokeWidth=3});doc.Add(new Annotation{Kind=AnnotationKind.Arrow,Start=new Point(720,70),End=new Point(465,70),Color=Color.FromRgb(72,91,193),StrokeWidth=4});doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(20,205),End=new Point(970,295),Color=Colors.Black});
        var result=ocr.RecognizeAsync(DocumentRenderer.Render(doc),doc.Revision,CancellationToken.None).GetAwaiter().GetResult().Excluding(new[]{new Rect(20,205,950,90)});app.History.Add(doc);
        void Render(Window window,string file,int width,int height)
        {
            window.Width=width;window.Height=height;
            var content=(FrameworkElement)window.Content;
            for(int pass=0;pass<3;pass++){content.Measure(new Size(width,height));content.Arrange(new Rect(0,0,width,height));content.UpdateLayout();}
            var visual=new DrawingVisual();using(var dc=visual.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,width,height));
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);bitmap.Render(content);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(Path.Combine(directory,file));encoder.Save(stream);Console.WriteLine("Rendered own never-shown content: "+file);
        }
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});string suffix=theme=="浅色"?"light":"dark";var home=new HomeWindow();var editor=new EditorWindow(doc);Window? settings=null;
                try
                {
                    Set(editor,"ocrResult",result);Field<TextBox>(editor,"ocrText").Text=result.Text;Field<FrameworkElement>(editor,"ocrPanel").Visibility=Visibility.Visible;Invoke(editor,"SetStatus","识别完成，可查看和修改文字。自制测试图，无用户内容。");
                    Render(home,"home-"+suffix+".png",890,750);Render(editor,"editor-"+suffix+".png",1150,780);
                    settings=(Window)home.GetType().GetMethod("CreateSettingsWindow",Private)!.Invoke(home,new object?[]{false,false})!;Render(settings,"settings-"+suffix+".png",500,650);
                    Render(editor,"editor-compact-"+suffix+".png",760,500);
                }
                finally{settings?.Close();editor.Close();home.Close();}
            }
        }
        finally{app.History.Clear();app.History.AddRange(previousHistory);typeof(App).GetProperty("Ocr")!.SetValue(app,previousOcr);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Own never-shown WPF content renders at 96 DPI: home 890x750, editor 1150x780 and 760x500, settings 500x650. OCR came from real offline inference on a self-authored image with a solid redaction. No desktop frames, injected input, clipboard, user images, native file chooser or real startup settings. Excludes system title bar, real focus/IME, popup interaction and physical DPI acceptance.\n");
    }
}
