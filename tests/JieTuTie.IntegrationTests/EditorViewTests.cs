using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;

internal static partial class Program
{
    private static void ArrangeContent(Window window,double width,double height)
    {
        window.Width=width;window.Height=height;var content=(FrameworkElement)window.Content;
        for(int i=0;i<3;i++){content.Measure(new Size(width,height));content.Arrange(new Rect(0,0,width,height));content.UpdateLayout();}
    }
    private static void TestEditorViewFit()
    {
        var doc=new CaptureDocument(Image(1000,360),"合成测试");doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(10,10),End=new Point(60,60),Color=Colors.Black});var editor=new EditorWindow(doc);
        bool Fits(){var view=Field<ScrollViewer>(editor,"viewport");double scale=Field<double>(editor,"zoom");return doc.Width*scale<=view.ViewportWidth&&doc.Height*scale<=view.ViewportHeight;}
        try
        {
            ArrangeContent(editor,1150,780);double full=Field<double>(editor,"zoom");Check(Field<bool>(editor,"autoFit")&&full>0&&full<=1&&Fits(),"Initial fit shows the entire source within the measured viewport");
            Field<FrameworkElement>(editor,"ocrPanel").Visibility=Visibility.Visible;ArrangeContent(editor,1150,780);double withOcr=Field<double>(editor,"zoom");
            Check(withOcr<full&&Fits(),"Opening OCR refits the preview to the remaining workspace");
            Invoke(editor,"SetZoom",1.0);ArrangeContent(editor,760,500);Check(!Field<bool>(editor,"autoFit")&&Field<double>(editor,"zoom")==1,"Manual zoom remains unchanged when the editor is resized");
            Invoke(editor,"FitView");ArrangeContent(editor,760,500);Check(Field<bool>(editor,"autoFit")&&Fits(),"Fit can be restored in the minimum-size editor");
            var panel=Field<FrameworkElement>(editor,"ocrPanel");var outputButtons=LogicalDescendants(panel).OfType<Button>().ToArray();
            Check(outputButtons.Length==2&&outputButtons.All(b=>{var origin=b.TranslatePoint(new Point(0,0),panel);return origin.Y>=0&&origin.Y+b.ActualHeight<=panel.ActualHeight+.1;}),"OCR copy and close actions remain inside the compact panel bounds");
            var surface=FieldOrNull(editor,"surface")!;Set(surface,"dragging",true);double scale=Field<double>(editor,"zoom");Invoke(editor,"SetZoom",2.0);Invoke(editor,"FitView");Check(Field<double>(editor,"zoom")==scale,"Active gestures block manual zoom and fit commands");Set(surface,"dragging",false);
            long revision=doc.Revision;var rendered=DocumentRenderer.Render(doc);Check(doc.Revision==revision&&rendered.PixelWidth==1000&&rendered.PixelHeight==360&&IsOpaqueBlack(rendered,20,20),"View fitting preserves source resolution, document revision and opaque redaction output");
        }
        finally{Set(FieldOrNull(editor,"surface")!,"dragging",false);editor.Close();}
    }
}
