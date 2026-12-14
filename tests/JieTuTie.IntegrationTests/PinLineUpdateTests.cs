// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;
using JieTuTie.Platform;

internal static partial class Program
{
    // No display discovery, settings event registration, popup, clipboard or shown window.
    private static PinWindow UnshownPin(CaptureDocument doc)
    {
        var bounds = new Int32Rect(0, 0, 1920, 1080);
        Func<MonitorInfo> fixedMonitor = () => new MonitorInfo(IntPtr.Zero, bounds, bounds, 1, 1, true);
        return (PinWindow)Activator.CreateInstance(typeof(PinWindow), Private, null, new object[] { doc, fixedMonitor }, null)!;
    }

    private static void TestPinLineUpdates()
    {
        var observations = new System.Collections.Generic.List<(bool valid, string description)>();
        foreach (string theme in new[] { "浅色", "深色" })
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null, new object[] { theme });
            var doc = new CaptureDocument(Image(480, 1220));
            var pin = UnshownPin(doc);
            var lines = Enumerable.Range(0, 60).Select(i => new OcrLine("第 " + (i + 1) + " 行", new Rect(10, 5+i*20, 400, 15), .99)).ToArray();
            var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                Set(pin, "Notify", (Action<string>)(_ => { }));
                Set(pin, "ocr", new OcrResult(doc.Revision, string.Join("\n", lines.Select(l => l.Text)), lines));
                Set(pin, "selecting", true);
                Invoke(pin, "DrawLines");
                var overlay = Field<Canvas>(pin, "textOverlay");
                var menu = Field<MenuItem>(pin, "textMenu");
                var rows = overlay.Children.Cast<Border>().ToArray();
                Func<bool>? guard = null;
                Set(pin, "CopyText", (Func<string, Func<bool>, Task<bool>>)((_, current) => { guard = current; return pending.Task; }));
                Set(pin, "CopyImage", (Func<BitmapSource, Func<bool>, Task<bool>>)((_, current) => Task.FromResult(current())));
                Task Line(int i) => InvokeTaskWithArgument(pin, "CopyLineAsync", lines[i]);
                var older = Line(10);
                if (!AutomationProperties.GetItemStatus(menu).Contains("第 11 行") || guard?.Invoke() != true)
                    throw new Exception("Expected a pending line copy");
                AwaitInProcess(InvokeTask(pin, "CopyImageAsync"));
                pending.SetResult(false);
                AwaitInProcess(older);
                string status = AutomationProperties.GetItemStatus(menu);
                int reused = rows.Where((row, i) => ReferenceEquals(row, overlay.Children[i])).Count();
                Console.WriteLine($"{theme}: status={status}, original rows={reused}/{rows.Length}");
                Set(pin, "CopyText", (Func<string, Func<bool>, Task<bool>>)((_, current) => Task.FromResult(current())));
                var statusProperty = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(
                    AutomationProperties.ItemStatusProperty, typeof(MenuItem))!;
                var feedback = new System.Collections.Generic.List<string>();
                EventHandler observe = (_, _) => feedback.Add(AutomationProperties.GetItemStatus(menu));
                statusProperty.AddValueChanged(menu, observe);
                try
                {
                    AwaitInProcess(Line(0));
                    Set(pin, "CopyText", (Func<string, Func<bool>, Task<bool>>)((_, _) => Task.FromResult(false)));
                    AwaitInProcess(Line(1));
                    Set(pin, "CopyText", (Func<string, Func<bool>, Task<bool>>)((_, current) => Task.FromResult(current())));
                    AwaitInProcess(Line(2));
                }
                finally { statusProperty.RemoveValueChanged(menu, observe); }
                Check(feedback.Count == 3 && feedback[0].Contains("已复制第 1 行") &&
                    feedback[1].Contains("失败") && feedback[2].Contains("已复制第 3 行"),
                    theme + " an immediate copy result updates the menu once without a transient wait status");
                int[] order = { 0, 59, 27, 0, 27, 36, 9, 36, 36, 59 };
                foreach (int i in order) AwaitInProcess(Line(i));
                var badge = Field<Border>(pin, "copyFeedbackBadge");
                for (int k = 0; k < 7; k++)
                {
                    long bytes = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                    foreach (int i in order) AwaitInProcess(Line(i));
                    long cost = GC.GetAllocatedBytesForCurrentThread() - bytes;
                    Console.WriteLine($"{theme} 10 selections {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F4} ms, {cost} B");
                }
                Border Stroke(int index) => (Border)((Border)overlay.Children[index]).Child;
                Check(ReferenceEquals(badge, FieldOrNull(pin, "copyFeedbackBadge")) && overlay.Children.Count == 61,
                    theme + " pinned line changes reuse one status badge");
                observations.Add((guard?.Invoke() == false && status.Contains("图片") && !status.Contains("正在") && !status.Contains("第 11 行"),
                    theme + " image copy superseding a row clears the stale pending menu and accessibility message (" + status + ")"));
                observations.Add((rows.Length == 60 && reused == rows.Length &&
                    rows.Select((row, i) => ReferenceEquals(row, overlay.Children[i]) && Stroke(i).BorderThickness == new Thickness(i == 59 ? 2 : 1)).All(b => b) &&
                    AutomationProperties.GetItemStatus(rows[59]).Contains("第 60 行") &&
                    AutomationProperties.GetItemStatus(rows[36]).Contains("点击复制") &&
                    doc.Revision == 0 && new WindowInteropHelper(pin).Handle == IntPtr.Zero && !pin.ContextMenu.IsOpen,
                    theme + " copying changes feedback only for the active and prior rows, without recreating unrelated controls"));
                Set(pin, "CopyImage", (Func<BitmapSource, Func<bool>, Task<bool>>)((_, _) => Task.FromResult(false)));
                AwaitInProcess(InvokeTask(pin, "CopyImageAsync"));
                Check(AutomationProperties.GetItemStatus(menu).Contains("重试") && overlay.Children.Count == 60 &&
                    FieldOrNull(pin, "copyFeedbackBadge") == null && Stroke(59).BorderThickness == new Thickness(1),
                    theme + " failed image copy clears copied row feedback and leaves selection available");
                AwaitInProcess(Line(8));
                Check(AutomationProperties.GetItemStatus(menu).Contains("第 9 行") && Stroke(8).BorderThickness == new Thickness(2),
                    theme + " line copy is available again after an image output failure");
                Invoke(pin, "StopSelecting");
                Check(overlay.Children.Count == 0 && FieldOrNull(pin, "ocr") == null && FieldOrNull(pin, "selectedOcrLine") == null,
                    theme + " exiting text selection removes reused highlights and recognition data");
            }
            finally { pending.TrySetResult(false); pin.Close(); }
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null, new object[] { "浅色" });
        foreach (var (valid, description) in observations) Check(valid, description);
    }
}
