// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using JieTuTie.Core;
using JieTuTie.ScrollCapture;

internal static partial class Program
{
    private static void TestScrollPresentation()
    {
        foreach (var theme in new[] { "浅色", "深色" })
        {
            typeof(JieTuTie.App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null, new object[] { theme });
            var window = SyntheticLongCapture();
            try
            {
                var pause = Field<Button>(window, "pause");
                bool correct = Equals(pause.ToolTip, pause.Content);
                AwaitInProcess(InvokeTask(window, "ToggleCaptureAsync"));
                correct &= Equals(pause.ToolTip, pause.Content) && Equals(pause.Content, "暂停采集");
                AwaitInProcess(InvokeTask(window, "ToggleCaptureAsync"));
                correct &= Equals(pause.ToolTip, pause.Content) && Equals(pause.Content, "继续采集");
                Set(window, "BuildPreview", (Func<BitmapSource>)(() => throw new InvalidOperationException("synthetic failure")));
                Invoke(window, "RefreshPreview");
                ArrangeContent(window, 380, 410);
                var preview = Field<Image>(window, "preview");
                var root = (System.Windows.FrameworkElement)window.Content;
                var label = Field<TextBlock>(window, "dimensions");
                double right = label.TranslatePoint(default, root).X + label.ActualWidth;
                var status = Field<TextBlock>(window, "status");
                Console.WriteLine($"{theme} pause={pause.Content} tip={pause.ToolTip} preview area={preview.Parent is System.Windows.FrameworkElement area && area.ActualHeight >= 105} height={((System.Windows.FrameworkElement)preview.Parent).ActualHeight:F2} right={right:F2}");
                Check(correct && (string)pause.Content == "继续采集" && Equals(pause.ToolTip, pause.Content),
                    theme + " initial, active and paused actions have matching tooltips");
                Check(((System.Windows.FrameworkElement)preview.Parent).ActualHeight >= 105 && right <= 380 &&
                    status.ActualHeight <= 48 && !Field<DispatcherTimer>(window, "timer").IsEnabled &&
                    new WindowInteropHelper(window).Handle == IntPtr.Zero,
                    theme + " compact failed preview leaves room to retry without clipping its message or dimensions");
            }
            finally { window.Close(); }
        }
        typeof(JieTuTie.App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null, new object[] { "浅色" });
    }

    private static void TestPauseBoundary()
    {
        var results = new System.Collections.Generic.List<(bool passed, string reason)>();
        foreach (string output in new[] { "SaveAsync", "FinishAsync" })
        {
            var window = SyntheticLongCapture();
            var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var cancel = new CancellationTokenSource();
            int saves = 0, edits = 0;
            try
            {
                var stitcher = Field<ScrollStitcher>(window, "stitcher");
                var status = Field<TextBlock>(window, "status");
                var mode = Field<Button>(window, "previewMode");
                Set(window, "SaveImage", (Func<BitmapSource, bool>)(_ => { saves++; return true; }));
                Set(window, "OpenEditor", (Func<CaptureDocument, bool>)(_ => { edits++; return false; }));
                Set(window, "paused", false);
                Set(window, "sampling", true);
                Set(window, "activeSample", cancel);
                Set(window, "sampleCompletion", pending);
                Invoke(window, "UpdatePreviewActions");
                var pausing = InvokeTask(window, "ToggleCaptureAsync");
                Check(cancel.IsCancellationRequested && !pausing.IsCompleted && !Field<Button>(window, "finish").IsEnabled &&
                    !Field<Button>(window, "save").IsEnabled, "A pending pause disables outputs before " + output);
                var delayed = InvokeTask(window, output);
                bool ignored = delayed.IsCompleted && !Field<bool>(window, "finishing") && status.Text.Contains("正在暂停");
                Set(window, "sampling", false);
                Set(window, "activeSample", null);
                Set(window, "sampleCompletion", null);
                Invoke(window, "UpdatePreviewActions");
                bool modeDisabled = !mode.IsEnabled;
                Invoke(window, "TogglePreview");
                Invoke(window, "RetryPreview");
                bool stationary = modeDisabled && !Field<bool>(window, "previewRecent") && status.Text.Contains("正在暂停");
                pending.SetResult();
                AwaitInProcess(Task.WhenAll(pausing, delayed));
                Console.WriteLine($"late {output} ignored={ignored} previewHeld={stationary} saves={saves} edits={edits} status={status.Text}");
                results.Add((ignored && saves == 0 && edits == 0 && stitcher.Height == 160 &&
                    Field<bool>(window, "paused") && status.Text.Contains("采集已暂停"), "A late disabled callback cannot queue " + output));
                results.Add((stationary && mode.IsEnabled, "The preview stays locked through pause completion before " + output));
                AwaitInProcess(InvokeTask(window, output));
                results.Add((saves == (output == "SaveAsync" ? 1 : 0) && edits == (output == "FinishAsync" ? 1 : 0) &&
                    new WindowInteropHelper(window).Handle == IntPtr.Zero && !Field<DispatcherTimer>(window, "timer").IsEnabled,
                    "One fresh action after pause yields one synthetic output for " + output));
                if (output != "SaveAsync") continue;
                Set(window, "BuildPreview", (Func<BitmapSource>)(() => throw new InvalidOperationException("Synthetic preview failure")));
                Invoke(window, "RefreshPreview");
                string feedback = AutomationProperties.GetItemStatus(mode);
                Console.WriteLine("failed preview ItemStatus=" + feedback);
                results.Add((feedback.Contains("未更新") && feedback.Contains("确认") && Field<Image>(window, "preview").Source == null,
                    "Preview failure clears the image and reports the unavailable state to assistive technology"));
            }
            finally { pending.TrySetResult(); window.Close(); }
        }
        foreach (var (passed, reason) in results) Check(passed, reason);
    }
}
