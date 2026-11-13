using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
using JieTuTie.Imaging;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void TestOcrPreflight(App app)
    {
        var old=app.Ocr;using var service=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,service);var samples=new List<object>();
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var source=Image(20001,1);var doc=new CaptureDocument(source);doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(20,1),Color=Colors.Black});var editor=new EditorWindow(doc);int renders=0,requests=0;BitmapSource? sent=null;
                Set(editor,"RenderOcrImage",(Func<CaptureDocument,BitmapSource>)(value=>{renders++;return DocumentRenderer.Render(value);}));Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((image,revision,_)=>{requests++;sent=image;return Task.FromResult(new OcrResult(revision,"SELF AUTHORED",new[]{new OcrLine("SELF AUTHORED",new Rect(90,0,100,1),.99)}));}));
                try
                {
                    long revision=doc.Revision;AwaitInProcess(InvokeTask(editor,"Recognize"));
                    Check(renders==0&&requests==0,theme+" editor rejects oversized OCR before flattening or requesting inference");
                    Check(!Field<bool>(editor,"recognizing")&&FieldOrNull(editor,"ocrCancel")==null&&Field<TextBlock>(editor,"ocrHint").Text.Contains("裁剪"),theme+" editor preflight failure stays idle and offers a useful crop instruction");
                    Check(doc.Revision==revision&&Field<TextBlock>(editor,"status").Text.Contains(20001.ToString("N0"))&&!Field<Button>(editor,"copyOcrButton").IsEnabled,theme+" editor size feedback identifies dimensions without changing the document or enabling stale copy");
                    var exported=DocumentRenderer.Render(doc);Check(exported.PixelWidth==20001&&exported.PixelHeight==1&&IsOpaqueBlack(exported,2,0),theme+" OCR limits do not truncate full image output or opaque redaction pixels");
                    var prior=SeedEditorOcr(editor,"SELF AUTHORED EDITED RESULT");AwaitInProcess(InvokeTask(editor,"Recognize"));Check(ReferenceEquals(prior,FieldOrNull(editor,"ocrResult"))&&Field<TextBox>(editor,"ocrText").Text=="SELF AUTHORED EDITED RESULT"&&renders==0,theme+" preflight refusal does not discard a same-revision editable result in the own state fixture");
                    doc.SetCrop(new Rect(0,0,20000,1));AwaitInProcess(InvokeTask(editor,"Recognize"));Check(renders==1&&requests==1&&sent?.PixelWidth==20000&&sent.PixelHeight==1&&IsOpaqueBlack(sent,2,0),theme+" cropping inside the exact side limit resumes the normal safe flattened OCR route");
                    Check(Field<OcrResult>(editor,"ocrResult").Revision==doc.Revision&&Field<Button>(editor,"copyOcrButton").IsEnabled&&!Field<TextBox>(editor,"ocrText").IsReadOnly,theme+" successful own callback restores current editable OCR actions after size recovery");
                    Check(new WindowInteropHelper(editor).Handle==IntPtr.Zero&&!editor.IsLoaded,theme+" editor preflight checks never load a native window");samples.Add(new{theme,kind="editor",oversizedSnapshotCalls=0,oversizedInferenceCalls=0,recoveredSnapshotWidth=sent!.PixelWidth});
                }
                finally{editor.Close();}
                var pinDoc=new CaptureDocument(source);pinDoc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(20,1),Color=Colors.Black});var pin=new PinWindow(pinDoc);int pinRenders=0,pinRequests=0;BitmapSource? pinSent=null;var notices=new List<string>();Set(pin,"Notify",(Action<string>)(message=>notices.Add(message)));Set(pin,"RenderOcrImage",(Func<CaptureDocument,BitmapSource>)(value=>{pinRenders++;return DocumentRenderer.Render(value);}));Set(pin,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((image,revision,_)=>{pinRequests++;pinSent=image;return Task.FromResult(new OcrResult(revision,"SELF AUTHORED",new[]{new OcrLine("SELF AUTHORED",new Rect(90,0,100,1),.99)}));}));
                try
                {
                    long revision=pinDoc.Revision;AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));Check(pinRenders==0&&pinRequests==0,theme+" pin rejects oversized OCR before a full snapshot or inference request");
                    Check(!Field<bool>(pin,"recognizing")&&!Field<bool>(pin,"selecting")&&FieldOrNull(pin,"cancellation")==null&&notices.Last().Contains("裁剪"),theme+" pin size refusal keeps accurate idle/menu feedback without empty selection mode");
                    Check(pinDoc.Revision==revision&&!Field<bool>(pin,"previewFailed")&&Field<MenuItem>(pin,"textMenu").IsEnabled,theme+" pin preflight refusal retains its preview/document and a retryable action");
                    pinDoc.SetCrop(new Rect(0,0,20000,1));AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));Check(pinRenders==1&&pinRequests==1&&pinSent?.PixelWidth==20000&&IsOpaqueBlack(pinSent,2,0),theme+" valid pin crop resumes OCR using full safe cropped pixels");
                    Check(Field<bool>(pin,"selecting")&&Field<OcrResult>(pin,"ocr").Revision==pinDoc.Revision&&Field<Canvas>(pin,"textOverlay").Children.Count==1,theme+" pin recovery exposes only the current own line result");
                    Check(new WindowInteropHelper(pin).Handle==IntPtr.Zero&&!pin.IsLoaded,theme+" never-loaded pin fixture leaves placement and native cursor sampling deferred");samples.Add(new{theme,kind="pin",oversizedSnapshotCalls=0,oversizedInferenceCalls=0,recoveredSnapshotWidth=pinSent!.PixelWidth});
                }
                finally{pin.Close();}
            }
            string path=Path.Combine(AppContext.BaseDirectory,"evidence","ocr-preflight.json");Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(new{scope="Own never-shown/unloaded editors and pins, self-authored 20001x1 source (~80 KB), explicit crop and synthetic inference callbacks. Measures ordering/callback counts, not real memory pressure/peak or OCR accuracy. No actual desktop/input/cursor/clipboard, physical DPI or IME acceptance.",samples},new JsonSerializerOptions{WriteIndented=true}));
        }
        finally{typeof(App).GetProperty("Ocr")!.SetValue(app,old);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
    }
}
