using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using JieTuTie.Core;
using JieTuTie.Imaging;
namespace JieTuTie.Tests;
internal static partial class Program
{
    static partial void RunPreviewTests()
    {
        Test("bounded preview preserves the current crop rather than outside source pixels",()=>{var doc=new CaptureDocument(Solid(400,200,Colors.Red));doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(200,0),End=new Point(400,200),Color=Colors.Black});doc.SetCrop(new Rect(200,0,200,200));var preview=DocumentRenderer.RenderPreview(doc,64,64);Equal(64,preview.PixelWidth);Equal(64,preview.PixelHeight);True(Pixels(preview).Where((_,i)=>i%4!=3).All(p=>p==0));});
        Test("preview uses final opaque redactions even after later mosaic and highlight",()=>{var doc=new CaptureDocument(Solid(128,64,Colors.Magenta));doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(128,64),Color=Color.FromArgb(1,0,0,0)});doc.Add(new Annotation{Kind=AnnotationKind.Mosaic,Start=new Point(0,0),End=new Point(128,64)});doc.Add(new Annotation{Kind=AnnotationKind.Highlight,Start=new Point(0,0),End=new Point(128,64),Color=Colors.Yellow});var preview=DocumentRenderer.RenderPreview(doc,64,32);Equal(Colors.Black,Pixel(preview,32,16));True(Pixels(preview).Where((_,i)=>i%4!=3).All(p=>p==0));});
        Test("preview follows undo and redo without changing source or revision",()=>{var doc=new CaptureDocument(Solid(40,20,Colors.Red));var source=doc.Source;doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(40,20),Color=Colors.Black});long revision=doc.Revision;Equal(Colors.Black,Pixel(DocumentRenderer.RenderPreview(doc),20,10));Equal(revision,doc.Revision);doc.Undo();Equal(Colors.Red,Pixel(DocumentRenderer.RenderPreview(doc),20,10));doc.Redo();Equal(Colors.Black,Pixel(DocumentRenderer.RenderPreview(doc),20,10));True(ReferenceEquals(source,doc.Source));});
        Test("small preview is frozen independent pixels and does not upscale tiny images",()=>{var doc=new CaptureDocument(Solid(1,1,Colors.Blue));var preview=DocumentRenderer.RenderPreview(doc);Equal(1,preview.PixelWidth);Equal(1,preview.PixelHeight);True(preview.IsFrozen&&!ReferenceEquals(doc.Source,preview));Equal(Colors.Blue,Pixel(preview,0,0));});
        Test("very tall image preview remains within its pixel allocation cap",()=>{var doc=new CaptureDocument(Solid(16,60000,Colors.Blue));var preview=DocumentRenderer.RenderPreview(doc);True(preview.PixelWidth>=1&&preview.PixelWidth<=192&&preview.PixelHeight==128);Equal(Colors.Blue,Pixel(preview,0,64));Equal(60000,doc.Source.PixelHeight);});
        Test("preview limits reject invalid dimensions before rendering",()=>{var doc=new CaptureDocument(Solid(8,8,Colors.White));Throws<ArgumentOutOfRangeException>(()=>DocumentRenderer.RenderPreview(doc,0,8));Throws<ArgumentOutOfRangeException>(()=>DocumentRenderer.RenderPreview(doc,8,513));Throws<ArgumentNullException>(()=>DocumentRenderer.RenderPreview(null!));});
        Test("normal export resolution is independent of preview limits",()=>{var doc=new CaptureDocument(Solid(640,360,Colors.White));doc.SetCrop(new Rect(20,30,400,200));var preview=DocumentRenderer.RenderPreview(doc);True(preview.PixelWidth<=192&&preview.PixelHeight<=128);var export=DocumentRenderer.Render(doc);Equal(400,export.PixelWidth);Equal(200,export.PixelHeight);Equal(96.0,export.DpiX);});
    }
}
