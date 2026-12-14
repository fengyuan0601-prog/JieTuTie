using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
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
    private static void TestPendingOverlayCommands()
    {
        var source = new SyntheticPresentationSource();
        var errors = new System.Collections.Generic.List<string>();
        foreach (var key in new[] { Key.LeftCtrl, Key.RightCtrl, Key.Z, Key.Y })
        {
            using var fixture = new InlineTextFixture();
            fixture.Show(new Point(320, 210));
            var input = Field<TextBox>(fixture.Window, "textEditor");
            input.Text = "待提交文字";
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            Invoke(fixture.Session, "HandleKey", args, ModifierKeys.Control, HistoryButton(fixture, "黑"));
            bool retained = fixture.Document.Revision == 0 && !fixture.Document.CanRedo &&
                fixture.Document.Annotations.Count == 0 && ReferenceEquals(input, FieldOrNull(fixture.Window, "textEditor")) &&
                input.Text == "待提交文字" && new WindowInteropHelper(fixture.Window).Handle == IntPtr.Zero;
            if (!retained || (key is Key.Z or Key.Y && !args.Handled))
                errors.Add($"{key}: revision {fixture.Document.Revision}, count {fixture.Document.Annotations.Count}, redo {fixture.Document.CanRedo}");
        }
        foreach (string state in new[] { "Busy", "Dragging", "Done" })
        {
            using var fixture = new InlineTextFixture();
            var doc = fixture.Document;
            doc.Add(new Annotation { Kind = AnnotationKind.Rectangle, Start = new(8,8), End = new(48,48) });
            var original = doc.Annotations.Single();
            Set(fixture.Session, "Selected", original);
            var color = Field<System.Windows.Media.Color>(fixture.Session, "AnnotationColor");
            Set(fixture.Session, state, true);
            HistoryButton(fixture, "黑").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (doc.Revision != 1 || !ReferenceEquals(original, doc.Annotations.Single()) ||
                Field<System.Windows.Media.Color>(fixture.Session, "AnnotationColor") != color ||
                new WindowInteropHelper(fixture.Window).Handle != IntPtr.Zero)
                errors.Add($"{state}: revision {doc.Revision}, ink {doc.Annotations.Single().Color}");
        }
        Check(errors.Count == 0, "Control, unavailable history and late ink commands preserve the draft and annotation: " + string.Join(" / ", errors));
        using var active = new InlineTextFixture();
        var document = active.Document;
        document.Add(new Annotation { Kind = AnnotationKind.Rectangle, Start = new(2, 3), End = new(51, 68) });
        var before = HistoryPixels(document);
        bool Press(Key key, IInputElement? focus = null)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            Invoke(active.Session, "HandleKey", args, ModifierKeys.Control, focus!);
            return args.Handled;
        }
        Check(Press(Key.Z) && document.Annotations.Count == 0 && document.CanRedo &&
            Press(Key.Y) && document.Revision == 3 && HistoryPixels(document).SequenceEqual(before),
            "Enabled history shortcuts undo and redo exactly one annotation and restore all pixels");
        active.Show(new Point(220, 170));
        var editor = Field<TextBox>(active.Window, "textEditor");
        editor.Text = "输入中的文字";
        Check(!Press(Key.Z, editor) && document.Revision == 3 && ReferenceEquals(editor, FieldOrNull(active.Window,"textEditor")),
            "Focused text input keeps native control of its own undo shortcut");
        Check(Press(Key.Z) && document.Revision == 5 && document.CanRedo && HistoryPixels(document).SequenceEqual(before) &&
            Press(Key.Y) && document.Annotations.Last().Text == "输入中的文字" &&
            new WindowInteropHelper(active.Window).Handle == IntPtr.Zero,
            "An eligible shortcut can commit a pending draft and undo it without losing redo");
    }

    private static void TestOverlayHistoryActions()
    {
        TestPendingOverlayCommands();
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
