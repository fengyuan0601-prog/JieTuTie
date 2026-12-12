using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Platform;
using JieTuTie.ScrollCapture;

internal static partial class Program
{
    private static void TestScrollPreview()
    {
        var large=new ScrollWindow(new CaptureResult(Image(600,1800),new Int32Rect(0,0,600,1800)));
        try{var bitmap=(BitmapSource)Field<Image>(large,"preview").Source;Check(bitmap.PixelWidth<=720&&bitmap.PixelHeight<=720&&FieldOrNull(Field<ScrollStitcher>(large,"stitcher"),"_composite")==null,"Long-capture UI uses a bounded preview without materializing the full export cache");}finally{large.Close();}
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});const int width=64,frameHeight=200;var data=new byte[width*500*4];new Random(7241).NextBytes(data);for(int i=3;i<data.Length;i+=4)data[i]=255;
            BitmapSource Frame(int y){var bytes=data.Skip(y*width*4).Take(width*frameHeight*4).ToArray();var image=BitmapSource.Create(width,frameHeight,96,96,PixelFormats.Bgra32,null,bytes,width*4);image.Freeze();return image;}
            byte[] PixelsOf(BitmapSource source){var bgra=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);var bytes=new byte[bgra.PixelWidth*bgra.PixelHeight*4];bgra.CopyPixels(bytes,bgra.PixelWidth*4,0);return bytes;}
            var window=new ScrollWindow(new CaptureResult(Frame(0),new Int32Rect(0,0,width,frameHeight)));var stitch=Field<ScrollStitcher>(window,"stitcher");
            try
            {
                Check(FieldOrNull(stitch,"_composite")==null&&!Field<bool>(window,"previewRecent"),theme+" initial overview does not create a full composite");
                var appended=stitch.TryAppend(Frame(60));Invoke(window,"ApplySampleResult",appended);Check(appended==AppendResult.Appended&&Field<TextBlock>(window,"dimensions").Text.Contains("260")&&((BitmapSource)Field<Image>(window,"preview").Source).PixelHeight==260,theme+" confirmed append updates overview dimensions through the own result controller");
                Field<Button>(window,"previewMode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(Field<bool>(window,"previewRecent")&&PixelsOf((BitmapSource)Field<Image>(window,"preview").Source).SequenceEqual(data.Skip(width*60*4).Take(width*200*4))&&FieldOrNull(stitch,"_composite")==null,theme+" recent-region view uses trailing confirmed pixels without full materialization");
                BitmapSource? saved=null;Set(window,"SaveImage",(Func<BitmapSource,bool>)(image=>{saved=image;return true;}));AwaitInProcess(InvokeTask(window,"SaveAsync"));Check(saved?.PixelHeight==260&&PixelsOf(saved).SequenceEqual(data.Take(width*260*4))&&Field<bool>(window,"previewRecent"),theme+" saving from recent view still supplies the full confirmed image");
                Set(window,"paused",false);
                var pendingPauseSample=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Set(window,"sampleCompletion",pendingPauseSample);
                var pauseButton=Field<Button>(window,"pause");
                var statusText=Field<TextBlock>(window,"status");
                var pausing=InvokeTask(window,"ToggleCaptureAsync");
                Check(Field<bool>(window,"paused")&&!pauseButton.IsEnabled&&
                    statusText.Text.Contains("正在暂停")&&Field<TextBlock>(window,"dimensions").Text.Contains("260"),
                    theme+" pending sample keeps the UI in a transitional pause state");
                appended=stitch.TryAppend(Frame(120));
                Invoke(window,"CompleteSampleResult",appended,true);
                pendingPauseSample.SetResult();
                AwaitInProcess(pausing);
                Check(Field<bool>(window,"paused")&&pauseButton.IsEnabled&&statusText.Text.Contains("采集已暂停")&&
                    Field<TextBlock>(window,"dimensions").Text.Contains("320")&&
                    PixelsOf((BitmapSource)Field<Image>(window,"preview").Source).SequenceEqual(data.Skip(width*120*4).Take(width*200*4)),
                    theme+" pause completes with the final confirmed pixels and a stable displayed height");
                Set(window,"BuildPreview",(Func<BitmapSource>)(()=>throw new OutOfMemoryException("Self-authored preview failure")));appended=stitch.TryAppend(Frame(180));Invoke(window,"ApplySampleResult",appended);Check(Field<Image>(window,"preview").Source==null&&Field<bool>(window,"paused")&&Field<Button>(window,"retryPreview").Visibility==Visibility.Visible&&Field<TextBlock>(window,"status").Text.Contains("仍保留"),theme+" failed preview drops the old bitmap, pauses and preserves the newly confirmed data");
                AwaitInProcess(InvokeTask(window,"SaveAsync"));Check(saved?.PixelHeight==380&&PixelsOf(saved).SequenceEqual(data.Take(width*380*4))&&!Field<bool>(window,"closed"),theme+" preview failure still permits saving every confirmed pixel without a native chooser");
                Set(window,"BuildPreview",(Func<BitmapSource>)(()=>stitch.CreatePreview(720,720,Field<bool>(window,"previewRecent")?stitch.FrameHeight:0)));Field<Button>(window,"retryPreview").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(PixelsOf((BitmapSource)Field<Image>(window,"preview").Source).SequenceEqual(data.Skip(width*180*4).Take(width*200*4))&&Field<Button>(window,"retryPreview").Visibility==Visibility.Collapsed,theme+" retry reconstructs the latest trailing region instead of an old snapshot");
                Set(window,"BuildPreview",(Func<BitmapSource>)(()=>throw new InvalidOperationException("Self-authored preview failure")));Invoke(window,"RefreshPreview");ArrangeContent(window,380,410);var root=(FrameworkElement)window.Content;bool Fits(FrameworkElement item){var p=item.TranslatePoint(new Point(0,0),root);return p.X>=-.1&&p.Y>=-.1&&p.X+item.ActualWidth<=root.ActualWidth+.1&&p.Y+item.ActualHeight<=root.ActualHeight+.1;}
                Check(Fits(Field<Button>(window,"previewMode"))&&Fits(Field<Button>(window,"retryPreview"))&&Field<Grid>(window,"outputActions").Children.OfType<Button>().All(Fits),theme+" preview scope, recovery and output actions fit own compact content");
                bool recent=Field<bool>(window,"previewRecent");Set(window,"finishing",true);Invoke(window,"UpdatePreviewActions");Invoke(window,"TogglePreview");Check(!Field<Button>(window,"previewMode").IsEnabled&&!Field<Button>(window,"retryPreview").IsEnabled&&Field<bool>(window,"previewRecent")==recent,theme+" pending output disables preview commands without changing its scope");Set(window,"finishing",false);
                string before=Field<TextBlock>(window,"status").Text;window.Close();Invoke(window,"ApplySampleResult",AppendResult.Appended);Invoke(window,"RetryPreview");Check(Field<TextBlock>(window,"status").Text==before&&new WindowInteropHelper(window).Handle==IntPtr.Zero,theme+" closed preview ignores late result/retry callbacks without any native window");
            }
            finally{window.Close();}
            var waitingWindow=new ScrollWindow(new CaptureResult(Frame(0),new Int32Rect(0,0,width,frameHeight)));try{var completion=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);Set(waitingWindow,"sampleCompletion",completion);BitmapSource? final=null;Set(waitingWindow,"SaveImage",(Func<BitmapSource,bool>)(image=>{final=image;return false;}));var output=InvokeTask(waitingWindow,"SaveAsync");Field<ScrollStitcher>(waitingWindow,"stitcher").TryAppend(Frame(60));completion.SetResult();AwaitInProcess(output);Check(final?.PixelHeight==260&&Field<TextBlock>(waitingWindow,"dimensions").Text.Contains("260")&&((BitmapSource)Field<Image>(waitingWindow,"preview").Source).PixelHeight==260,theme+" output waiting for a sample synchronizes final confirmed dimensions and preview before saving");}finally{waitingWindow.Close();}
            var failedWindow=new ScrollWindow(new CaptureResult(Frame(0),new Int32Rect(0,0,width,frameHeight)));try{Field<ScrollStitcher>(failedWindow,"stitcher").TryAppend(Frame(60));Invoke(failedWindow,"PauseForSampleFailure",new InvalidOperationException("Self-authored sample failure after confirmation"));Check(Field<bool>(failedWindow,"paused")&&Field<TextBlock>(failedWindow,"dimensions").Text.Contains("260")&&((BitmapSource)Field<Image>(failedWindow,"preview").Source).PixelHeight==260&&Field<TextBlock>(failedWindow,"status").Text.Contains("Self-authored sample failure"),theme+" a sampling failure synchronizes already confirmed pixels while preserving failure feedback");}finally{failedWindow.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}
