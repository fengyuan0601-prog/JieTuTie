// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using JieTuTie;
using JieTuTie.Core;

internal static partial class Program
{
    private static void TestEditorTools()
    {
        var issues = new List<string>();
        foreach (var theme in new[] { "浅色", "深色" })
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null, new object[] { theme });
            var doc = new CaptureDocument(Image(900, 500));
            var editor = new EditorWindow(doc);
            try
            {
                var root = (FrameworkElement)editor.Content;
                var tools = Field<Dictionary<string, Button>>(editor, "toolButtons");
                var colors = Field<Dictionary<Color, Button>>(editor, "colorButtons");
                var lineWidth = Field<ComboBox>(editor, "widthChoice");
                var reset = Field<Button>(editor, "resetCrop");
                var undo = Field<Button>(editor, "undo");
                var viewport = Field<ScrollViewer>(editor, "viewport");
                Rect Bounds(FrameworkElement v) => v.TransformToAncestor(root).TransformBounds(new Rect(v.RenderSize));
                foreach (var (width, height) in new[] { (1150,780), (900,640), (760,500), (744,460), (1150,780) })
                {
                    ArrangeContent(editor, width, height);
                    var boxes = tools.Values.Select(Bounds).ToArray();
                    var top = Bounds(viewport).Top;
                    var tips = tools.Count(t => AutomationProperties.GetName(t.Value).Contains(t.Key) &&
                        !string.IsNullOrWhiteSpace(AutomationProperties.GetHelpText(t.Value)));
                    var id = $"{theme} {width}x{height}";
                    Console.WriteLine($"{id} view top {top:F1}, descriptions {tips}, trailing space {width - Bounds(reset).Right:F1}");
                    if (boxes.Length != 11 || colors.Count != 6 || boxes.Any(b => b.Left < 0 || b.Right > width ||
                        b.Height < 32 || b.Width < 43 || Math.Abs(boxes[0].Y-b.Y) > 1) ||
                        boxes.Zip(boxes.Skip(1)).Any(pair => pair.First.Right > pair.Second.Left))
                        issues.Add(id + " missing/wrapped tools");
                    if (tips != 11 || !AutomationProperties.GetHelpText(tools["马赛克"]).Contains("遮挡"))
                        issues.Add(id + " unclear tool help");
                    if (top > 220 || Bounds(lineWidth).Right > Bounds(undo).Left ||
                        width - Bounds(reset).Right is < 15 or > 42 ||
                        colors.Values.Any(c => Bounds(c).Right >= Bounds(lineWidth).Left ||
                            Math.Abs(Bounds(c).Y - Bounds(undo).Y) > 4))
                        issues.Add(id + " crowded or misaligned controls");
                    foreach (var item in tools)
                    {
                        item.Value.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if (Field<string>(editor, "tool") != item.Key ||
                            tools.Values.Count(b => AutomationProperties.GetItemStatus(b) == "当前选中") != 1 ||
                            AutomationProperties.GetItemStatus(item.Value) != "当前选中")
                            throw new Exception(id + " wrong active tool " + item.Key);
                    }
                }
                if (new WindowInteropHelper(editor).Handle != IntPtr.Zero || doc.Revision != 0 || doc.Annotations.Count != 0)
                    throw new Exception("Tool selection changed document or created a native window");
            }
            finally { editor.Close(); }
        }
        Check(issues.Count == 0, "Editor keeps the canvas accessible and all commands described at compact and full widths. " +
            string.Join(" / ", issues.Distinct()));
    }
}
