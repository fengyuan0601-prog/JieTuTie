using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void RenderOcrReadingOrderEvidence(App app,string directory)
    {
        Directory.CreateDirectory(directory);var previous=app.Ocr;using var service=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,service);var rows=new List<object>();
        BitmapSource source;using(var input=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"samples","ocr-rotated-180.png"))){source=BitmapDecoder.Create(input,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];source.Freeze();}
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var doc=new CaptureDocument(source,"自制倒置文字输入");var editor=new EditorWindow(doc);
                try
                {
                    ArrangeContent(editor,1150,780);AwaitInProcess(InvokeTask(editor,"Recognize"),30);var result=Field<OcrResult>(editor,"ocrResult");if(!result.ReadingOrderCorrected||result.Lines.Count!=2)throw new InvalidOperationException("Actual reading-order sample did not correct its two lines.");
                    foreach(var size in new[]{(w:1150,h:780,name:"standard"),(w:760,h:500,name:"compact")})
                    {
                        ArrangeContent(editor,size.w,size.h);DrainTextLayout(editor);var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,size.w,size.h));var bitmap=new RenderTargetBitmap(size.w,size.h,96,96,PixelFormats.Pbgra32);bitmap.Render(background);bitmap.Render((FrameworkElement)editor.Content);string name="ocr-order-"+size.name+"-"+(theme=="浅色"?"light":"dark")+".png";var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var output=File.Create(Path.Combine(directory,name)))png.Save(output);Console.WriteLine("Rendered actual OCR result in own never-shown content: "+name);
                    }
                    if(new WindowInteropHelper(editor).Handle!=IntPtr.Zero)throw new InvalidOperationException("OCR evidence unexpectedly created a native window.");rows.Add(new{theme,result.ReadingOrderCorrected,lines=result.Lines.Count,hint=Field<TextBlock>(editor,"ocrHint").Text,copyEnabled=Field<Button>(editor,"copyOcrButton").IsEnabled});
                }
                finally{editor.Close();}
            }
        }
        finally{typeof(App).GetProperty("Ocr")!.SetValue(app,previous);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"CONTROLLER_SCOPE.json"),JsonSerializer.Serialize(new{scope="Actual local model recognition of the frozen self-authored inverted image through own never-shown editor controllers. No desktop/input, native/shown windows, clipboard, IME or physical DPI acceptance.",samples=rows},new JsonSerializerOptions{WriteIndented=true}));
        File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Four own never-shown OCR editor content images, 96 DPI, light/dark, 1150x780 and 760x500. Actual local OCR on the frozen self-authored rotated-180.png, original source pixels retained, corrected result order and accessible feedback. No App.Start/Run, native window, desktop capture, real input/clipboard, actual IME/focus or physical DPI acceptance. These are offscreen content renders, not real running screenshots.\n");
    }
}
