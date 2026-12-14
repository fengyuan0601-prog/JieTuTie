// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using JieTuTie.Platform;

internal static partial class Program
{
    private static void TestOverlayFirstSelection()
    {
        var type = typeof(CaptureOverlay).GetNestedType("Session", BindingFlags.NonPublic)!;
        var windowType = typeof(CaptureOverlay).GetNestedType("OverlayWindow", BindingFlags.NonPublic)!;
        var bounds = new Int32Rect(-640, -90, 960, 640);
        var monitor = new MonitorInfo(IntPtr.Zero, bounds, bounds, 1, 1, true);
        var image = Image(bounds.Width, bounds.Height);
        var errors = new List<string>();
        foreach (var actions in new[] { true, false })
        {
            var s = Activator.CreateInstance(type, Private | BindingFlags.Public, null, new object[] { actions }, null)!;
            Set(s, "Frame", new CaptureResult(image, bounds));
            var windows = Field<IList>(s, "Windows");
            var start = Stopwatch.GetTimestamp();
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var window = (Window)Activator.CreateInstance(windowType, Private | BindingFlags.Public, null, new[] { s, monitor }, null)!;
            try
            {
                windows.Add(window);
                var layer = Field<Canvas>(window, "toolbarLayer");
                int ButtonCount() => layer.Children.OfType<Border>().Select(b => b.Child).OfType<WrapPanel>()
                    .Sum(panel => panel.Children.OfType<Button>().Count());
                var initial = ButtonCount();
                var corner = new Point(bounds.X + 15, bounds.Y + 8);
                var far = corner + new Vector(180, 90);
                Invoke(s, "Hover", corner);
                ArrangeContent(window, bounds.Width, bounds.Height);
                long beforeSelect = GC.GetAllocatedBytesForCurrentThread() - bytes;
                var startup = Stopwatch.GetElapsedTime(start);
                Invoke(s, "Begin", corner);
                Invoke(s, "Move", far);
                var drag = ButtonCount();
                Invoke(s, "End", far);
                ArrangeContent(window, bounds.Width, bounds.Height);
                var selected = ButtonCount();
                var toolbar = layer.Children.OfType<Border>().SingleOrDefault(b => b.Child is WrapPanel);
                Console.WriteLine($"actions={actions}, buttons={initial}/{drag}/{selected}, startup={startup.TotalMilliseconds:F3} ms, allocated={beforeSelect}");
                if (initial != 0 || drag != 0 || selected != (actions ? 20 : 0) ||
                    (toolbar?.Visibility == Visibility.Visible) != actions) errors.Add($"toolbar lifetime actions={actions}");
                if (Field<Int32Rect>(s, "Selection") != new Int32Rect(bounds.X + 15, bounds.Y + 8, 180, 90))
                    errors.Add("selection geometry");
                if (actions)
                {
                    Invoke(s, "Begin", far);
                    if (toolbar?.Visibility != Visibility.Collapsed) errors.Add("stale actions on second drag");
                    Invoke(s, "CancelGesture");
                    if (toolbar?.Visibility != Visibility.Visible || !layer.Children.Contains(toolbar) || ButtonCount() != 20)
                        errors.Add("toolbar was lost or duplicated after cancel");
                }
                if (new WindowInteropHelper(window).Handle != IntPtr.Zero) throw new InvalidOperationException("Unexpected native window");
            }
            finally
            {
                Set(s, "Done", true);
                windows.Clear();
                window.Close();
            }
        }
        Check(errors.Count == 0, "Only create selection actions when the user finishes selecting a region. " + string.Join(", ", errors));
    }
}
