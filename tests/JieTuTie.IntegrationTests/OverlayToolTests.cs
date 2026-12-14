// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using JieTuTie;

internal static partial class Program
{
    private static void TestOverlayTools()
    {
        var errors = new List<string>();
        foreach (string theme in new[] { "浅色", "深色" })
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null, new object[] { theme });
            foreach (var scale in new[] { 1.0, 1.5 })
            {
                using var f = new InlineTextFixture(scale: scale);
                var root = (FrameworkElement)f.Window.Content;
                var toolbar = Field<Border>(f.Window, "toolbar");
                var children = Field<WrapPanel>(f.Window, "buttons").Children.OfType<Button>().ToArray();
                var bounds = f.Monitor.Bounds;
                var box = new Int32Rect(bounds.X + 825, bounds.Y + 120, 60, 44);
                Set(f.Session, "Selection", box);
                Invoke(f.Session, "Refresh");
                ArrangeContent(f.Window, 900 / scale, 600 / scale);
                var bar = toolbar.TransformToAncestor(root).TransformBounds(new Rect(toolbar.RenderSize));
                var red = HistoryButton(f, "红");
                var black = HistoryButton(f, "黑");
                var separation = Math.Abs(red.TranslatePoint(new Point(), toolbar).Y - black.TranslatePoint(new Point(), toolbar).Y);
                var name = $"{theme} {scale}x";
                Console.WriteLine($"{name} toolbar right={bar.Right:F1}/{root.ActualWidth:F1}, ink row offset={separation:F1}");
                if (bar.Right > root.ActualWidth + .1 || bar.X < 0 || bar.Top < 20 / scale || bar.Bottom > 560 / scale)
                    errors.Add(name + " exceeds work area");
                if (separation > .1) errors.Add(name + " splits ink choices");
                if (children.Length != 20 || children.Any(b => string.IsNullOrEmpty(AutomationProperties.GetName(b)) ||
                    string.IsNullOrEmpty(AutomationProperties.GetHelpText(b)))) errors.Add(name + " missing control descriptions");
                if (AutomationProperties.GetItemStatus(red) != "当前选中") errors.Add(name + " initial ink state");
                black.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (AutomationProperties.GetItemStatus(black) != "当前选中" || AutomationProperties.GetItemStatus(red) != "")
                    errors.Add(name + " changed ink state");
                if (new WindowInteropHelper(f.Window).Handle != IntPtr.Zero) throw new InvalidOperationException("Unexpected window handle");
            }
        }

        using var hover = new InlineTextFixture();
        var session = hover.Session;
        Set(session, "HasSelection", false);
        Set(session, "Document", null);
        var area = hover.Monitor.Bounds;
        var first = new Int32Rect(area.X, area.Y, 350, 300);
        Set(session, "candidates", new[] { first, area });
        var move = session.GetType().GetMethod("Hover", Private)!.CreateDelegate<Action<Point>>(session);
        move(hover.Physical(new Point(10, 10)));
        ArrangeContent(hover.Window, 900, 600);
        var surface = Field<FrameworkElement>(hover.Window, "Surface");
        if (!surface.IsArrangeValid) throw new InvalidOperationException("Precondition: layout is pending.");
        for (int pass = 0; pass < 5; pass++)
        {
            long start = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) move(hover.Physical(new Point(12 + i % 300, 12 + i % 260)));
            long delta = GC.GetAllocatedBytesForCurrentThread() - bytes;
            Console.WriteLine($"Same target 1000 updates: {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F4} ms, allocated {delta} bytes, layout valid {surface.IsArrangeValid}");
        }
        if (!surface.IsArrangeValid || Field<Int32Rect>(session, "Selection") != first) errors.Add("unchanged hover invalidated the surface");
        move(hover.Physical(new Point(430, 110)));
        if (surface.IsArrangeValid || Field<Int32Rect>(session, "Selection") != area) errors.Add("new target did not redraw");
        Check(errors.Count == 0, "Overlay fits its work area, groups ink controls, and redraws on target changes: " + string.Join(" / ", errors));
    }
}
