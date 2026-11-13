using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void TestPinOcrFeedback(App app)
    {
        var oldService=app.Ocr;using var service=new OcrService();if(!service.IsAvailable)throw new InvalidOperationException("Own bundled OCR models required");typeof(App).GetProperty("Ocr")!.SetValue(app,service);var states=new List<object>();
        void Snapshot(string state,PinWindow pin){var item=Field<MenuItem>(pin,"textMenu");states.Add(new{state,header=item.Header.ToString(),item.IsEnabled,item.IsChecked,itemStatus=AutomationProperties.GetItemStatus(item),selecting=Field<bool>(pin,"selecting"),recognizing=Field<bool>(pin,"recognizing"),nativeWindowAbsent=new WindowInteropHelper(pin).Handle==IntPtr.Zero,popupOpened=pin.ContextMenu.IsOpen});}
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var doc=new CaptureDocument(Image(160,100),"自制选字状态");var pin=new PinWindow(doc);var notices=new List<string>();Set(pin,"Notify",(Action<string>)notices.Add);var item=Field<MenuItem>(pin,"textMenu");
                void Provider(Func<BitmapSource,long,CancellationToken,Task<OcrResult>> provider)=>Set(pin,"RecognizeImage",provider);
                OcrResult Valid()=>new(doc.Revision,"visible",new[]{new OcrLine("visible",new Rect(20,20,40,20),.99)});
                try
                {
                    Provider((_,revision,_)=>Task.FromResult(new OcrResult(revision,"",Array.Empty<OcrLine>())));AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));
                    Check(!Field<bool>(pin,"selecting")&&FieldOrNull(pin,"ocr")==null&&!item.IsChecked&&notices.Last().Contains("未识别")&&AutomationProperties.GetItemStatus(item).Contains("未识别"),theme+" empty pin OCR remains outside selection and exposes accurate feedback");Snapshot(theme+" empty",pin);
                    var mask=new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(120,80),Color=Colors.Black};doc.Add(mask);Provider((_,revision,_)=>Task.FromResult(new OcrResult(revision,"covered",new[]{new OcrLine("covered",new Rect(20,20,40,20),.99)})));AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));
                    Check(!Field<bool>(pin,"selecting")&&FieldOrNull(pin,"ocr")==null&&Field<Canvas>(pin,"textOverlay").Children.Count==0&&notices.Last().Contains("未识别")&&!notices.Last().Contains("covered"),theme+" excluding every redacted line cannot create an empty green selection mode");doc.Delete(mask.Id);
                    Provider((_,revision,_)=>Task.FromResult(new OcrResult(revision-1,"stale",new[]{new OcrLine("stale",new Rect(20,20,40,20),.99)})));AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));
                    Check(!Field<bool>(pin,"selecting")&&FieldOrNull(pin,"ocr")==null&&notices.Last().Contains("失效")&&item.IsEnabled,theme+" a provider result from another revision is rejected without line boxes");Snapshot(theme+" stale",pin);
                    var pending=new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);CancellationToken captured=default;Provider((_,_,token)=>{captured=token;return pending.Task;});var task=InvokeTask(pin,"ToggleTextSelectionAsync");bool pendingState=Field<bool>(pin,"recognizing")&&item.IsEnabled&&Equals(item.Header,"取消文字识别");AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));
                    Check(pendingState&&captured.IsCancellationRequested&&!item.IsEnabled&&Equals(item.Header,"正在取消…")&&AutomationProperties.GetItemStatus(item).Contains("正在取消"),theme+" cancellation is visible and disables duplicate menu actions while the request unwinds");Snapshot(theme+" cancelling",pin);
                    pending.SetResult(Valid());AwaitInProcess(task);
                    Check(!Field<bool>(pin,"selecting")&&!Field<bool>(pin,"recognizing")&&FieldOrNull(pin,"cancellation")==null&&item.IsEnabled&&Equals(item.Header,"选择文字")&&notices.Last().Contains("已取消"),theme+" a cancelled late success restores an idle retry action without selectable text");
                    Provider((_,_,_)=>Task.FromResult(Valid()));AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));
                    Check(Field<bool>(pin,"selecting")&&item.IsChecked&&Field<Canvas>(pin,"textOverlay").Children.Count==1&&notices.Last().Contains("1 行")&&Equals(item.Header,"退出选字"),theme+" retry after cancellation enters a nonempty selection with line-count feedback");Snapshot(theme+" selected",pin);
                    AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));
                    Check(!item.IsChecked&&Field<Canvas>(pin,"textOverlay").Children.Count==0&&AutomationProperties.GetItemStatus(item).Contains("已退出"),theme+" leaving selection clears boxes and replaces the prior success feedback");
                    Provider((_,_,_)=>Task.FromException<OcrResult>(new InvalidOperationException("自制识别故障")));AwaitInProcess(InvokeTask(pin,"ToggleTextSelectionAsync"));
                    Check(!Field<bool>(pin,"selecting")&&!Field<bool>(pin,"recognizing")&&FieldOrNull(pin,"cancellation")==null&&item.IsEnabled&&notices.Last().Contains("未完成"),theme+" provider failure leaves a usable retry action and explicit failure state");Snapshot(theme+" failed",pin);
                    pending=new(TaskCreationOptions.RunContinuationsAsynchronously);Provider((_,_,token)=>{captured=token;return pending.Task;});task=InvokeTask(pin,"ToggleTextSelectionAsync");int previousNotices=notices.Count;doc.Add(new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(4,4),End=new Point(50,40),Color=Colors.Red});pending.SetException(new InvalidOperationException("迟到的自制故障"));AwaitInProcess(task);
                    Check(captured.IsCancellationRequested&&notices.Count==previousNotices&&AutomationProperties.GetItemStatus(item).Contains("图像已更改")&&!Field<bool>(pin,"selecting"),theme+" an old failure after document editing cannot overwrite newer feedback or notify stale errors");
                    pending=new(TaskCreationOptions.RunContinuationsAsynchronously);task=InvokeTask(pin,"ToggleTextSelectionAsync");previousNotices=notices.Count;pin.Close();pending.SetResult(Valid());AwaitInProcess(task);
                    Check(notices.Count==previousNotices&&!Field<bool>(pin,"selecting")&&FieldOrNull(pin,"cancellation")==null&&new WindowInteropHelper(pin).Handle==IntPtr.Zero&&!pin.ContextMenu.IsOpen,theme+" closing suppresses late OCR feedback and creates no native window or popup");
                }
                finally{pin.Close();}
            }
            var blank=new PinWindow(new CaptureDocument(Image(160,100),"自制空白推理"));var realNotices=new List<string>();Set(blank,"Notify",(Action<string>)realNotices.Add);var inferenceTime=System.Diagnostics.Stopwatch.StartNew();
            // Model initialization is real native work, unlike the 5-second synthetic callback cases.
            // This bounded harness timeout is not a product latency target or a P95 acceptance claim.
            const int realInferenceHarnessTimeoutSeconds = 180;
            try
            {
                AwaitInProcess(InvokeTask(blank,"ToggleTextSelectionAsync"),realInferenceHarnessTimeoutSeconds);
                inferenceTime.Stop();
                Console.WriteLine($"MEASURE pin blank OCR including model load: {inferenceTime.ElapsedMilliseconds} ms (single in-process sample, no latency acceptance).");
                Check(!Field<bool>(blank,"selecting")&&FieldOrNull(blank,"ocr")==null&&realNotices.Last().Contains("未识别")&&new WindowInteropHelper(blank).Handle==IntPtr.Zero,"Actual local OCR inference on an own white image reaches the same safe empty state");
                Snapshot("real local blank inference",blank);
            }
            finally{blank.Close();}
            string path=Path.Combine(AppContext.BaseDirectory,"evidence","pin-ocr-feedback.json");Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(new{scope="Own never-shown PinWindows, synthetic pixels, injected provider/cancellation/failure cases and one real local model inference on an own white image. Menu metadata only; Notify is captured by a test callback, no actual tray notification. No native popup/window, desktop/input, clipboard, IME, source app or physical offline acceptance.",states,realBlankInference=true,realBlankInferenceMilliseconds=inferenceTime.ElapsedMilliseconds,realInferenceHarnessTimeoutSeconds,latencyAcceptanceClaimed=false},new JsonSerializerOptions{WriteIndented=true}));
        }
        finally{typeof(App).GetProperty("Ocr")!.SetValue(app,oldService);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
    }
}
