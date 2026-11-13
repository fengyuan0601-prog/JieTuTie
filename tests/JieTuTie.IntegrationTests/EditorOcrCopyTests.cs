using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void TestEditorOcrCopy(App app)
    {
        var previous=app.Ocr;using var service=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,service);
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var doc=new CaptureDocument(Image(400,220),"自制文字复制状态");var editor=new EditorWindow(doc);var text=Field<TextBox>(editor,"ocrText");var copy=Field<Button>(editor,"copyOcrButton");var panel=Field<Grid>(editor,"ocrPanel");var hint=Field<TextBlock>(editor,"ocrHint");var status=Field<TextBlock>(editor,"status");var pending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);Func<bool>? guard=null;int writes=0;
                OcrResult Seed(){var value=SeedEditorOcr(editor,"自制识别文字");return value;}
                void Pending(){pending=new(TaskCreationOptions.RunContinuationsAsynchronously);Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,current)=>{writes++;guard=current;return pending.Task;}));}
                Task Copy()=>InvokeTask(editor,"CopyRecognizedText");
                try
                {
                    var result=Seed();Pending();var older=Copy();
                    Check(guard?.Invoke()==true&&Field<bool>(editor,"copyingOcrText")&&!copy.IsEnabled&&Equals(copy.Content,"正在复制…")&&!text.IsReadOnly&&hint.Text.Contains("取消等待"),theme+" pending text copy exposes progress while keeping result editing available");
                    Check(AutomationProperties.GetItemStatus(copy).Contains("正在复制")&&AutomationProperties.GetItemStatus(text).Contains("取消等待"),theme+" pending copy has explicit own-control accessibility status");
                    int count=writes;AwaitInProcess(Copy());Check(writes==count&&!older.IsCompleted,theme+" repeated same-content copy does not queue a duplicate writer");
                    var oldGuard=guard;text.Text="较新的自制文字";
                    Check(oldGuard?.Invoke()==false&&!Field<bool>(editor,"copyingOcrText")&&FieldOrNull(editor,"ocrCopyText")==null&&copy.IsEnabled&&hint.Text.Contains("已编辑")&&status.Text.Contains("取消复制等待"),theme+" editing invalidates the pending output, clears progress and enables the new text");
                    text.Text="自制识别文字";Check(oldGuard?.Invoke()==false,theme+" undoing text back to its prior value cannot revive an invalidated copy");text.Text="较新的自制文字";
                    string? copied=null;Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((value,current)=>{if(current())copied=value;return Task.FromResult(current());}));AwaitInProcess(Copy());string success=status.Text,successHint=hint.Text;pending.SetException(new InvalidOperationException("旧复制自制故障"));AwaitInProcess(older);
                    Check(copied==text.Text&&success.Contains("已复制")&&status.Text==success&&hint.Text==successHint&&copy.IsEnabled,theme+" newer text success cannot be replaced by an older copy exception");
                    Pending();older=Copy();var previousWait=pending;text.Text="仍在等待的新复制内容";Pending();var newer=Copy();var newGuard=guard;previousWait.SetResult(false);AwaitInProcess(older);
                    Check(newGuard?.Invoke()==true&&Field<bool>(editor,"copyingOcrText")&&!copy.IsEnabled&&Equals(copy.Content,"正在复制…")&&Field<string>(editor,"ocrCopyText")==text.Text,theme+" finishing an obsolete copy cannot release the newer pending request or its progress state");pending.SetResult(true);AwaitInProcess(newer);text.Text="较新的自制文字";
                    Pending();older=Copy();pending.SetResult(false);AwaitInProcess(older);
                    Check(ReferenceEquals(result,FieldOrNull(editor,"ocrResult"))&&text.Text=="较新的自制文字"&&copy.IsEnabled&&Equals(copy.Content,"复制全文")&&hint.Text.Contains("复制失败"),theme+" failed current copy preserves edited text and restores a retry action");
                    Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>Task.FromResult(true)));AwaitInProcess(Copy());
                    Check(hint.Text.Contains("文字已复制")&&status.Text.Contains("文字已复制")&&FieldOrNull(editor,"ocrCopyText")==null&&!Field<bool>(editor,"copyingOcrText"),theme+" successful retry clears the request snapshot and pending state");
                    Set(editor,"CopyOcrText",(Func<string,Func<bool>,Task<bool>>)((_,_)=>Task.FromException<bool>(new InvalidOperationException("自制当前复制故障"))));AwaitInProcess(Copy());var feedback=Field<Border>(editor,"ocrFeedback");
                    Check(copy.IsEnabled&&hint.Text.Contains("复制失败")&&status.Text.Contains("自制当前复制故障")&&ConfiguredContrast(((SolidColorBrush)hint.Foreground).Color,((SolidColorBrush)feedback.Background).Color)>=4.5,theme+" relevant copy exception retains editable content with readable error feedback");
                    Pending();older=Copy();oldGuard=guard;Invoke(editor,"CloseOcrPanel");string closedStatus=status.Text;panel.Visibility=Visibility.Visible;Invoke(editor,"UpdateOcrControls");pending.SetResult(false);AwaitInProcess(older);
                    Check(oldGuard?.Invoke()==false&&copy.IsEnabled&&status.Text==closedStatus&&!hint.Text.Contains("正在复制")&&FieldOrNull(editor,"ocrCopyText")==null,theme+" closing and reopening the panel cannot revive old output or leave a pending hint");
                    foreach(var command in new[]{ApplicationCommands.Copy,ApplicationCommands.Cut})
                    {
                        Pending();older=Copy();oldGuard=guard;string original=text.Text;var commandArgs=(ExecutedRoutedEventArgs)Activator.CreateInstance(typeof(ExecutedRoutedEventArgs),Private,null,new object?[]{command,null},null)!;Invoke(editor,"OnTextClipboardCommand",editor,commandArgs);string commandStatus=status.Text;pending.SetResult(false);AwaitInProcess(older);
                        Check(oldGuard?.Invoke()==false&&copy.IsEnabled&&!Field<bool>(editor,"copyingOcrText")&&!commandArgs.Handled&&text.Text==original&&status.Text==commandStatus,theme+" own "+command.Name+" preview handler cancels pending whole-text output without executing or swallowing the standard text command");
                    }
                    Pending();older=Copy();oldGuard=guard;var recognition=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);Set(editor,"RecognizeImage",(Func<BitmapSource,long,CancellationToken,Task<OcrResult>>)((_,_,_)=>recognition.Task));var recognizing=InvokeTask(editor,"Recognize");string loading=status.Text;pending.SetException(new InvalidOperationException("识别开始后的旧复制故障"));AwaitInProcess(older);
                    Check(oldGuard?.Invoke()==false&&Field<bool>(editor,"recognizing")&&!copy.IsEnabled&&status.Text==loading&&hint.Text.Contains("识别"),theme+" restarting recognition invalidates copy output and protects newer loading feedback");recognition.SetResult(new OcrResult(doc.Revision,"新的自制识别结果",new[]{new OcrLine("新的自制识别结果",new Rect(20,20,200,28),.99)}));AwaitInProcess(recognizing);
                    Check(copy.IsEnabled&&text.Text=="新的自制识别结果"&&!Field<bool>(editor,"copyingOcrText"),theme+" a fresh recognized result becomes copyable independently of old copy completion");
                    Pending();older=Copy();oldGuard=guard;doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(300,100)});string invalidated=status.Text;pending.SetResult(true);AwaitInProcess(older);
                    Check(oldGuard?.Invoke()==false&&FieldOrNull(editor,"ocrResult")==null&&text.Text.Length==0&&!copy.IsEnabled&&status.Text==invalidated&&hint.Text.Contains("图像已更改"),theme+" redaction clears the pending text request and suppresses its late success");
                    Seed();Pending();older=Copy();oldGuard=guard;var imageCopy=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);Set(editor,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((_,_)=>imageCopy.Task));var imageTask=InvokeTask(editor,"Copy");string imageStatus=status.Text;pending.SetException(new InvalidOperationException("复制图片后的旧文字故障"));AwaitInProcess(older);
                    Check(oldGuard?.Invoke()==false&&!Field<bool>(editor,"copyingOcrText")&&status.Text==imageStatus&&FieldOrNull(editor,"ocrCopyText")==null,theme+" switching to image copy prevents old text feedback from overwriting its progress");imageCopy.SetResult(false);AwaitInProcess(imageTask);
                    Check(((UIElement)editor.Content).IsEnabled&&copy.IsEnabled,theme+" image-copy failure restores the still-valid text-copy action");
                    Pending();older=Copy();oldGuard=guard;editor.Close();pending.SetException(new InvalidOperationException("关闭后的自制复制故障"));AwaitInProcess(older);
                    Check(oldGuard?.Invoke()==false&&!Field<bool>(editor,"copyingOcrText")&&FieldOrNull(editor,"ocrCopyText")==null&&new WindowInteropHelper(editor).Handle==IntPtr.Zero,theme+" closing the editor clears active copy state and ignores late errors without native windows");
                }
                finally{pending.TrySetResult(false);editor.Close();}
            }
        }
        finally{typeof(App).GetProperty("Ocr")!.SetValue(app,previous);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
    }
}
