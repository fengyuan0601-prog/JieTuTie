using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using JieTuTie;
using JieTuTie.Core;

internal static partial class Program
{
    private static void TestEditorGestureRecovery()
    {
        var doc=new CaptureDocument(Image(128,128),"自制拖动恢复");doc.Add(new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(10,10),End=new Point(40,40)});var editor=new EditorWindow(doc);var surface=FieldOrNull(editor,"surface")!;
        try
        {
            var original=doc.Annotations[0];surface.GetType().GetProperty("Selected")!.SetValue(surface,original);SeedEditorOcr(editor);long revision=doc.Revision;Invoke(editor,"ApplyStyle");
            Check(doc.Revision==revision&&FieldOrNull(editor,"ocrResult")!=null&&Field<TextBox>(editor,"ocrText").Text=="SELF AUTHORED EDITED RESULT","Applying an unchanged annotation style preserves OCR and document revision");
            void Draft(){Set(surface,"dragging",true);Set(surface,"original",original);Set(surface,"draft",original.Translate(new Vector(5,0)));surface.GetType().GetProperty("Selected")!.SetValue(surface,FieldOrNull(surface,"draft"));}
            Draft();((UIElement)surface).RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.LostMouseCaptureEvent});
            Check(!Field<bool>(surface,"dragging")&&FieldOrNull(surface,"draft")==null&&doc.Revision==revision,"Routed loss of mouse capture cancels the transient gesture without committing it");
            Check(ReferenceEquals(surface.GetType().GetProperty("Selected")!.GetValue(surface),original)&&Field<TextBlock>(editor,"status").Text.Contains("取消"),"Lost capture restores the original selection and gives cancellation feedback");
            bool allowed=(bool)editor.GetType().GetMethod("CanRunAction",Private)!.Invoke(editor,null)!;Check(allowed&&!((UIElement)surface).IsMouseCaptured&&new WindowInteropHelper(editor).Handle==IntPtr.Zero,"Gesture recovery unblocks commands without real mouse capture or a native window");
            Draft();doc.Replace(original with{Color=Colors.Blue});
            Check(!Field<bool>(surface,"dragging")&&FieldOrNull(surface,"draft")==null&&doc.Annotations[0].Color==Colors.Blue,"An external document revision cancels a stale gesture rather than overwriting the new edit");
            Check(((Annotation)surface.GetType().GetProperty("Selected")!.GetValue(surface)!).Color==Colors.Blue,"Selection follows the latest shared-document revision after cancellation");
        }
        finally{Set(surface,"dragging",false);editor.Close();}
    }
}
