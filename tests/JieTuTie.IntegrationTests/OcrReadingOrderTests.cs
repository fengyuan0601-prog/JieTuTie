using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void TestOcrReadingOrder(App app)
    {
        var previous=app.Ocr;using var service=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,service);
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var doc=new CaptureDocument(Image(400,220));var first=new OcrLine("第一行",new Rect(40,130,160,25),.99);var second=new OcrLine("Second line",new Rect(40,50,160,25),.99);var editor=new EditorWindow(doc);
                OcrResult Corrected()=>new(doc.Revision,first.Text+Environment.NewLine+second.Text,new[]{first,second}){ReadingOrderCorrected=true};
                try
                {
                    ArrangeContent(editor,760,500);Set(editor,"RecognizeImage",(Func<System.Windows.Media.Imaging.BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>Task.FromResult(Corrected())));AwaitInProcess(InvokeTask(editor,"Recognize"));var input=Field<TextBox>(editor,"ocrText");var ready=Field<OcrResult>(editor,"ocrResult");
                    Check(ready.ReadingOrderCorrected&&ReferenceEquals(ready.Lines[0],first)&&Field<TextBlock>(editor,"ocrHint").Text.Contains("倒置")&&AutomationProperties.GetItemStatus(input).Contains("倒置"),theme+" editor exposes corrected reading order while preserving source line boxes");
                    input.Text="编辑后的自制文字";string? copied=null;Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((text,current)=>{if(current())copied=text;return Task.FromResult(current());}));AwaitInProcess(InvokeTask(editor,"CopyRecognizedText"));
                    Check(copied==input.Text&&Field<OcrResult>(editor,"ocrResult").ReadingOrderCorrected,theme+" corrected results remain editable and copy only through the own substitute callback");
                    var pending=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);CancellationToken requested=default;Set(editor,"RecognizeImage",(Func<System.Windows.Media.Imaging.BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,token)=>{requested=token;return pending.Task;}));var running=InvokeTask(editor,"Recognize");AwaitInProcess(InvokeTask(editor,"Recognize"));pending.SetCanceled(requested);AwaitInProcess(running);
                    Check(ReferenceEquals(ready,FieldOrNull(editor,"ocrResult"))&&input.Text=="编辑后的自制文字"&&ready.ReadingOrderCorrected,theme+" cancelled rerecognition preserves edited text and its reading-order metadata");
                    doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(30,120),End=new Point(220,180)});Set(editor,"RecognizeImage",(Func<System.Windows.Media.Imaging.BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>Task.FromResult(Corrected())));AwaitInProcess(InvokeTask(editor,"Recognize"));var filtered=Field<OcrResult>(editor,"ocrResult");
                    Check(filtered.ReadingOrderCorrected&&filtered.Lines.Count==1&&ReferenceEquals(filtered.Lines[0],second)&&input.Text==second.Text,theme+" editor redaction filtering preserves the remaining source line and correction metadata");
                    Check(new WindowInteropHelper(editor).Handle==IntPtr.Zero&&!Field<bool>(editor,"recognizing")&&Field<Button>(editor,"copyOcrButton").IsEnabled,theme+" reading-order checks leave a usable never-shown editor");
                }
                finally{editor.Close();}
                var pin=new PinWindow(doc);var notices=new List<string>();Set(pin,"Notify",(Action<string>)notices.Add);Set(pin,"RecognizeImage",(Func<System.Windows.Media.Imaging.BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>Task.FromResult(Corrected())));
                try
                {
                    AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));var selected=Field<OcrResult>(pin,"ocr");
                    Check(selected.ReadingOrderCorrected&&selected.Lines.Count==1&&selected.Lines[0].Bounds==second.Bounds&&Field<string>(pin,"ocrStatus").Contains("倒置"),theme+" pin selection reports corrected order and keeps source-local hit boxes after filtering");
                    string? lineCopied=null;Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((text,current)=>{if(current())lineCopied=text;return Task.FromResult(current());}));AwaitInProcess((Task)typeof(PinWindow).GetMethod("CopyLineAsync",Private)!.Invoke(pin,new object[]{second})!);
                    Check(lineCopied==second.Text&&Field<bool>(pin,"selecting"),theme+" pin line-copy callback receives the actual source-position line after reordering");
                    doc.Undo();Check(FieldOrNull(pin,"ocr")==null&&!Field<bool>(pin,"selecting")&&new WindowInteropHelper(pin).Handle==IntPtr.Zero&&!pin.ContextMenu.IsOpen,theme+" image revision clears corrected pin results without a popup or native window");
                }
                finally{pin.Close();}
            }
            var crop=new CaptureDocument(Image(400,220));crop.SetCrop(new Rect(20,30,300,180));crop.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(40,130),End=new Point(220,180)});var a=new OcrLine("covered",new Rect(20,100,160,25),.99);var b=new OcrLine("visible",new Rect(20,20,160,25),.99);var result=new OcrResult(crop.Revision,"covered\nvisible",new[]{a,b}){ReadingOrderCorrected=true};var safety=typeof(EditorWindow).Assembly.GetType("JieTuTie.OcrSafety")!.GetMethod("ExcludeRedactions")!;var kept=(OcrResult)safety.Invoke(null,new object[]{crop,result})!;
            Check(kept.ReadingOrderCorrected&&kept.Text==b.Text&&ReferenceEquals(kept.Lines.Single(),b)&&kept.Lines[0].Bounds==b.Bounds,"Cropped redaction exclusion preserves corrected metadata without rotating remaining line positions");
            crop.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(20,30),End=new Point(320,210)});kept=(OcrResult)safety.Invoke(null,new object[]{crop,result})!;
            Check(kept.ReadingOrderCorrected&&kept.Lines.Count==0&&kept.Text=="","Complete redaction never retains reordered text in result metadata or line collections");
        }
        finally{typeof(App).GetProperty("Ocr")!.SetValue(app,previous);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
    }
}
