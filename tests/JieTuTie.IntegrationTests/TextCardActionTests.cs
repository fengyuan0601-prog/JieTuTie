// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using JieTuTie;
using JieTuTie.Core;

internal static partial class Program
{
    private static void TestStaleTextCardActions()
    {
        var errors = new List<string>();
        foreach (string action in new[] { "完成", "取消" })
        {
            void Exercise(Window owner, CaptureDocument doc, string cardField, string inputField, Action start)
            {
                Button FindAction() => LogicalDescendants(Field<Border>(owner, cardField))
                    .OfType<Button>().Single(b => Equals(b.Content, action));
                start();
                var old = FindAction();
                Invoke(owner, "CancelTextInput");
                start();
                var current = Field<TextBox>(owner, inputField);
                current.Text = "第二次编辑\n不能丢失";
                long revision = doc.Revision;
                old.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool intact = doc.Revision == revision && doc.Annotations.Count == 0 && !doc.CanUndo &&
                    ReferenceEquals(FieldOrNull(owner, inputField), current) && current.Text == "第二次编辑\n不能丢失";
                if (!intact) errors.Add($"{cardField} retired {action}, revision {revision}->{doc.Revision}, input retained={FieldOrNull(owner, inputField)!=null}");
                else
                {
                    FindAction().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (FieldOrNull(owner, inputField) != null || (action == "取消" ? doc.Revision != revision :
                        doc.Annotations.Single().Text != "第二次编辑\n不能丢失")) errors.Add(cardField + " active " + action);
                }
                if (new WindowInteropHelper(owner).Handle != IntPtr.Zero) throw new Exception("Unexpected native handle");
            }
            var doc = new CaptureDocument(Image(180, 130));
            var editor = new EditorWindow(doc);
            try
            {
                Exercise(editor, doc, "textEditor", "editingText", () =>
                    Invoke(editor, "EditText", new Annotation { Kind = AnnotationKind.Text, Start = new Point(20, 25) }));
            }
            finally { editor.Close(); }
            using var f = new InlineTextFixture();
            Exercise(f.Window, f.Document, "textEditorCard", "textEditor", () => f.Show(new Point(20, 25)));
            using var blocked = new InlineTextFixture();
            blocked.Show(new Point(27, 18));
            var draft = Field<TextBox>(blocked.Window, "textEditor");
            draft.Text = "拖动期间保留";
            var button = LogicalDescendants(Field<Border>(blocked.Window, "textEditorCard")).OfType<Button>().Single(b => Equals(b.Content, action));
            Set(blocked.Session, "Dragging", true);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (blocked.Document.Revision != 0 || !ReferenceEquals(draft, FieldOrNull(blocked.Window, "textEditor")))
                errors.Add("dragging " + action);
        }
        Check(errors.Count == 0, "Only active text card actions can finish or cancel the current draft. " + string.Join(" / ", errors));
    }
}
