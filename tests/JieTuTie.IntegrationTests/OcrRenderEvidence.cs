using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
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
    private static void RenderOcrEvidence(App app,string directory)
    {
        Directory.CreateDirectory(directory);var previous=app.Ocr;using var service=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,service);var rows=new List<object>();
        var visual=new DrawingVisual();using(var dc=visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,1000,360));
            foreach(var line in new[]{(text:"截图贴 中文识别测试",y:40),(text:"JieTuTie OCR 2026 A12345",y:125),(text:"SECRET 987654",y:220)})dc.DrawText(new FormattedText(line.text,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei"),40,Brushes.Black,1),new Point(40,line.y));
        }
        var source=new RenderTargetBitmap(1000,360,96,96,PixelFormats.Pbgra32);source.Render(visual);source.Freeze();
        void Render(EditorWindow window,string name,int width,int height)
        {
            ArrangeContent(window,width,height);if(new WindowInteropHelper(window).Handle!=IntPtr.Zero)throw new InvalidOperationException("Evidence window must never have a native handle");var content=(FrameworkElement)window.Content;var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,width,height));var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(background);bitmap.Render(content);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(Path.Combine(directory,name));encoder.Save(file);Console.WriteLine("Rendered own never-shown OCR state: "+name);
        }
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});string suffix=theme=="浅色"?"light":"dark";var doc=new CaptureDocument(source,"自制文字图片");doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(20,205),End=new Point(970,295),Color=Colors.Black});var editor=new EditorWindow(doc);var empty=new EditorWindow(new CaptureDocument(Image(1000,360),"自制空白图片"));var pending=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                try
                {
                    // This invokes the actual controller and offline provider, never App.Start/Show.
                    AwaitInProcess(InvokeTask(editor,"Recognize"),30);var recognized=Field<OcrResult>(editor,"ocrResult");
                    if(!recognized.Text.Contains("截图贴")||recognized.Text.Contains("SECRET")||recognized.Text.Contains("987654"))throw new InvalidOperationException("Actual offline OCR controller did not return the expected self-authored visible text");
                    Render(editor,"ocr-ready-"+suffix+".png",1150,780);Field<TextBox>(editor,"ocrText").AppendText("\n已修改的自制文字");
                    Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>pending.Task));var request=InvokeTask(editor,"Recognize");Render(editor,"ocr-busy-compact-"+suffix+".png",760,500);
                    AwaitInProcess(InvokeTask(editor,"Recognize"));pending.SetResult(recognized);AwaitInProcess(request);Render(editor,"ocr-cancelled-compact-"+suffix+".png",760,500);
                    Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>Task.FromException<OcrResult>(new IOException("自制故障：模型暂不可用，图像和已修改文字仍保留。"))));AwaitInProcess(InvokeTask(editor,"Recognize"));Render(editor,"ocr-failure-compact-"+suffix+".png",760,500);
                    AwaitInProcess(InvokeTask(empty,"Recognize"),30);var emptyResult=Field<OcrResult>(empty,"ocrResult");if(emptyResult.Lines.Count!=0)throw new InvalidOperationException("Self-authored blank image must yield no text");Render(empty,"ocr-empty-compact-"+suffix+".png",760,500);
                    rows.Add(new{theme,readyLines=recognized.Lines.Count,realControllerAndOfflineProviderUsed=true,visibleChineseConfirmed=true,redactedTextExcluded=true,blankImageLines=emptyResult.Lines.Count,editedTextPreservedOnCancelAndFailure=Field<TextBox>(editor,"ocrText").Text.Contains("已修改的自制文字"),nativeHandlesZero=true});
                }
                finally{pending.TrySetCanceled();editor.Close();empty.Close();}
            }
        }
        finally{typeof(App).GetProperty("Ocr")!.SetValue(app,previous);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"CONTROLLER_SCOPE.json"),JsonSerializer.Serialize(new{scope="Own never-shown WPF controls, self-authored source/redaction/blank image, real offline OCR controller for ready and empty states. Pending, cancelled and failure states use substituted provider callbacks. No real clipboard, desktop frames, input injection or file chooser.",samples=rows},new JsonSerializerOptions{WriteIndented=true}));
        File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Own never-shown WPF OCR content at 96 DPI: ready 1150x780, busy/cancelled/failure/empty 760x500, light and dark. Real local OCR controller for ready and blank-image empty states; controlled callbacks for busy/cancel/failure. No actual window, HWND, native title bar, desktop capture, keyboard, IME, screen reader, clipboard, popup or physical DPI acceptance. These are content renders, not real running screenshots.\n");
    }
}
