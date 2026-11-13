using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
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
    private static void RenderPinCopyEvidence(App app,string directory)
    {
        Directory.CreateDirectory(directory);var previous=app.Ocr;using var service=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,service);var rows=new List<object>();
        BitmapSource Input(string name,string hash)
        {
            using var input=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"samples",name));if(Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant()!=hash)throw new InvalidDataException("Own pin evidence input changed.");input.Position=0;var bitmap=BitmapFrame.Create(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);bitmap.Freeze();return bitmap;
        }
        var light=Input("ocr-pin-light.png","3ae9cdfe89dd1fce4fe2b72cb084d25117f8fdc4a534febdc12602ba2fd22915");
        var dark=Input("ocr-pin-dark.png","db5cce707eb0eaf7ab2f51858a3e4a348377fa67cc858de09452b8e94b80e844");
        void Render(PinWindow pin,string name,string state)
        {
            int width=(int)Math.Ceiling(pin.Width),height=(int)Math.Ceiling(pin.Height);ArrangeContent(pin,width,height);if(new WindowInteropHelper(pin).Handle!=IntPtr.Zero||pin.ContextMenu.IsOpen)throw new InvalidOperationException("Pin evidence must never show a native window or popup.");
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render((FrameworkElement)pin.Content);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var output=File.Create(Path.Combine(directory,name)))png.Save(output);
            rows.Add(new{name,state,width,height,scale=Field<double>(pin,"scale"),status=Field<string>(pin,"ocrStatus"),lineCount=Field<OcrResult>(pin,"ocr").Lines.Count,visibleBadge=Field<Canvas>(pin,"textOverlay").Children.OfType<Border>().Any(border=>border.Child is TextBlock),nativeWindowAbsent=true});Console.WriteLine("Rendered own never-shown pin copy state: "+name);
        }
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});string suffix=theme=="浅色"?"light":"dark";
                foreach(bool darkSource in new[]{false,true})
                {
                    var doc=new CaptureDocument(darkSource?dark:light,"自制 OCR 选字图");if(!darkSource)doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(20,150),End=new Point(970,270),Color=Colors.Black});var pin=new PinWindow(doc);Set(pin,"Notify",(Action<string>)(_=>{}));var pending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    try
                    {
                        AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"),30);var result=Field<OcrResult>(pin,"ocr");if(result.Lines.Count!=2||result.Text.Contains("SECRET"))throw new InvalidOperationException("Actual own pin OCR did not yield the expected visible lines.");var line=result.Lines[^1];
                        if(darkSource){Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,current)=>Task.FromResult(current())));AwaitInProcess(InvokeTaskWithArgument(pin,"CopyLineAsync",line));Render(pin,"pin-ocr-copied-dark-source-"+suffix+".png","copied on dark source");continue;}
                        Render(pin,"pin-ocr-ready-"+suffix+".png","ready");Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>pending.Task));var copying=InvokeTaskWithArgument(pin,"CopyLineAsync",line);Render(pin,"pin-ocr-copying-"+suffix+".png","copying");pending.SetResult(false);AwaitInProcess(copying);Render(pin,"pin-ocr-failed-"+suffix+".png","failed");
                        Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,current)=>Task.FromResult(current())));AwaitInProcess(InvokeTaskWithArgument(pin,"CopyLineAsync",line));Render(pin,"pin-ocr-copied-"+suffix+".png","copied");Set(pin,"scale",.32);Invoke(pin,"ResizePin");Render(pin,"pin-ocr-copied-compact-"+suffix+".png","copied compact");
                    }
                    finally{pending.TrySetResult(false);pin.Close();}
                }
            }
        }
        finally{typeof(App).GetProperty("Ocr")!.SetValue(app,previous);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"SCOPE.json"),JsonSerializer.Serialize(new{scope="Actual local OCR on two pinned self-authored images, own never-shown PinWindows at 96 DPI. Ready/busy/failed/copied state transitions use substitute copy callbacks, never the system clipboard. No desktop, native windows, popup, real input, physical DPI, IME or cross-app paste acceptance.",realOfflineProviderUsed=true,clipboardAccessed=false,windowsShown=false,desktopCapturePerformed=false,samples=rows},new JsonSerializerOptions{WriteIndented=true}));
    }
}
