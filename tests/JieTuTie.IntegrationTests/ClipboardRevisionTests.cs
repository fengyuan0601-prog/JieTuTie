using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static OcrResult SeedOcr(CaptureDocument doc)=>new(doc.Revision,"SELF AUTHORED",new[]{new OcrLine("SELF AUTHORED",new Rect(5,5,90,20),.99)});
    private static void TestPendingClipboardRevisions()
    {
        var doc=new CaptureDocument(Image(128,128),"合成测试");var editor=new EditorWindow(doc);var pending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);Func<bool>? guard=null;
        try
        {
            void Seed(){Set(editor,"ocrResult",SeedOcr(doc));Field<TextBox>(editor,"ocrText").Text="SELF AUTHORED";Field<FrameworkElement>(editor,"ocrPanel").Visibility=Visibility.Visible;}
            Seed();Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,current)=>{guard=current;return pending.Task;}));var copying=InvokeTask(editor,"CopyRecognizedText");
            Check(guard?.Invoke()==true&&!copying.IsCompleted,"OCR copy begins with a guard tied to the current result and document revision");
            doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(100,40),Color=Colors.Black});
            Check(guard?.Invoke()==false&&FieldOrNull(editor,"ocrResult")==null,"Adding a redaction while OCR copy waits invalidates its pending write guard");pending.SetResult(false);AwaitInProcess(copying);
            Seed();pending=new(TaskCreationOptions.RunContinuationsAsynchronously);copying=InvokeTask(editor,"CopyRecognizedText");Set(editor,"ocrResult",SeedOcr(doc));
            Check(guard?.Invoke()==false,"Replacing an OCR result at the same image revision invalidates the old text request");pending.SetResult(false);AwaitInProcess(copying);
            Seed();pending=new(TaskCreationOptions.RunContinuationsAsynchronously);copying=InvokeTask(editor,"CopyRecognizedText");Field<TextBox>(editor,"ocrText").Text="修订后的自制文字";
            Check(guard?.Invoke()==false,"Editing recognized text while copy waits prevents output of the previous text value");pending.SetResult(false);AwaitInProcess(copying);
            Seed();pending=new(TaskCreationOptions.RunContinuationsAsynchronously);copying=InvokeTask(editor,"CopyRecognizedText");editor.Close();
            Check(guard?.Invoke()==false,"Closing the editor invalidates pending OCR output");pending.SetResult(false);AwaitInProcess(copying);
        }
        finally{pending.TrySetResult(false);editor.Close();}

        var imageDoc=MaskedDocument();var imageEditor=new EditorWindow(imageDoc);var imagePending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Set(imageEditor,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((_,current)=>{guard=current;return imagePending.Task;}));var copying=InvokeTask(imageEditor,"Copy");
            imageDoc.Add(new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(1,1),End=new Point(9,9)});
            Check(guard?.Invoke()==false,"A shared-document revision change invalidates pending editor image output");imagePending.SetResult(false);AwaitInProcess(copying);
        }
        finally{imagePending.TrySetResult(false);imageEditor.Close();}

        var pinDoc=new CaptureDocument(Image(128,128),"合成测试");var pin=new PinWindow(pinDoc);var pinPending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var result=SeedOcr(pinDoc);Set(pin,"ocr",result);Set(pin,"selecting",true);Set(pin,"CopyText",(Func<string,Func<bool>,Task<bool>>)((_,current)=>{guard=current;return pinPending.Task;}));var copying=InvokeTaskWithArgument(pin,"CopyLineAsync",result.Lines[0]);
            pinDoc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(100,40),Color=Colors.Black});
            Check(guard?.Invoke()==false&&!Field<bool>(pin,"selecting"),"A redaction on a shared document invalidates pending pinned-line output");pinPending.SetResult(false);AwaitInProcess(copying);
            pinPending=new(TaskCreationOptions.RunContinuationsAsynchronously);Set(pin,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((_,current)=>{guard=current;return pinPending.Task;}));copying=InvokeTask(pin,"CopyImageAsync");pin.Close();
            Check(guard?.Invoke()==false,"Closing a pin invalidates its pending image write");pinPending.SetResult(false);AwaitInProcess(copying);
        }
        finally{pinPending.TrySetResult(false);pin.Close();}
    }
    private static Task InvokeTaskWithArgument(object target,string method,object argument)
    {
        var previous=System.Threading.SynchronizationContext.Current;
        try{System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));return (Task)target.GetType().GetMethod(method,Private)!.Invoke(target,new[]{argument})!;}
        finally{System.Threading.SynchronizationContext.SetSynchronizationContext(previous);}
    }
}
