using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Platform;

internal static partial class Program
{
    private static byte[] Pixels(BitmapSource image){var normalized=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);var bytes=new byte[normalized.PixelWidth*normalized.PixelHeight*4];normalized.CopyPixels(bytes,normalized.PixelWidth*4,0);return bytes;}
    private static void SelectAnnotation(object surface,Annotation? annotation)=>surface.GetType().GetProperty("Selected")!.SetValue(surface,annotation);
    private static (int right,int bottom,int count) HandleFootprint(EditorWindow editor,Annotation annotation)
    {
        double scale=Field<double>(editor,"zoom");var corner=annotation.Bounds.BottomRight;var surface=FieldOrNull(editor,"surface")!;
        var visual=new DrawingVisual();using(var dc=visual.RenderOpen())
        {
            dc.PushTransform(new MatrixTransform(scale,0,0,scale,40-corner.X*scale,40-corner.Y*scale));Invoke(surface,"OnRender",dc);dc.Pop();
        }
        var image=new RenderTargetBitmap(100,100,96,96,PixelFormats.Pbgra32);image.Render(visual);var pixels=new byte[40000];image.CopyPixels(pixels,400,0);int right=-1,bottom=-1,count=0;
        for(int y=40;y<100;y++)for(int x=40;x<100;x++){int i=y*400+x*4;if(pixels[i+3]>128&&pixels[i]>pixels[i+2]+25&&pixels[i]>pixels[i+1]+20){right=Math.Max(right,x);bottom=Math.Max(bottom,y);count++;}}
        return(right<0?0:right-40,bottom<0?0:bottom-40,count);
    }
    private static void TestSelectionInteraction()
    {
        var rows=new List<object>();var doc=new CaptureDocument(Image(900,500));var annotation=new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(100,100),End=new Point(300,220),Color=Colors.Red,StrokeWidth=3};doc.Add(annotation);var editor=new EditorWindow(doc);var surface=FieldOrNull(editor,"surface")!;
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});ArrangeContent(editor,1150,780);Invoke(editor,"SelectTool","选择");
                foreach(double scale in new[]{.05,.25,1,4,8})
                {
                    Invoke(editor,"SetZoom",scale);SelectAnnotation(surface,doc.Annotations.Single());var footprint=HandleFootprint(editor,annotation);rows.Add(new{theme,zoom=scale,rightReachDip=footprint.right,bottomReachDip=footprint.bottom,coloredPixels=footprint.count});
                    Check(footprint.right>=7&&footprint.right<=10&&footprint.bottom>=7&&footprint.bottom<=10&&footprint.count>=16,theme+$" {scale:0.##}x actual handle pixels keep a visible, bounded screen footprint");
                    SelectAnnotation(surface,null);Invoke(surface,"BeginSelection",new Point(300+6/scale,160),1);bool near=((Annotation?)surface.GetType().GetProperty("Selected")!.GetValue(surface))?.Id==annotation.Id;
                    SelectAnnotation(surface,null);Invoke(surface,"BeginSelection",new Point(300+20/scale+1.5,160),1);bool far=surface.GetType().GetProperty("Selected")!.GetValue(surface)==null;
                    Check(near&&far,theme+$" {scale:0.##}x near-stroke selection keeps a usable screen tolerance and rejects distant points");
                    SelectAnnotation(surface,doc.Annotations.Single());Point handle=new(300+4/scale,220+4/scale);long revision=doc.Revision;Set(surface,"start",handle);Invoke(surface,"BeginSelection",handle,1);Set(surface,"dragging",true);Invoke(surface,"CompleteGesture",handle);
                    Check(doc.Revision==revision&&doc.Annotations.Single().Bounds==annotation.Bounds,theme+$" {scale:0.##}x clicking the offset handle without dragging leaves the document unchanged");
                    SelectAnnotation(surface,doc.Annotations.Single());Set(surface,"start",handle);Invoke(surface,"BeginSelection",handle,1);Set(surface,"dragging",true);Invoke(surface,"CompleteGesture",handle+new Vector(4/scale,3/scale));var resized=doc.Annotations.Single();
                    Check((resized.Bounds.BottomRight-new Point(300+4/scale,220+3/scale)).Length<.001&&resized.Start==annotation.Start,theme+$" {scale:0.##}x handle drag applies the exact source delta without an initial jump");doc.Undo();
                }
            }
            Invoke(editor,"SetViewScale",.01);SelectAnnotation(surface,doc.Annotations.Single());var tiny=HandleFootprint(editor,annotation);Check(tiny.right>=7&&tiny.right<=10&&tiny.count>=16,"Auto-fit scales below manual zoom minimum still draw a visible selection handle");
            var blue=annotation with{Color=Colors.Blue,StrokeWidth=12};doc.Replace(blue);SelectAnnotation(surface,doc.Annotations.Single());var choice=Field<ComboBox>(editor,"widthChoice");long before=doc.Revision;
            Check(Field<Color>(editor,"color")==Colors.Blue&&Field<double>(editor,"strokeWidth")==12&&(double)choice.SelectedItem==12&&doc.Revision==before,"Selecting a styled object synchronizes controls without adding an edit");
            choice.SelectedItem=5.0;var afterWidth=doc.Annotations.Single();Check(afterWidth.Color==Colors.Blue&&afterWidth.StrokeWidth==5,"Changing selected line width preserves the object's existing color");
            doc.Undo();Check(doc.Annotations.Single().StrokeWidth==12&&(double)choice.SelectedItem==12&&Field<Color>(editor,"color")==Colors.Blue,"Undo restores the selected object's real style in the toolbar");doc.Redo();Check((double)choice.SelectedItem==5&&Field<Color>(editor,"color")==Colors.Blue,"Redo restores the selected style without extra edits");
            doc.Replace(blue);Set(editor,"color",Colors.Orange);Invoke(editor,"ApplyStyle");Check(doc.Annotations.Single().Color==Colors.Orange&&doc.Annotations.Single().StrokeWidth==12,"Changing selected color preserves the object's existing line width");
            doc.Replace(blue with{StrokeWidth=7});Check((double)choice.SelectedItem==7&&Field<double>(editor,"strokeWidth")==7,"A shared-document change exposes an exact nonpreset width without silently substituting one");Set(editor,"color",Colors.Green);Invoke(editor,"ApplyStyle");Check(doc.Annotations.Single().StrokeWidth==7&&doc.Annotations.Single().Color==Colors.Green,"Color changes preserve exact nonpreset line widths");
            var stable=DocumentRenderer.Render(doc);var hash=Pixels(stable);SelectAnnotation(surface,null);Invoke(editor,"SetZoom",.05);SelectAnnotation(surface,doc.Annotations.Single());var exported=DocumentRenderer.Render(doc);
            Check(hash.SequenceEqual(Pixels(exported))&&exported.PixelWidth==900&&exported.PixelHeight==500,"Selection outlines, handles and logical zoom never enter exported document pixels");
            Check(new WindowInteropHelper(editor).Handle==IntPtr.Zero&&!((UIElement)surface).IsMouseCaptured,"Selection checks leave native windows and actual mouse capture absent");
            string path=Path.Combine(AppContext.BaseDirectory,"evidence","selection-interaction.json");Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(new{scope="Own never-shown WPF drawing and explicit-point controller checks, 96 DPI. No actual keyboard/mouse/cursor, desktop, clipboard or physical DPI acceptance.",handleSamples=rows,sourceResolutionPreserved=true,nativeWindowAbsent=true},new JsonSerializerOptions{WriteIndented=true}));
        }
        finally{Set(surface,"dragging",false);editor.Close();typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});}
        TestInlineSelectionInteraction();
    }
    private static void TestInlineSelectionInteraction()
    {
        var rows=new List<object>();var sessionType=typeof(CaptureOverlay).GetNestedType("Session",BindingFlags.NonPublic)!;var windowType=typeof(CaptureOverlay).GetNestedType("OverlayWindow",BindingFlags.NonPublic)!;
        foreach(var scale in new[]{(x:1.0,y:1.0),(x:1.5,y:1.5),(x:2.0,y:2.0),(x:1.5,y:2.0)})
        {
            var session=Activator.CreateInstance(sessionType,Private|BindingFlags.Public,null,new object[]{true},null)!;var bounds=new Int32Rect(-100,-80,900,500);var image=Image(900,500);var doc=new CaptureDocument(image);var annotation=new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(100,100),End=new Point(300,220),Color=Colors.Red};doc.Add(annotation);
            Set(session,"Frame",new CaptureResult(image,bounds));Set(session,"Selection",bounds);Set(session,"HasSelection",true);Set(session,"Document",doc);Set(session,"Tool","选择");Set(session,"Selected",doc.Annotations.Single());
            var monitor=new MonitorInfo(IntPtr.Zero,bounds,bounds,scale.x,scale.y,true);var window=(Window)Activator.CreateInstance(windowType,Private|BindingFlags.Public,null,new object[]{session,monitor},null)!;var windows=(IList)FieldOrNull(session,"Windows")!;windows.Add(window);
            try
            {
                var overlay=(FrameworkElement)FieldOrNull(window,"Surface")!;overlay.Measure(new Size(900/scale.x,500/scale.y));overlay.Arrange(new Rect(0,0,900/scale.x,500/scale.y));var visual=new DrawingVisual();using(var dc=visual.RenderOpen()){dc.PushTransform(new TranslateTransform(40-300/scale.x,40-220/scale.y));Invoke(overlay,"OnRender",dc);dc.Pop();}
                var bitmap=new RenderTargetBitmap(100,100,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);var pixels=new byte[40000];bitmap.CopyPixels(pixels,400,0);int right=-1,bottom=-1,count=0;for(int y=40;y<100;y++)for(int x=40;x<100;x++){int i=y*400+x*4;if(pixels[i+3]>128&&pixels[i]>pixels[i+2]+25&&pixels[i]>pixels[i+1]+20){right=Math.Max(right,x);bottom=Math.Max(bottom,y);count++;}}
                rows.Add(new{syntheticScaleX=scale.x,syntheticScaleY=scale.y,rightReachDip=right-40,bottomReachDip=bottom-40,coloredPixels=count});Check(right-40>=7&&right-40<=10&&bottom-40>=7&&bottom-40<=10&&count>=16,$"Inline logical {scale} render retains a clear bounded handle in actual overlay drawing commands");
                Point Physical(Point point)=>point+new Vector(bounds.X,bounds.Y);
                Set(session,"Selected",null);var near=Physical(new Point(300+6*scale.x,160));Invoke(session,"Begin",near);Invoke(session,"End",near);bool found=FieldOrNull(session,"Selected") is Annotation hit&&hit.Id==annotation.Id;
                Set(session,"Selected",null);var far=Physical(new Point(300+20*Math.Max(scale.x,scale.y)+1.5,160));Invoke(session,"Begin",far);Invoke(session,"End",far);Check(found&&FieldOrNull(session,"Selected")==null,$"Inline logical {scale} selection accepts near strokes and rejects distant points");
                Set(session,"Selected",doc.Annotations.Single());Point handle=Physical(new Point(300+4*scale.x,220+4*scale.y));long revision=doc.Revision;Invoke(session,"Begin",handle);Invoke(session,"End",handle);Check(doc.Revision==revision,$"Inline logical {scale} handle click does not create a document edit");
                Set(session,"Selected",doc.Annotations.Single());Invoke(session,"Begin",handle);Invoke(session,"End",handle+new Vector(4*scale.x,3*scale.y));var resized=doc.Annotations.Single();Check((resized.Bounds.BottomRight-new Point(300+4*scale.x,220+3*scale.y)).Length<.001,$"Inline logical {scale} resize preserves the clicked handle offset and exact source delta");
                Check(new WindowInteropHelper(window).Handle==IntPtr.Zero&&!window.IsMouseCaptured,$"Inline logical {scale} fixture remains never shown and owns no native capture");
            }
            finally{Set(session,"Dragging",false);Set(session,"Done",true);windows.Clear();window.Close();}
        }
        string path=Path.Combine(AppContext.BaseDirectory,"evidence","inline-selection-interaction.json");Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(new{scope="Self-authored pixels, own never-shown overlay surfaces/windows and synthetic monitor metadata, including unequal axis scales. Explicit points only. This is logical scaling, not physical DPI/multiple-display or real pointer acceptance.",handleSamples=rows,nativeWindowsAbsent=true},new JsonSerializerOptions{WriteIndented=true}));
    }
}
