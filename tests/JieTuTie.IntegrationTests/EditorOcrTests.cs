using System;
using System.IO;
using System.Linq;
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
    private static OcrResult CurrentResult(CaptureDocument doc,string text="NEW SELF AUTHORED RESULT")=>new(doc.Revision,text,new[]{new OcrLine(text,new Rect(90,70,180,24),.99)});
    private static OcrResult SeedEditorOcr(EditorWindow editor,string edited="SELF AUTHORED EDITED RESULT")
    {
        var result=CurrentResult(editor.Document,"SELF AUTHORED ORIGINAL RESULT");Set(editor,"ocrResult",result);Field<TextBox>(editor,"ocrText").Text=edited;Field<FrameworkElement>(editor,"ocrPanel").Visibility=Visibility.Visible;return result;
    }
    private static bool TokenSourceDisposed(CancellationTokenSource source){try{_=source.Token;return false;}catch(ObjectDisposedException){return true;}}
    private static void TestEditorOcrLifecycle(App app)
    {
        var original=app.Ocr;using var service=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,service);
        try
        {
            var doc=new CaptureDocument(Image(320,180),"自制识别状态");var editor=new EditorWindow(doc);var pending=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);CancellationToken token=default;int requests=0,writes=0;
            Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,value)=>{requests++;token=value;return pending.Task;}));Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>{writes++;return Task.FromResult(true);}));
            try
            {
                var task=InvokeTask(editor,"Recognize");var source=Field<CancellationTokenSource>(editor,"ocrCancel");
                Check(!task.IsCompleted&&Field<bool>(editor,"recognizing")&&Field<TextBox>(editor,"ocrText").IsReadOnly&&!Field<Button>(editor,"copyOcrButton").IsEnabled&&Equals(Field<Button>(editor,"recognizeButton").Content,"取消识别"),"Editor pending OCR exposes cancel and blocks result editing/copy");
                AwaitInProcess(InvokeTask(editor,"CopyRecognizedText"));AwaitInProcess(InvokeTask(editor,"Recognize"));AwaitInProcess(InvokeTask(editor,"Recognize"));
                Check(requests==1&&writes==0&&token.IsCancellationRequested&&!Field<Button>(editor,"recognizeButton").IsEnabled,"Repeated editor OCR cancels one request without queueing or writing empty text");
                pending.SetResult(CurrentResult(doc));AwaitInProcess(task);
                Check(FieldOrNull(editor,"ocrResult")==null&&!Field<bool>(editor,"recognizing")&&Field<TextBlock>(editor,"ocrHint").Text.Contains("取消"),"A late result after cancellation cannot become the current OCR model");
                Check(FieldOrNull(editor,"ocrCancel")==null&&TokenSourceDisposed(source),"Completed editor OCR releases its owned cancellation source");
                Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>Task.FromResult(CurrentResult(doc))));AwaitInProcess(InvokeTask(editor,"Recognize"));
                Check(Field<OcrResult>(editor,"ocrResult").Text=="NEW SELF AUTHORED RESULT"&&!Field<TextBox>(editor,"ocrText").IsReadOnly&&Field<Button>(editor,"copyOcrButton").IsEnabled&&Equals(Field<Button>(editor,"recognizeButton").Content,"重新识别"),"Retry accepts a fresh result and restores result actions");
                Check(!editor.IsVisible&&new WindowInteropHelper(editor).Handle==IntPtr.Zero,"Editor OCR state tests do not show a window or create a native handle");
            }
            finally{pending.TrySetCanceled();editor.Close();}
            TestEditorOcrPreservesEditedText();TestEditorOcrInvalidation();TestEditorOcrClose();TestEditorOcrFailureAndEmpty();TestEditorOcrCopyStatus();TestEditorOcrLayout();TestEditorOcrUnavailable(app);
        }
        finally{typeof(App).GetProperty("Ocr")!.SetValue(app,original);}
    }
    private static void TestEditorOcrPreservesEditedText()
    {
        var editor=new EditorWindow(new CaptureDocument(Image(320,180),"自制取消保留"));var old=SeedEditorOcr(editor);var text=Field<TextBox>(editor,"ocrText");var pending=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);var copying=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);Func<bool>? guard=null;int writes=0;
        Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,current)=>{guard=current;writes++;return copying.Task;}));
        Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>pending.Task));
        try
        {
            var firstCopy=InvokeTask(editor,"CopyRecognizedText");Check(guard?.Invoke()==true,"Seeded edited OCR text starts a copy tied to the current generation");
            var task=InvokeTask(editor,"Recognize");AwaitInProcess(InvokeTask(editor,"CopyRecognizedText"));
            Check(guard?.Invoke()==false&&FieldOrNull(editor,"ocrResult")==null&&text.Text=="SELF AUTHORED EDITED RESULT"&&writes==1,"Restarting OCR invalidates prior writes while preserving read-only edited text");
            AwaitInProcess(InvokeTask(editor,"Recognize"));pending.SetException(new IOException("self-authored late failure after cancellation"));AwaitInProcess(task);
            Check(ReferenceEquals(FieldOrNull(editor,"ocrResult"),old)&&text.Text=="SELF AUTHORED EDITED RESULT"&&Field<TextBlock>(editor,"ocrHint").Text.Contains("取消"),"Cancel followed by a provider failure restores edited text and reports cancellation");
            Check(guard?.Invoke()==false&&Field<Button>(editor,"copyOcrButton").IsEnabled,"Restoring the same result object never revalidates an old pending copy");
            copying.SetResult(false);AwaitInProcess(firstCopy);Check(Field<TextBlock>(editor,"status").Text.Contains("取消"),"An obsolete copy completion cannot overwrite the cancellation feedback");
            string? copied=null;Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((value,current)=>{if(current())copied=value;return Task.FromResult(current());}));AwaitInProcess(InvokeTask(editor,"CopyRecognizedText"));
            Check(copied=="SELF AUTHORED EDITED RESULT","A new copy after cancellation receives the preserved edited text");
            text.Text=" \r\n ";copied=null;AwaitInProcess(InvokeTask(editor,"CopyRecognizedText"));Check(copied==null&&!Field<Button>(editor,"copyOcrButton").IsEnabled,"Blank edited OCR text never invokes a clipboard writer");
        }
        finally{copying.TrySetResult(false);pending.TrySetCanceled();editor.Close();}
    }
    private static void TestEditorOcrInvalidation()
    {
        foreach(string change in new[]{"document","draft","completed-before-dispatch"})
        {
            var doc=new CaptureDocument(Image(320,180),"自制修订失效");var editor=new EditorWindow(doc);SeedEditorOcr(editor);var pending=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);CancellationToken token=default;
            Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,value)=>{token=value;return pending.Task;}));
            try
            {
                var text=Field<TextBox>(editor,"ocrText");text.AppendText(" SELF AUTHORED EDIT");var task=InvokeTask(editor,"Recognize");var before=CurrentResult(doc);
                if(change=="completed-before-dispatch")pending.SetResult(before);
                if(change=="draft")Invoke(editor,"InvalidateOcr");else doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(5,5),End=new Point(80,45),Color=Colors.Black});
                Check(token.IsCancellationRequested&&FieldOrNull(editor,"ocrResult")==null&&text.Text.Length==0&&!text.CanUndo,"OCR invalidation clears visible text and undo recovery on "+change);
                pending.TrySetResult(before);AwaitInProcess(task);
                Check(FieldOrNull(editor,"ocrResult")==null&&text.Text.Length==0&&text.IsReadOnly&&!Field<Button>(editor,"copyOcrButton").IsEnabled,"Invalidation rejects late new and restored prior results on "+change);
            }
            finally{pending.TrySetCanceled();editor.Close();}
        }
    }
    private static void TestEditorOcrClose()
    {
        var doc=new CaptureDocument(Image(320,180),"自制面板关闭");var editor=new EditorWindow(doc);SeedEditorOcr(editor);var pending=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);CancellationToken token=default;int requests=0,writes=0;
        Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,value)=>{requests++;token=value;return pending.Task;}));Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>{writes++;return Task.FromResult(true);}));
        try
        {
            var task=InvokeTask(editor,"Recognize");Invoke(editor,"CloseOcrPanel");AwaitInProcess(InvokeTask(editor,"Recognize"));
            Check(token.IsCancellationRequested&&requests==1&&Field<FrameworkElement>(editor,"ocrPanel").Visibility==Visibility.Collapsed,"Closing OCR panel cancels one request and does not queue a replacement");pending.SetResult(CurrentResult(doc));AwaitInProcess(task);AwaitInProcess(InvokeTask(editor,"CopyRecognizedText"));
            Check(writes==0&&Field<TextBox>(editor,"ocrText").Text=="SELF AUTHORED EDITED RESULT","A hidden panel preserves valid prior edits without allowing a hidden copy route");
            AwaitInProcess(InvokeTask(editor,"Recognize"));Check(requests==1&&Field<FrameworkElement>(editor,"ocrPanel").Visibility==Visibility.Visible&&Field<TextBox>(editor,"ocrText").Text=="SELF AUTHORED EDITED RESULT","Viewing preserved OCR text reopens the panel without a new provider request");
        }
        finally{pending.TrySetCanceled();editor.Close();}
        var closed=new EditorWindow(new CaptureDocument(Image(320,180),"自制关闭识别"));var waiting=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);requests=0;
        Set(closed,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,value)=>{requests++;token=value;return waiting.Task;}));
        try
        {
            var task=InvokeTask(closed,"Recognize");var source=Field<CancellationTokenSource>(closed,"ocrCancel");closed.Close();string status=Field<TextBlock>(closed,"status").Text;waiting.SetException(new IOException("self-authored late close failure"));AwaitInProcess(task);AwaitInProcess(InvokeTask(closed,"Recognize"));
            Check(token.IsCancellationRequested&&requests==1&&FieldOrNull(closed,"ocrResult")==null&&Field<TextBlock>(closed,"status").Text==status,"Closing the editor rejects late failure updates and further OCR requests");
            Check(FieldOrNull(closed,"ocrCancel")==null&&TokenSourceDisposed(source),"Closing OCR still disposes the owned token when the provider returns");
        }
        finally{waiting.TrySetCanceled();closed.Close();}
    }
    private static void TestEditorOcrFailureAndEmpty()
    {
        var doc=new CaptureDocument(Image(320,180),"自制识别失败");doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(5,5),End=new Point(65,45),Color=Colors.Black});var editor=new EditorWindow(doc);var old=SeedEditorOcr(editor);
        try
        {
            Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>Task.FromException<OcrResult>(new IOException("self-authored unavailable model"))));AwaitInProcess(InvokeTask(editor,"Recognize"));
            Check(ReferenceEquals(FieldOrNull(editor,"ocrResult"),old)&&Field<TextBox>(editor,"ocrText").Text=="SELF AUTHORED EDITED RESULT"&&Field<Button>(editor,"copyOcrButton").IsEnabled,"OCR provider failure retains the prior result and edited text for retry");
            Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,revision,_)=>Task.FromResult(new OcrResult(revision,"",Array.Empty<OcrLine>()))));AwaitInProcess(InvokeTask(editor,"Recognize"));
            Check(ReferenceEquals(FieldOrNull(editor,"ocrResult"),old)&&Field<TextBlock>(editor,"ocrHint").Text.Contains("未识别到"),"Empty re-recognition retains edited prior text with an explicit empty-result message");
            bool flattened=false;Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((image,revision,_)=>{flattened=IsOpaqueBlack(image,20,20);return Task.FromResult(new OcrResult(revision,"covered\nvisible",new[]{new OcrLine("covered",new Rect(10,10,35,20),.99),new OcrLine("visible",new Rect(90,70,100,24),.99)}));}));AwaitInProcess(InvokeTask(editor,"Recognize"));
            Check(flattened&&Field<OcrResult>(editor,"ocrResult").Text=="visible"&&Field<TextBox>(editor,"ocrText").Text=="visible","OCR retry receives flattened pixels and filters lines touching solid redaction");
            Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,revision,_)=>Task.FromResult(new OcrResult(revision-1,"stale",Array.Empty<OcrLine>()))));AwaitInProcess(InvokeTask(editor,"Recognize"));
            Check(Field<TextBox>(editor,"ocrText").Text=="visible"&&Field<TextBlock>(editor,"status").Text.Contains("失效"),"A provider result with the wrong revision is rejected while valid text remains");
        }
        finally{editor.Close();}
        var empty=new EditorWindow(new CaptureDocument(Image(320,180),"自制空结果"));Set(empty,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,revision,_)=>Task.FromResult(new OcrResult(revision,"",Array.Empty<OcrLine>()))));
        try{AwaitInProcess(InvokeTask(empty,"Recognize"));Check(Field<TextBlock>(empty,"ocrHint").Text.Contains("未识别到")&&!Field<Button>(empty,"copyOcrButton").IsEnabled,"An initial empty result shows retry guidance without an enabled empty copy");}finally{empty.Close();}
    }
    private static void TestEditorOcrCopyStatus()
    {
        var editor=new EditorWindow(new CaptureDocument(Image(320,180),"自制复制状态"));var pending=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);var imageCopy=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>pending.Task));Set(editor,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((_,_)=>imageCopy.Task));
        try
        {
            var ocr=InvokeTask(editor,"Recognize");var copy=InvokeTask(editor,"Copy");string copying=Field<TextBlock>(editor,"status").Text;pending.SetResult(CurrentResult(editor.Document));AwaitInProcess(ocr);
            Check(Field<TextBlock>(editor,"status").Text==copying&&Field<OcrResult>(editor,"ocrResult").Text.Length>0,"OCR completion cannot replace the active image-copy status");imageCopy.SetResult(false);AwaitInProcess(copy);
            Check(((UIElement)editor.Content).IsEnabled&&Field<Button>(editor,"copyOcrButton").IsEnabled,"Image-copy failure restores editing with the completed OCR result available");
        }
        finally{pending.TrySetCanceled();imageCopy.TrySetResult(false);editor.Close();}
    }
    private static void TestEditorOcrUnavailable(App app)
    {
        var previous=app.Ocr;using var unavailable=new OcrService(Path.Combine(AppContext.BaseDirectory,"test-output","missing-models-"+Guid.NewGuid().ToString("N")));typeof(App).GetProperty("Ocr")!.SetValue(app,unavailable);
        var editor=new EditorWindow(new CaptureDocument(Image(320,180),"自制缺失模型"));var prior=SeedEditorOcr(editor);int calls=0;Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>{calls++;throw new InvalidOperationException("must not call an unavailable provider");}));
        try{AwaitInProcess(InvokeTask(editor,"Recognize"));Check(calls==0&&ReferenceEquals(FieldOrNull(editor,"ocrResult"),prior)&&Field<TextBox>(editor,"ocrText").Text=="SELF AUTHORED EDITED RESULT","Unavailable OCR models leave valid edited text intact without invoking the provider");Check(Field<TextBlock>(editor,"ocrHint").Text.Contains("未就绪")&&Field<Button>(editor,"copyOcrButton").IsEnabled,"Unavailable model feedback preserves copying an existing valid result");}
        finally{editor.Close();typeof(App).GetProperty("Ocr")!.SetValue(app,previous);}
        var reopened=new EditorWindow(new CaptureDocument(Image(320,180),"自制面板复制取消"));SeedEditorOcr(reopened);var pending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);Func<bool>? guard=null;Set(reopened,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,value)=>{guard=value;return pending.Task;}));
        try{var copy=InvokeTask(reopened,"CopyRecognizedText");Invoke(reopened,"CloseOcrPanel");Check(guard?.Invoke()==false,"Closing a ready OCR panel invalidates a pending text copy");Field<FrameworkElement>(reopened,"ocrPanel").Visibility=Visibility.Visible;Check(guard?.Invoke()==false,"Reopening the same OCR panel cannot revalidate its earlier copy");pending.SetResult(false);AwaitInProcess(copy);}
        finally{pending.TrySetResult(false);reopened.Close();}
    }
    private static void TestEditorOcrLayout()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var editor=new EditorWindow(new CaptureDocument(Image(1000,360),"自制识别布局"));SeedEditorOcr(editor);var pending=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>pending.Task));
            try
            {
                ArrangeContent(editor,760,500);var panel=Field<FrameworkElement>(editor,"ocrPanel");var buttons=LogicalDescendants(panel).OfType<Button>().ToArray();bool ActionsFit()=>buttons.Length==2&&buttons.All(button=>{var p=button.TranslatePoint(new Point(0,0),panel);return p.Y>=0&&p.Y+button.ActualHeight<=panel.ActualHeight+.1;});
                var task=InvokeTask(editor,"Recognize");ArrangeContent(editor,760,500);Check(ActionsFit()&&Field<TextBox>(editor,"ocrText").ActualHeight>=32&&Field<TextBox>(editor,"ocrText").IsReadOnly,theme+" compact loading state retains readable text and both OCR footer actions");
                AwaitInProcess(InvokeTask(editor,"Recognize"));pending.SetResult(CurrentResult(editor.Document));AwaitInProcess(task);ArrangeContent(editor,760,500);Check(ActionsFit()&&Field<Button>(editor,"copyOcrButton").IsEnabled&&!Field<TextBox>(editor,"ocrText").IsReadOnly,theme+" compact cancellation restores edited text actions without overflowing the panel");
                Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>Task.FromException<OcrResult>(new IOException(new string('X',4000)+" 自制故障"))));AwaitInProcess(InvokeTask(editor,"Recognize"));ArrangeContent(editor,760,500);
                Check(ActionsFit()&&Field<TextBox>(editor,"ocrText").ActualHeight>=32&&Field<TextBlock>(editor,"status").ActualHeight>68,theme+" a long provider error is scroll-bounded without removing the OCR editor or footer");
                var hint=Field<TextBlock>(editor,"ocrHint");var feedback=Field<Border>(editor,"ocrFeedback");Check(ConfiguredContrast(((SolidColorBrush)hint.Foreground).Color,((SolidColorBrush)feedback.Background).Color)>=4.5,theme+" OCR failure summary keeps readable configured contrast");
                double width=Field<ScrollViewer>(editor,"viewport").ActualWidth;Invoke(editor,"CloseOcrPanel");ArrangeContent(editor,760,500);Check(Field<ScrollViewer>(editor,"viewport").ActualWidth>width&&panel.Visibility==Visibility.Collapsed,theme+" closing the framed OCR panel returns its full width to the image workspace");
                Check(new WindowInteropHelper(editor).Handle==IntPtr.Zero,theme+" OCR layout and command checks keep the native editor handle zero");
            }
            finally{pending.TrySetCanceled();editor.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}
