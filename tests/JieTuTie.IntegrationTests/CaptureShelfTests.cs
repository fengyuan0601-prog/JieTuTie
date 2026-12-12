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
        }
        finally
        {
            shelf.Close();
            app.History.Clear();
            app.History.AddRange(prior);
        }
    }
}
