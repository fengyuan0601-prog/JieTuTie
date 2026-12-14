using System;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Interop;
using JieTuTie;
using JieTuTie.Core;

internal static partial class Program
{
    private static void TestCaptureShelf(App app)
    {
        var prior = app.History.ToArray();
        app.History.Clear();
        var capture = new CaptureDocument(Image(96, 64), "截图");
        var imported = new CaptureDocument(Image(96, 64), "导入");
        app.History.AddRange(new[] { imported, capture });
        var shelfType = typeof(App).Assembly.GetType("JieTuTie.CaptureShelfWindow", throwOnError: true)!;
        var shelf = (System.Windows.Window)Activator.CreateInstance(shelfType,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
            binder: null, args: new object[] { app }, culture: null)!;
        try
        {
            var items = Field<WrapPanel>(shelf, "items");
            Check(items.Children.Count == 1 && ((Button)items.Children[0]).Content is Image,
                "Capture shelf renders only captured images from session history");
            var preview = ((Image)((Button)items.Children[0]).Content).Source;
            capture.Add(new Annotation { Kind = AnnotationKind.Rectangle, Start = new(3, 4), End = new(70, 40) });
            Check(items.Children.Count == 1 && !ReferenceEquals(preview, ((Image)((Button)items.Children[0]).Content).Source),
                "Capture shelf replaces the preview when the document revision changes");
            app.ClearHistory();
            Check(items.Children.Count == 0 && new WindowInteropHelper(shelf).Handle == IntPtr.Zero,
                "Clearing the session removes thumbnails without creating a native window");
            var other = new CaptureDocument(Image(120, 96), "长截图");
            app.History.AddRange(new[] { capture, imported, other });
            void Sync() => shelfType.GetMethod("Refresh", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance)!.Invoke(shelf, null);
            Sync();
            var first = (Button)items.Children[0];
            var second = (Button)items.Children[1];
            var otherImage = ((Image)second.Content).Source;
            var firstImage = ((Image)first.Content).Source;
            capture.SetCrop(new System.Windows.Rect(1, 1, 51, 43));
            Check(ReferenceEquals(items.Children[1], second) && ReferenceEquals(((Image)second.Content).Source, otherImage),
                "Editing one shelf entry keeps the neighboring button and thumbnail in place");
            Check(ReferenceEquals(items.Children[0], first) && !ReferenceEquals(firstImage, ((Image)first.Content).Source) &&
                System.Windows.Automation.AutomationProperties.GetName(first).Contains("51 × 43"),
                "The edited entry retains its button and updates both pixels and accessible dimensions");
            capture.Undo();
            Check(System.Windows.Automation.AutomationProperties.GetName(first).Contains("96 × 64"),
                "Undo restores the correct shelf dimensions");
            app.History.Reverse();
            Sync();
            Check(ReferenceEquals(items.Children[0], second) && ReferenceEquals(((Image)second.Content).Source, otherImage) &&
                System.Windows.Automation.AutomationProperties.GetName(first).Contains("截图 2，") &&
                System.Windows.Automation.AutomationProperties.GetName(second).Contains("截图 1，"),
                "Reordering the shelf updates both accessible ordinals without regenerating unchanged pixels");
            app.History.Remove(other);
            Sync();
            other.SetCrop(new System.Windows.Rect(7, 5, 43, 45));
            Check(items.Children.Count == 1 && ReferenceEquals(items.Children[0], first) &&
                System.Windows.Automation.AutomationProperties.GetName(first).Contains("截图 1，"),
                "A removed item no longer participates in shelf edits");
            app.ClearHistory();
            capture.Redo();
            Check(items.Children.Count == 0 && new WindowInteropHelper(shelf).Handle == IntPtr.Zero,
                "A removed document cannot repopulate the hidden shelf after a late edit");
        }
        finally
        {
            shelf.Close();
            app.History.Clear();
            app.History.AddRange(prior);
        }
    }
}
