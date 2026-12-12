using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using JieTuTie.Core;
using JieTuTie.Imaging;

internal static partial class Program
{
    private static void TestOverlayDragKeys()
    {
        var session = DrawingSession();
        var document = Field<CaptureDocument>(session, "Document");
        var annotation = new Annotation
        {
            Kind = AnnotationKind.Rectangle, Start = new Point(20, 20), End = new Point(65, 55)
        };
        document.Add(annotation);
        annotation = document.Annotations.Single();
        Invoke(session, "SetTool", "选择");
        Invoke(session, "Begin", new Point(-80, -50));
        Invoke(session, "Move", new Point(-72, -43));
        var draft = Field<Annotation>(session, "Draft");
        var pixels = Pixels(DocumentRenderer.Render(document));
        long revision = document.Revision;

        var source = new SyntheticPresentationSource();
        KeyEventArgs Send(Key key, ModifierKeys modifiers = ModifierKeys.None)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            Invoke(session, "HandleKey", args, modifiers, null!);
            return args;
        }

        var delete = Send(Key.Delete);
        Console.WriteLine($"Overlay drag Delete: revision {revision} -> {document.Revision}, annotations {document.Annotations.Count}, draft retained {ReferenceEquals(draft, FieldOrNull(session, "Draft"))}");
        Check(delete.Handled && document.Revision == revision && document.Annotations.Single() == annotation &&
            ReferenceEquals(FieldOrNull(session, "Draft"), draft) && pixels.SequenceEqual(Pixels(DocumentRenderer.Render(document))),
            "Delete during annotation drag preserves the committed pixels and pending move");

        Check(Send(Key.Z, ModifierKeys.Control).Handled && document.Revision == revision &&
            document.CanUndo && !document.CanRedo && ReferenceEquals(FieldOrNull(session, "Draft"), draft),
            "Ctrl+Z during the drag preserves both the move and undo history");
        Check(Send(Key.Y, ModifierKeys.Control).Handled && document.Revision == revision &&
            ReferenceEquals(FieldOrNull(session, "Draft"), draft),
            "Ctrl+Y during the drag is consumed without replacing the pending move");

        Send(Key.Escape);
        Check(!Field<bool>(session, "Dragging") && FieldOrNull(session, "Draft") == null &&
            document.Revision == revision && pixels.SequenceEqual(Pixels(DocumentRenderer.Render(document))),
            "Escape cancels the pending move without changing the document");
        Check(Send(Key.Delete).Handled && document.Annotations.Count == 0,
            "Delete after cancelling the drag still deletes the selected annotation");
        document.Undo();
        Invoke(session, "Begin", new Point(-80, -50));
        Invoke(session, "Move", new Point(-72, -43));
        revision = document.Revision;
        Check(document.CanRedo && Send(Key.Y, ModifierKeys.Control).Handled && document.CanRedo &&
            document.Revision == revision && document.Annotations.Count == 1,
            "Ctrl+Y cannot redo a real pending deletion during a move");
        Send(Key.Escape);
        Check(Send(Key.Y, ModifierKeys.Control).Handled && document.Annotations.Count == 0,
            "Ctrl+Y still redoes the deletion after the drag ends");

        var raw = DrawingSession();
        Set(raw, "Document", null!);
        Set(raw, "Dragging", true);
        var selection = Field<Int32Rect>(raw, "Selection");
        var arrow = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Right)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        Invoke(raw, "HandleKey", arrow, ModifierKeys.Shift, null!);
        Check(arrow.Handled && Field<Int32Rect>(raw, "Selection") == selection,
            "Arrow keys cannot change the dimensions during a mouse selection");
    }
}
