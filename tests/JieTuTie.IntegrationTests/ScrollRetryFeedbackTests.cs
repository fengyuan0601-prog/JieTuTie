using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using JieTuTie;
using JieTuTie.Platform;
using JieTuTie.ScrollCapture;

internal static partial class Program
{
    private static void TestScrollRetryFeedback()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            var frame=Image(80,200);var window=new ScrollWindow(new CaptureResult(frame,new Int32Rect(0,0,80,200)));
            try
            {
                var timer=Field<DispatcherTimer>(window,"timer");var retry=Field<Button>(window,"retryPreview");var status=Field<TextBlock>(window,"status");
                void Fail(){Set(window,"BuildPreview",(Func<BitmapSource>)(()=>throw new InvalidOperationException("Self-authored retry failure")));Invoke(window,"RefreshPreview");}
                Fail();Set(window,"BuildPreview",(Func<BitmapSource>)(()=>frame));retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(Field<bool>(window,"paused")&&status.Text.Contains("仍暂停")&&Equals(Field<Button>(window,"pause").Content,"继续采集")&&retry.Visibility==Visibility.Collapsed&&!timer.IsEnabled&&new WindowInteropHelper(window).Handle==IntPtr.Zero,theme+" preview retry while paused accurately keeps pause feedback without starting sampling");
                Fail();Set(window,"paused",false);Field<Button>(window,"pause").Content="暂停采集";Invoke(window,"UpdatePreviewActions");bool enabled=retry.IsEnabled;
                Set(window,"BuildPreview",(Func<BitmapSource>)(()=>frame));retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(enabled&&!Field<bool>(window,"paused")&&status.Text.Contains("正在采集")&&!status.Text.Contains("仍暂停")&&Equals(Field<Button>(window,"pause").Content,"暂停采集")&&retry.Visibility==Visibility.Collapsed&&!timer.IsEnabled&&new WindowInteropHelper(window).Handle==IntPtr.Zero,theme+" preview retry after a configured resume state reports active capture rather than a false paused message; no timer is started by this test");
                Fail();Set(window,"paused",false);Field<Button>(window,"pause").Content="暂停采集";retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(Field<bool>(window,"paused")&&status.Text.Contains("仍保留")&&!status.Text.Contains("预览已更新")&&Equals(Field<Button>(window,"pause").Content,"继续采集")&&retry.Visibility==Visibility.Visible&&Field<ScrollStitcher>(window,"stitcher").Height==200&&FieldOrNull(Field<ScrollStitcher>(window,"stitcher"),"_composite")==null&&!timer.IsEnabled&&new WindowInteropHelper(window).Handle==IntPtr.Zero,theme+" retry failure from a configured active state pauses and retains confirmed data without publishing success feedback");
            }
            finally{window.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}
