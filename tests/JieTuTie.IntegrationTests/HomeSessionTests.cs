using System;
using System.Collections;
using System.Linq;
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
    private static void TestHomeFirstViewport(App app)
    {
        var previous = app.History.ToArray();
        var oldOcr = app.Ocr;
        using var ocr = new OcrService();
        typeof(App).GetProperty("Ocr")!.SetValue(app, ocr);
        var failures = new System.Collections.Generic.List<string>();
        try
        {
            foreach (var theme in new[] { "浅色", "深色" })
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null, new object[] { theme });
                foreach (int rows in new[] { 0, 1, 10 })
                {
                    app.History.Clear();
                    for (int i = 0; i < rows; i++) app.History.Add(new CaptureDocument(Image(120, 80)));
                    var home = new HomeWindow();
                    try
                    {
                        // Content area only. Reserve space for native borders and the title bar.
                        int w = rows == 0 ? 874 : 624, h = rows == 0 ? 710 : 520;
                        ArrangeContent(home, w, h);
                        var viewport = (ScrollViewer)home.Content;
                        var clear = Field<Button>(home, "clearHistory");
                        var first = (FrameworkElement)Field<StackPanel>(home, "history").Children[0];
                        var bottom = first.TranslatePoint(new Point(0, first.ActualHeight), viewport).Y;
                        bool reached = first.ActualHeight > 0 && bottom <= h && viewport.VerticalOffset == 0 &&
                            viewport.ScrollableWidth == 0 && (rows != 0 || viewport.ScrollableHeight == 0);
                        Console.WriteLine($"{theme} {w}x{h}, rows {rows}, first row bottom {bottom:F1}, scrollable {viewport.ScrollableHeight:F1}");
                        if (!reached || clear.IsEnabled != (rows != 0) || new WindowInteropHelper(home).Handle != IntPtr.Zero)
                            failures.Add($"{theme} {rows} rows");
                    }
                    finally { home.Close(); }
                }
            }
            Check(failures.Count == 0, "Home shows the empty state or complete first session row before scrolling: " + string.Join(", ", failures));
        }
        finally
        {
            app.History.Clear();
            app.History.AddRange(previous);
            typeof(App).GetProperty("Ocr")!.SetValue(app, oldOcr);
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null, new object[] { "浅色" });
        }
    }

    private static void TestHomeSessions(App app)
    {
        var previous=app.History.ToArray();var oldOcr=app.Ocr;using var ocr=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,ocr);app.History.Clear();
        try
        {
            var doc=new CaptureDocument(Image(160,100),"自制会话");Invoke(app,"Remember",doc);var home=new HomeWindow();object Item()=>((IDictionary)FieldOrNull(home,"historyItems")!)[doc]!;
            try
            {
                var item=Item();var oldPreview=Field<Image>(item,"preview").Source;long revision=doc.Revision;doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(160,100),Color=Colors.Black});var preview=(BitmapSource)Field<Image>(item,"preview").Source;
                Check(Field<TextBlock>(item,"detail").Text.Contains("1 个标注")&&!ReferenceEquals(oldPreview,preview)&&doc.Revision==revision+1,"Home row updates its real annotation count and preview during editing");
                var pixel=new byte[4];preview.CopyPixels(new Int32Rect(80,50,1,1),pixel,4,0);Check(pixel[0]==0&&pixel[1]==0&&pixel[2]==0&&pixel[3]==255,"Home thumbnail replaces the prior image with current opaque redaction pixels");
                doc.SetCrop(new Rect(10,10,80,50));Check(Field<TextBlock>(item,"detail").Text.Contains("80 × 50")&&Field<TextBlock>(item,"title").Text.Contains("已裁剪"),"Home row reports current export dimensions and crop state");
                doc.Undo();Check(Field<TextBlock>(item,"detail").Text.Contains("160 × 100")&&!Field<TextBlock>(item,"title").Text.Contains("已裁剪"),"Undo immediately restores home row export dimensions");
                var renderer=FieldOrNull(item,"RenderThumbnail")!;Set(item,"RenderThumbnail",(Func<CaptureDocument,BitmapSource>)(_=>throw new InvalidOperationException("Self-authored preview failure")));doc.Replace(doc.Annotations[0] with{Color=Colors.Navy});
                Check(Field<Image>(item,"preview").Source==null&&Field<TextBlock>(item,"detail").Text.Contains("预览暂不可用")&&AutomationProperties.GetItemStatus(Field<Button>(item,"open")).Contains("预览暂不可用"),"Failed home refresh clears the previous preview and reports an accessible fallback");
                Invoke(app,"Remember",doc);Check(Field<Image>(item,"preview").Source==null&&Field<TextBlock>(item,"detail").Text.Contains("预览暂不可用"),"Refreshing session order preserves an existing preview failure explanation");
                Set(item,"RenderThumbnail",renderer);doc.Replace(doc.Annotations[0] with{Color=Colors.Black});Check(Field<Image>(item,"preview").Source!=null&&AutomationProperties.GetItemStatus(Field<Button>(item,"open")).Length==0,"A later successful refresh restores the preview and clears its failure status");
                Invoke(app,"Remember",new CaptureDocument(Image(20,20),"第二张"));Check(AutomationProperties.GetName(Field<Button>(item,"pin")).EndsWith("02")&&AutomationProperties.GetName(Field<Button>(item,"open")).Contains("02"),"Reordering session rows updates both action names with their new ordinal");
                Invoke(app,"Remember",doc);Check(ReferenceEquals(Item(),item),"Unchanged session rows reuse their bounded previews and subscription");
                app.ClearHistory();Check(((IDictionary)FieldOrNull(home,"historyItems")!).Count==0&&Field<Image>(item,"preview").Source==null&&Field<bool>(item,"disposed"),"Clearing history disposes row subscriptions and drops retained thumbnails");
                doc.Delete(doc.Annotations[0].Id);Check(Field<Image>(item,"preview").Source==null,"A cleared row cannot receive later document edits");
                Check(new WindowInteropHelper(home).Handle==IntPtr.Zero,"Home row tests create no native window or actual input");
                Invoke(app,"Remember",doc);item=Item();home.Close();Check(Field<bool>(item,"disposed")&&Field<Image>(item,"preview").Source==null,"Closing home unsubscribes live rows while the document may remain open elsewhere");
            }
            finally{home.Close();}
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});app.History.Clear();app.History.Add(doc);var view=new HomeWindow();
                try
                {
                    foreach(var size in new[]{new Size(890,750),new Size(640,560)})
                    {
                        ArrangeContent(view,size.Width,size.Height);((ScrollViewer)view.Content).ScrollToEnd();ArrangeContent(view,size.Width,size.Height);var row=((IDictionary)FieldOrNull(view,"historyItems")!)[doc]!;var root=(FrameworkElement)row.GetType().GetProperty("View")!.GetValue(row)!;
                        bool Fits(FrameworkElement control){var p=control.TranslatePoint(new Point(0,0),root);return control.ActualWidth>0&&control.ActualHeight>0&&p.X>=0&&p.Y>=0&&p.X+control.ActualWidth<=root.ActualWidth+.1&&p.Y+control.ActualHeight<=root.ActualHeight+.1;}
                        Check(Fits(Field<Button>(row,"open"))&&Fits(Field<Button>(row,"pin"))&&Fits(Field<Image>(row,"preview"))&&Fits(Field<TextBlock>(row,"detail"))&&new WindowInteropHelper(view).Handle==IntPtr.Zero,theme+" home row actions, preview and metadata fit the own "+size+" content layout");
                    }
                }
                finally{view.Close();}
            }
        }
        finally{app.History.Clear();app.History.AddRange(previous);typeof(App).GetProperty("Ocr")!.SetValue(app,oldOcr);}
    }
}
