using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;

internal static partial class Program
{
    private static Button HistoryButton(InlineTextFixture fixture,string name)
        =>Field<WrapPanel>(fixture.Window,"buttons").Children.OfType<Button>().Single(button=>Equals(button.Content,name));
    private static byte[] HistoryPixels(CaptureDocument document)
    {
        BitmapSource image=DocumentRenderer.Render(document);var pixels=new byte[image.PixelWidth*image.PixelHeight*4];image.CopyPixels(pixels,image.PixelWidth*4,0);return pixels;
    }
    private static void TestOverlayHistoryActions()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            foreach(string action in new[]{"撤销","重做"})
            {
                using var fixture=new InlineTextFixture();fixture.Show(new Point(500,200));var input=Field<TextBox>(fixture.Window,"textEditor");input.Text="未完成的输入仍应保留";var source=fixture.Document.Source;long revision=fixture.Document.Revision;var selection=Field<Int32Rect>(fixture.Session,"Selection");var button=HistoryButton(fixture,action);button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(fixture.Document.Revision==revision&&fixture.Document.Annotations.Count==0&&!fixture.Document.CanUndo&&!fixture.Document.CanRedo&&ReferenceEquals(input,FieldOrNull(fixture.Window,"textEditor"))&&input.Text=="未完成的输入仍应保留"&&ReferenceEquals(source,fixture.Document.Source)&&Field<Int32Rect>(fixture.Session,"Selection")==selection&&!button.IsEnabled&&AutomationProperties.GetHelpText(button).Contains("仍保留")&&new WindowInteropHelper(fixture.Window).Handle==IntPtr.Zero,theme+" unavailable inline "+action+" preserves the same draft, source, selection and empty document history");
            }
            using(var fixture=new InlineTextFixture())
            {
                fixture.Document.Add(new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(20,20),End=new Point(200,120)});Invoke(fixture.Session,"Refresh");var source=fixture.Document.Source;var selection=Field<Int32Rect>(fixture.Session,"Selection");var pixels=HistoryPixels(fixture.Document);var undo=HistoryButton(fixture,"撤销");var redo=HistoryButton(fixture,"重做");bool before=undo.IsEnabled&&!redo.IsEnabled;undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));bool undone=fixture.Document.Annotations.Count==0&&!undo.IsEnabled&&redo.IsEnabled&&fixture.Document.CanRedo;redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(before&&undone&&fixture.Document.Revision==3&&fixture.Document.Annotations.Count==1&&undo.IsEnabled&&!redo.IsEnabled&&pixels.SequenceEqual(HistoryPixels(fixture.Document))&&ReferenceEquals(source,fixture.Document.Source)&&Field<Int32Rect>(fixture.Session,"Selection")==selection&&new WindowInteropHelper(fixture.Window).Handle==IntPtr.Zero,theme+" inline history availability follows a real annotation undo/redo round trip with identical final output");
            }
            bool protectedCallbacks=true;
            foreach(string state in new[]{"Busy","Dragging","Done"})
            {
                using var fixture=new InlineTextFixture();fixture.Document.Add(new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(20,20),End=new Point(200,120)});Set(fixture.Session,state,true);Invoke(fixture.Session,"Refresh");long revision=fixture.Document.Revision;var annotation=fixture.Document.Annotations.Single();var source=fixture.Document.Source;var undo=HistoryButton(fixture,"撤销");undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                protectedCallbacks&=fixture.Document.Revision==revision&&fixture.Document.Annotations.Count==1&&fixture.Document.Annotations[0].Id==annotation.Id&&ReferenceEquals(source,fixture.Document.Source)&&!undo.IsEnabled&&new WindowInteropHelper(fixture.Window).Handle==IntPtr.Zero;
            }
            Check(protectedCallbacks,theme+" stale inline history callbacks during busy, active gesture or completed capture cannot change confirmed annotations");
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}
