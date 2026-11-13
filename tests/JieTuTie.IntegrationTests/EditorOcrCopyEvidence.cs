using System;
using System.Collections.Generic;
using System.IO;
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
    private static void RenderEditorOcrCopyEvidence(App app,string directory)
    {
        Directory.CreateDirectory(directory);var previous=app.Ocr;using var service=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,service);var samples=new List<object>();
        BitmapSource source;using(var input=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"samples","ocr-pin-light.png"))){if(Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant()!="3ae9cdfe89dd1fce4fe2b72cb084d25117f8fdc4a534febdc12602ba2fd22915")throw new InvalidDataException("Own OCR source changed");input.Position=0;source=BitmapFrame.Create(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);source.Freeze();}
        void Render(EditorWindow editor,string state,string theme)
        {
            const int width=760,height=500;ArrangeContent(editor,width,height);var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,width,height));var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(background);bitmap.Render((FrameworkElement)editor.Content);string name="editor-ocr-copy-"+state+"-"+(theme=="浅色"?"light":"dark")+".png";var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var output=File.Create(Path.Combine(directory,name)))png.Save(output);
            if(new WindowInteropHelper(editor).Handle!=IntPtr.Zero)throw new InvalidOperationException("Editor evidence must have no native window");var button=Field<Button>(editor,"copyOcrButton");samples.Add(new{name,state,theme,copying=Field<bool>(editor,"copyingOcrText"),buttonEnabled=button.IsEnabled,buttonText=button.Content.ToString(),hint=Field<TextBlock>(editor,"ocrHint").Text,nativeWindowAbsent=true});Console.WriteLine("Rendered own never-shown OCR copy state: "+name);
        }
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var doc=new CaptureDocument(source,"自制 OCR 复制反馈图");doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(20,150),End=new Point(970,270),Color=Colors.Black});var editor=new EditorWindow(doc);var pending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                try
                {
                    AwaitInProcess(InvokeTask(editor,"Recognize"),30);var result=Field<OcrResult>(editor,"ocrResult");if(result.Lines.Count!=2||result.Text.Contains("SECRET"))throw new InvalidOperationException("Unexpected own OCR result");var input=Field<TextBox>(editor,"ocrText");input.Text+="\n这行文字经过编辑，可继续复制。";
                    Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>pending.Task));var copying=InvokeTask(editor,"CopyRecognizedText");Render(editor,"pending",theme);
                    input.Text+="\n更改内容后，旧复制等待已取消。";Render(editor,"edited",theme);pending.SetException(new InvalidOperationException("自制迟到故障"));AwaitInProcess(copying);
                    Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>Task.FromException<bool>(new IOException("自制目标暂不可用，文字仍保留。"))));AwaitInProcess(InvokeTask(editor,"CopyRecognizedText"));Render(editor,"failed",theme);
                    Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,current)=>Task.FromResult(current())));AwaitInProcess(InvokeTask(editor,"CopyRecognizedText"));Render(editor,"copied",theme);
                }
                finally{pending.TrySetResult(false);editor.Close();}
            }
        }
        finally{typeof(App).GetProperty("Ocr")!.SetValue(app,previous);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        File.WriteAllText(Path.Combine(directory,"SCOPE.json"),JsonSerializer.Serialize(new{scope="Real local OCR on a pinned self-authored source, own never-shown WPF editor content at 96 DPI/760x500. Copy and delayed/error cases use substitute callbacks, text edits are assignments to own controls. No system clipboard, desktop, native windows, actual input, IME or physical DPI acceptance.",realOfflineProviderUsed=true,clipboardAccessed=false,windowsShown=false,desktopCapturePerformed=false,samples},new JsonSerializerOptions{WriteIndented=true}));
    }
}
