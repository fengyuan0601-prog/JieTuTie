using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Platform;

internal static partial class Program
{
    private static bool StackPixelIs(CaptureDocument doc,int x,int y,Color color)
    {
        var pixel=new byte[4];DocumentRenderer.Render(doc).CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0);return pixel[0]==color.B&&pixel[1]==color.G&&pixel[2]==color.R&&pixel[3]==255;
    }
    private static (CaptureDocument doc,Annotation mask,Annotation arrow) StackedDocument()
    {
        var doc=new CaptureDocument(Image(400,220));var mask=new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(40,40),End=new Point(210,160),Color=Color.FromRgb(23,35,61)};var arrow=new Annotation{Kind=AnnotationKind.Arrow,Start=new Point(20,100),End=new Point(270,100),Color=Colors.Red,StrokeWidth=12};doc.Add(mask);doc.Add(arrow);doc.Add(new Annotation{Kind=AnnotationKind.Number,Start=new Point(90,70),Color=Colors.White});return(doc,mask,arrow);
    }
    private static void TestAnnotationStack()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var (doc,mask,arrow)=StackedDocument();var editor=new EditorWindow(doc);var surface=FieldOrNull(editor,"surface")!;
            try
            {
                ArrangeContent(editor,760,500);Invoke(editor,"SelectTool","选择");Invoke(editor,"SetZoom",1.0);Point point=new(120,100);Invoke(surface,"BeginSelection",point,1);
                Check(surface.GetType().GetProperty("Selected")!.GetValue(surface) is Annotation selected&&selected.Id==mask.Id&&Field<Color>(editor,"color")==mask.Color&&new WindowInteropHelper(editor).Handle==IntPtr.Zero,theme+" clicking the visible redaction selects its own object and toolbar style");
                Set(surface,"start",point);Set(surface,"dragging",true);Invoke(surface,"CompleteGesture",point+new Vector(180,0));
                Check(doc.Annotations.Single(a=>a.Id==mask.Id).Start==mask.Start+new Vector(180,0)&&doc.Annotations.Single(a=>a.Id==arrow.Id).Start==arrow.Start&&StackPixelIs(doc,120,100,Colors.Red)&&StackPixelIs(doc,270,100,mask.Color),theme+" moving the visible redaction moves only the cover and redraws flattened pixels");
                Invoke(editor,"UndoEdit");bool undo=StackPixelIs(doc,120,100,mask.Color);Invoke(editor,"RedoEdit");bool redo=StackPixelIs(doc,120,100,Colors.Red);Invoke(editor,"UndoEdit");
                Check(undo&&redo&&doc.Annotations.Single(a=>a.Id==mask.Id).Start==mask.Start,theme+" redaction selection and move remain consistent through undo and redo");
                Invoke(editor,"DeleteSelected");bool removed=doc.Annotations.All(a=>a.Id!=mask.Id)&&doc.Annotations.Any(a=>a.Id==arrow.Id)&&StackPixelIs(doc,120,100,Colors.Red);Invoke(editor,"UndoEdit");
                Check(removed&&doc.Annotations.Any(a=>a.Id==mask.Id)&&StackPixelIs(doc,120,100,mask.Color)&&!((UIElement)surface).IsMouseCaptured,theme+" delete targets the visible cover and undo restores its opaque pixels without native input");
            }
            finally{Set(surface,"dragging",false);editor.Close();}
        }
        var (inline,cover,under)=StackedDocument();var type=typeof(CaptureOverlay).GetNestedType("Session",BindingFlags.NonPublic)!;var session=Activator.CreateInstance(type,Private|BindingFlags.Public,null,new object[]{true},null)!;var bounds=new Int32Rect(-500,-300,400,220);
        Set(session,"Frame",new CaptureResult(inline.Source,bounds));Set(session,"Selection",bounds);Set(session,"HasSelection",true);Set(session,"Document",inline);Set(session,"Tool","选择");Point physical=new(-380,-200);Invoke(session,"Begin",physical);
        Check(FieldOrNull(session,"Selected") is Annotation selectedCover&&selectedCover.Id==cover.Id,"Inline synthetic negative-origin click selects the visible cover over a later arrow");
        Invoke(session,"End",physical+new Vector(180,0));Check(inline.Annotations.Single(a=>a.Id==cover.Id).Start==cover.Start+new Vector(180,0)&&inline.Annotations.Single(a=>a.Id==under.Id).Start==under.Start&&StackPixelIs(inline,120,100,Colors.Red),"Inline cover movement preserves the covered object's own coordinates");
        inline.Undo();bool restored=StackPixelIs(inline,120,100,cover.Color);inline.Redo();bool redone=StackPixelIs(inline,120,100,Colors.Red);inline.Undo();Check(restored&&redone,"Inline cover movement is reversible in both model and flattened pixels");
        inline.Delete(cover.Id);Set(session,"Selected",null);Invoke(session,"Begin",physical);Invoke(session,"End",physical);
        Check(FieldOrNull(session,"Selected") is Annotation visible&&visible.Id==under.Id&&Application.Current.Windows.Count==0&&!Field<bool>(session,"Dragging"),"Inline cover removal exposes the correct underlying arrow with no native windows");
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}
