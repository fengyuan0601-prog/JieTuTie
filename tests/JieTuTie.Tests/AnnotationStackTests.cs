using System.Windows;
using System.Windows.Media;
using JieTuTie.Core;
using JieTuTie.Imaging;

namespace JieTuTie.Tests;
internal static partial class Program
{
    static partial void RunAnnotationStackTests()
    {
        foreach(var kind in new[]{AnnotationKind.Arrow,AnnotationKind.Number,AnnotationKind.Text,AnnotationKind.Rectangle})Test("visible redaction is selected above a later "+kind,()=>
        {
            var doc=new CaptureDocument(Solid(320,220,Colors.White));var mask=new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(40,40),End=new Point(210,160),Color=Colors.Black};doc.Add(mask);
            Point point=kind==AnnotationKind.Number?new Point(90,70):kind==AnnotationKind.Text?new Point(100,80):new Point(120,100);
            var hidden=new Annotation{Kind=kind,Start=kind is AnnotationKind.Number or AnnotationKind.Text?new Point(90,70):new Point(20,100),End=new Point(270,150),Text="保留文字",Color=Colors.Red,StrokeWidth=12};if(kind==AnnotationKind.Arrow)hidden=hidden with{End=new Point(270,100)};doc.Add(hidden);
            Equal(Colors.Black,Pixel(DocumentRenderer.Render(doc),(int)point.X,(int)point.Y));Equal(mask.Id,DocumentRenderer.HitTest(doc,point,0)?.Id);
        });
        Test("redactions retain their own reverse paint order",()=>
        {
            var doc=new CaptureDocument(Solid(320,220,Colors.White));var first=new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(40,40),End=new Point(210,160),Color=Colors.Black};var last=first with{Id=System.Guid.NewGuid(),Color=Colors.Blue};doc.Add(first);doc.Add(last);doc.Add(new Annotation{Kind=AnnotationKind.Number,Start=new Point(120,100)});
            Equal(Colors.Blue,Pixel(DocumentRenderer.Render(doc),120,100));Equal(last.Id,DocumentRenderer.HitTest(doc,new Point(120,100),0)?.Id);doc.Delete(last.Id);Equal(first.Id,DocumentRenderer.HitTest(doc,new Point(120,100),0)?.Id);
        });
        Test("removing and restoring a redaction exposes the correct underlying object",()=>
        {
            var doc=new CaptureDocument(Solid(320,220,Colors.White));var mask=new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(40,40),End=new Point(210,160),Color=Colors.Black};var arrow=new Annotation{Kind=AnnotationKind.Arrow,Start=new Point(20,100),End=new Point(270,100),Color=Colors.Red};doc.Add(mask);doc.Add(arrow);doc.Delete(mask.Id);
            Equal(arrow.Id,DocumentRenderer.HitTest(doc,new Point(120,100),0)?.Id);Equal(Colors.Red,Pixel(DocumentRenderer.Render(doc),120,100));doc.Undo();Equal(mask.Id,DocumentRenderer.HitTest(doc,new Point(120,100),0)?.Id);Equal(Colors.Black,Pixel(DocumentRenderer.Render(doc),120,100));doc.Redo();Equal(arrow.Id,DocumentRenderer.HitTest(doc,new Point(120,100),0)?.Id);
        });
    }
}
