// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Imaging;

namespace JieTuTie.Tests;

internal static partial class Program
{
    private static int _passed, _failed;
    private static string _scratch = "";
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.SequenceEqual(new[] { "--mosaic-bench" })) { RunMosaicBenchmark(); return 0; }
        if (args.SequenceEqual(new[] { "--stroke-only" }))
        {
            RunFreehandRenderTests();
            Console.WriteLine($"RESULT: {_passed} passed, {_failed} failed");
            return _failed == 0 ? 0 : 1;
        }
        if (args.SequenceEqual(new[] { "--mosaic-only" }))
        {
            RunMosaicTests();
            Console.WriteLine($"RESULT: {_passed} passed, {_failed} failed");
            return _failed == 0 ? 0 : 1;
        }
        if (args.SequenceEqual(new[] { "--privacy-only" }))
        {
            RunPixelPrivacyTests();
            Console.WriteLine($"RESULT: {_passed} passed, {_failed} failed");
            return _failed == 0 ? 0 : 1;
        }
        if (args.SequenceEqual(new[] { "--transparency-only" }))
        {
            _scratch = Path.Combine(AppContext.BaseDirectory, "test-output");
            Directory.CreateDirectory(_scratch);
            RunTransparencyTests();
            Console.WriteLine($"RESULT: {_passed} passed, {_failed} failed");
            return _failed == 0 ? 0 : 1;
        }
        if(args.Contains("--scroll-composite-only")){RunScrollCompositeBufferTests();Console.WriteLine($"RESULT: {_passed} passed, {_failed} failed");return _failed==0?0:1;}
        var previewProbe=args.FirstOrDefault(a=>a.StartsWith("--scroll-preview-probe=",StringComparison.Ordinal));if(previewProbe!=null){RunScrollPreviewProbe(Path.GetFullPath(previewProbe.Substring("--scroll-preview-probe=".Length)));return 0;}
        var budgetProbe=args.FirstOrDefault(a=>a.StartsWith("--edit-budget-probe=",StringComparison.Ordinal));
        if(budgetProbe!=null){RunEditBudgetProbe(Path.GetFullPath(budgetProbe.Substring("--edit-budget-probe=".Length)));return 0;}
        _scratch = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(AppContext.BaseDirectory, "test-output");
        Directory.CreateDirectory(_scratch);
        Test("negative desktop origin maps to document pixels", () => Equal(new Point(80, 60), Coordinates.DesktopToDocument(new Point(-1840, -240), new Point(-1920, -300))));
        Test("per-monitor DPI maps without main-screen assumption", () => Equal(new Point(100, 80), Coordinates.PhysicalToDip(new Point(-1770, 120), new Point(-1920, 0), 144, 144)));
        Test("view zoom round trip", () => { var p = new Point(29.5, 61); Equal(p, Coordinates.ViewToDocument(Coordinates.DocumentToView(p, .625), .625)); });
        Test("invalid view scales rejected", () => Throws<ArgumentOutOfRangeException>(() => Coordinates.ViewToDocument(new Point(), 0)));
        Test("memory and dimension limits reject oversized sources", () => { Throws<ArgumentException>(() => CaptureDocument.ValidateDimensions(60001, 1)); Throws<ArgumentException>(() => CaptureDocument.ValidateDimensions(10000, 10000)); });
        Test("source is immutable with no mutation leak", () => { var w = new WriteableBitmap(Solid(4, 4, Colors.Red)); var d = new CaptureDocument(w); w.WritePixels(new Int32Rect(0, 0, 1, 1), new byte[] {255,0,0,255}, 4, 0); Equal(Colors.Red, Pixel(d.Source, 0, 0)); True(d.Source.IsFrozen); });
        Test("undo redo preserves source and restores annotations", () => { var d = new CaptureDocument(Solid(16, 16, Colors.White)); var a = Box(); d.Add(a); var source = d.Source; d.Replace(a with { End = new Point(14,14) }); d.Undo(); Equal(a.End,d.Annotations[0].End); d.Redo(); Equal(new Point(14,14),d.Annotations[0].End); True(ReferenceEquals(source,d.Source)); Equal(4L,d.Revision); });
        Test("new edit after undo clears redo", () => { var d = new CaptureDocument(Solid(16,16,Colors.White)); d.Add(Box()); d.Undo(); d.Add(Box()); True(!d.CanRedo); });
        Test("undo history limited to 100 operations", () => { var d = new CaptureDocument(Solid(16,16,Colors.White)); for(int i=0;i<101;i++) d.Add(Box()); for(int i=0;i<101;i++) d.Undo(); Equal(1,d.Annotations.Count); True(!d.CanUndo); });
        Test("freehand points are snapshotted", () => { var points = new List<Point>{new(1,1),new(4,4)}; var d = new CaptureDocument(Solid(16,16,Colors.White)); d.Add(new Annotation{Kind=AnnotationKind.Freehand,Points=points}); points[0]=new Point(15,15); Equal(new Point(1,1),d.Annotations[0].Points[0]); });
        Test("resize reverse rectangle changes visible bottom-right handle",()=>{var a=new Annotation{Kind=AnnotationKind.Rectangle,Start=new(30,40),End=new(10,20)};var resized=a.ResizeTo(new Point(50,70));Equal(new Rect(10,20,40,50),resized.Bounds);});
        Test("resize freehand transforms every stored point",()=>{var a=new Annotation{Kind=AnnotationKind.Freehand,Start=new(10,10),End=new(30,30),Points=new[]{new Point(10,10),new Point(20,15),new Point(30,30)}};var resized=a.ResizeTo(new Point(50,70));Equal(new Point(30,25),resized.Points[1]);Equal(new Rect(10,10,40,60),resized.Bounds);Equal(new Point(20,15),a.Points[1]);});
        Test("resize text and number alters rendered dimensions",()=>{var a=new Annotation{Kind=AnnotationKind.Text,Start=new(10,10),Text="中文 Hello",FontSize=24};var b=a.Bounds;var resized=a.ResizeTo(new Point(b.Left+b.Width*2,b.Top+b.Height*2));True(Math.Abs(48.0-resized.FontSize)<0.000001);True(resized.Bounds.Width>b.Width*1.9);var number=new Annotation{Kind=AnnotationKind.Number,Start=new(40,40),FontSize=24};var n=number.Bounds;var changed=number.ResizeTo(new Point(n.Left+n.Width*2,n.Top+n.Height*2));True((n.TopLeft-changed.Bounds.TopLeft).Length<0.000001);True(changed.Bounds.Width>n.Width*1.9);});
        Test("reversed rectangle and fractional crop preserve boundary", () => { var d = new CaptureDocument(Solid(16,16,Colors.White)); d.SetCrop(new Rect(new Point(9.1,8.1),new Point(2.3,3.7))); Equal(new Rect(2,3,8,6),d.CropBounds); var output=DocumentRenderer.Render(d); Equal(8,output.PixelWidth); Equal(6,output.PixelHeight); d.Undo(); Equal(new Rect(0,0,16,16),d.CropBounds); });
        Test("one pixel crop is exactly one pixel", () => { var d = new CaptureDocument(Solid(16,16,Colors.Blue)); d.SetCrop(new Rect(15,15,1,1)); var output=DocumentRenderer.Render(d); Equal(1,output.PixelWidth); Equal(Colors.Blue,Pixel(output,0,0)); });
        Test("outside crop rejected", () => { var d = new CaptureDocument(Solid(16,16,Colors.White)); Throws<ArgumentException>(()=>d.SetCrop(new Rect(50,50,2,2))); });
        Test("redaction ignores opacity and covers fractional edges", () => { var d = new CaptureDocument(Solid(16,16,Colors.Red)); d.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(2.2,2.2),End=new Point(10.1,10.1),Color=Color.FromArgb(1,0,0,0)}); var output=DocumentRenderer.Render(d); Equal(Colors.Black,Pixel(output,2,2)); Equal(Colors.Black,Pixel(output,10,10)); Equal(Colors.Red,Pixel(output,11,11)); });
        Test("mosaic cannot reveal prior redaction", () => { var d = new CaptureDocument(Solid(16,16,Colors.Red)); d.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new(0,0),End=new(16,16),Color=Colors.Black}); d.Add(new Annotation{Kind=AnnotationKind.Mosaic,Start=new(0,0),End=new(16,16)}); var output=DocumentRenderer.Render(d); Equal(Colors.Black,Pixel(output,8,8)); });
        Test("transient redaction replaces original in preview", () => { var d = new CaptureDocument(Solid(32,16,Colors.Red));var a=new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new(0,0),End=new(8,8),Color=Colors.Black};d.Add(a);var v=new DrawingVisual();using(var dc=v.RenderOpen())DocumentRenderer.Draw(dc,d,a.Translate(new Vector(16,0)));var bmp=new RenderTargetBitmap(32,16,96,96,PixelFormats.Pbgra32);bmp.Render(v);Equal(Colors.Red,Pixel(bmp,2,2));Equal(Colors.Black,Pixel(bmp,18,2)); });
        Test("redaction output contains no original colored pixels", () => { var d = new CaptureDocument(Solid(24,24,Colors.Magenta)); d.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new(0,0),End=new(24,24),Color=Colors.Black}); var output=DocumentRenderer.Render(d); var pixels=Pixels(output); for(int i=0;i<pixels.Length;i+=4){Equal((byte)0,pixels[i]);Equal((byte)0,pixels[i+1]);Equal((byte)0,pixels[i+2]);Equal((byte)255,pixels[i+3]);} });
        Test("arrow hit test excludes empty bounding-box area", () => { var d = new CaptureDocument(Solid(100,100,Colors.White)); var a = new Annotation{Kind=AnnotationKind.Arrow,Start=new(10,10),End=new(90,90)}; d.Add(a); Equal(a.Id,DocumentRenderer.HitTest(d,new Point(50,50))!.Id); True(DocumentRenderer.HitTest(d,new Point(15,85))==null); });
        Test("text renders Chinese and multiline in export", () => { var d = new CaptureDocument(Solid(200,120,Colors.White)); d.Add(new Annotation{Kind=AnnotationKind.Text,Start=new(5,5),Text="截图贴\nHello 123",Color=Colors.Black,FontSize=24}); var p=Pixels(DocumentRenderer.Render(d)); True(Enumerable.Range(0,p.Length/4).Count(i=>p[i*4]<200)>100); });
        Test("export output resolution independent from source DPI", () => { var data = Enumerable.Repeat((byte)255,40*20*4).ToArray(); var source=BitmapSource.Create(40,20,192,192,PixelFormats.Bgra32,null,data,160); var output=DocumentRenderer.Render(new CaptureDocument(source)); Equal(40,output.PixelWidth);Equal(20,output.PixelHeight);Equal(96.0,output.DpiX); });
        Test("PNG and JPEG roundtrip strip metadata", () => { foreach(string ext in new[]{"png","jpg"}) { string path=Path.Combine(_scratch,"roundtrip."+ext); ImageIO.Save(Solid(40,20,Colors.Blue),path); var image=ImageIO.Import(path); Equal(40,image.PixelWidth);Equal(20,image.PixelHeight); using var s=File.OpenRead(path);var frame=BitmapDecoder.Create(s,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];True(frame.Thumbnail==null);if(frame.Metadata is BitmapMetadata meta) True(!meta.ContainsQuery("/app1/ifd/gps")); } });
        Test("EXIF orientation 6 rotates source dimensions", () => { string path=Path.Combine(_scratch,"orientation.jpg"); var metadata=new BitmapMetadata("jpg");metadata.SetQuery("/app1/ifd/{ushort=274}",(ushort)6);var encoder=new JpegBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(Solid(40,20,Colors.Blue),null,metadata,null));using(var stream=File.Create(path))encoder.Save(stream);var image=ImageIO.Import(path);Equal(20,image.PixelWidth);Equal(40,image.PixelHeight); });
        Test("failed atomic overwrite preserves prior file and removes temp", () => { string path=Path.Combine(_scratch,"locked.png"); File.WriteAllText(path,"original"); using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None)) Throws<IOException>(()=>ImageIO.Save(Solid(4,4,Colors.Red),path)); Equal("original",File.ReadAllText(path)); True(!Directory.EnumerateFiles(_scratch,"*.tmp").Any()); });
        Test("unknown export format never overwrites file", () => { string path=Path.Combine(_scratch,"keep.txt");File.WriteAllText(path,"original");Throws<NotSupportedException>(()=>ImageIO.Save(Solid(4,4,Colors.Red),path));Equal("original",File.ReadAllText(path)); });
        Test("long image renders at 60000px dimension cap",()=>{var d=new CaptureDocument(Solid(16,60000,Colors.Blue));var image=DocumentRenderer.Render(d);Equal(60000,image.PixelHeight);Equal(Colors.Blue,Pixel(image,15,59999));});
        RunSettingsTests();
        RunSettingsProtectionTests();
        RunSettingsReadTests();
        RunEditBudgetTests();
        RunHistorySequenceTests();
        RunPreviewTests();
        RunPixelPrivacyTests();
        RunProtectedFileTests();
        RunMosaicTests();
        RunTransparencyTests();
        RunImageImportTests();
        RunImageImportBufferTests();
        RunPinRecoveryTests();
        RunAnnotationDetailTests();
        RunAnnotationStackTests();
        RunFreehandRenderTests();
        RunScrollTests();
        RunScrollCompositeBufferTests();
        RunScrollPreviewTests();
        Console.WriteLine($"RESULT: {_passed} passed, {_failed} failed");
        return _failed == 0 ? 0 : 1;
    }
    static partial void RunScrollTests();
    static partial void RunScrollPreviewTests();
    static partial void RunSettingsTests();
    static partial void RunSettingsProtectionTests();
    static partial void RunEditBudgetTests();
    static partial void RunPreviewTests();
    static partial void RunImageImportTests();
    static partial void RunAnnotationDetailTests();
    static partial void RunAnnotationStackTests();
    private static Annotation Box() => new(){Kind=AnnotationKind.Rectangle,Start=new(2,2),End=new(10,10)};
    private static BitmapSource Solid(int w,int h,Color color)
    {
        byte[] bytes=new byte[w*h*4];for(int i=0;i<bytes.Length;i+=4){bytes[i]=color.B;bytes[i+1]=color.G;bytes[i+2]=color.R;bytes[i+3]=color.A;}
        var source=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,bytes,w*4);source.Freeze();return source;
    }
    private static byte[] Pixels(BitmapSource source){if(source.Format!=PixelFormats.Bgra32)source=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);byte[] result=new byte[source.PixelWidth*source.PixelHeight*4];source.CopyPixels(result,source.PixelWidth*4,0);return result;}
    private static Color Pixel(BitmapSource source,int x,int y){var p=Pixels(source);int i=(y*source.PixelWidth+x)*4;return Color.FromArgb(p[i+3],p[i+2],p[i+1],p[i]);}
    private static void Test(string name,Action test){try{test();_passed++;Console.WriteLine("PASS "+name);}catch(Exception e){_failed++;Console.WriteLine("FAIL "+name+": "+e.GetType().Name+" "+e.Message);}}
    private static void True(bool value){if(!value)throw new Exception("Expected true");}
    private static void Equal<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
}
