using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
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
    private static bool HasDarkNumber(BitmapSource image,Point center)
    {
        var pixels=Pixels(image);int count=0;
        for(int y=(int)center.Y-14;y<(int)center.Y+14;y++)for(int x=(int)center.X-14;x<(int)center.X+14;x++){int i=(y*image.PixelWidth+x)*4;if(pixels[i]<180&&pixels[i+1]<180&&pixels[i+2]<180)count++;}
        return count>15;
    }
    private static void TestAnnotationDetails()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            var doc=new CaptureDocument(Image(400,220));var arrow=new Annotation{Kind=AnnotationKind.Arrow,Start=new Point(40,150),End=new Point(240,150),StrokeWidth=12,Color=Colors.Red};doc.Add(arrow);
            var white=new Annotation{Kind=AnnotationKind.Number,Start=new Point(50,50),Number=1,Color=Colors.White};doc.Add(white);doc.Add(new Annotation{Kind=AnnotationKind.Number,Start=new Point(140,50),Number=1000,Color=Colors.Blue});
            var editor=new EditorWindow(doc);var surface=FieldOrNull(editor,"surface")!;
            try
            {
                ArrangeContent(editor,760,500);Invoke(editor,"SelectTool","选择");
                foreach(double zoom in new[]{1.0,4})
                {
                    Invoke(editor,"SetZoom",zoom);SelectAnnotation(surface,null);var point=new Point(198,168);Invoke(surface,"BeginSelection",point,1);
                    Check((surface.GetType().GetProperty("Selected")!.GetValue(surface) as Annotation)?.Id==arrow.Id,theme+$" {zoom}x editor selects the painted arrow head outside its shaft bounds");
                    Set(surface,"start",point);Set(surface,"dragging",true);Invoke(surface,"CompleteGesture",point+new Vector(20,12));var moved=doc.Annotations.Single(a=>a.Id==arrow.Id);
                    Check(moved.Start==arrow.Start+new Vector(20,12)&&moved.End==arrow.End+new Vector(20,12)&&!Field<bool>(surface,"dragging"),theme+$" {zoom}x moving from the arrow head keeps the exact source displacement");
                    doc.Undo();bool undone=doc.Annotations.Single(a=>a.Id==arrow.Id).Start==arrow.Start;doc.Redo();bool redone=doc.Annotations.Single(a=>a.Id==arrow.Id).Start==moved.Start;doc.Undo();
                    Check(undone&&redone,theme+$" {zoom}x arrow-head movement preserves undo and redo");
                }
                Check(HasDarkNumber(DocumentRenderer.Render(doc),white.Start),theme+" actual document export contains readable ink on a white number badge");
                Set(editor,"color",Colors.White);Invoke(surface,"AddNumber",new Point(300,50));
                Check(doc.Annotations.Last().Number==1001&&HasDarkNumber(DocumentRenderer.Render(doc),new Point(300,50)),theme+" sequential numbering beyond three digits remains visible through the editor tool");
                BitmapSource? output=null;bool valid=false;Set(editor,"CopyImage",(Func<BitmapSource,Func<bool>,Task<bool>>)((image,current)=>{output=image;valid=current();return Task.FromResult(false);}));AwaitInProcess(InvokeTask(editor,"Copy"));
                Check(valid&&output?.PixelWidth==400&&output.PixelHeight==220&&HasDarkNumber(output,white.Start)&&!Field<bool>(editor,"copying"),theme+" copy callback receives full-resolution readable badges and returns to idle without clipboard access");
                Check(new WindowInteropHelper(editor).Handle==IntPtr.Zero&&!((UIElement)surface).IsMouseCaptured,theme+" annotation checks create no native window or mouse capture");
            }
            finally{Set(surface,"dragging",false);editor.Close();}
        }
        var type=typeof(CaptureOverlay).GetNestedType("Session",BindingFlags.NonPublic)!;var session=Activator.CreateInstance(type,Private|BindingFlags.Public,null,new object[]{true},null)!;
        var source=Image(400,220);var bounds=new Int32Rect(-500,-300,400,220);var inline=new CaptureDocument(source);var selected=new Annotation{Kind=AnnotationKind.Arrow,Start=new Point(40,150),End=new Point(240,150),StrokeWidth=12};inline.Add(selected);
        Set(session,"Frame",new CaptureResult(source,bounds));Set(session,"Selection",bounds);Set(session,"HasSelection",true);Set(session,"Document",inline);Set(session,"Tool","选择");Point physical=new(-302,-132);Invoke(session,"Begin",physical);
        Check(FieldOrNull(session,"Selected") is Annotation found&&found.Id==selected.Id,"Inline synthetic negative-origin selection reaches the painted arrow head");
        Invoke(session,"End",physical+new Vector(20,12));Check(inline.Annotations.Single().Start==selected.Start+new Vector(20,12)&&!Field<bool>(session,"Dragging"),"Inline arrow head drag commits the release displacement without native input");
        inline.Undo();bool original=inline.Annotations.Single().Start==selected.Start;inline.Redo();Check(original&&inline.Annotations.Single().Start==selected.Start+new Vector(20,12),"Inline arrow head drag remains reversible");
        Invoke(session,"SetTool","编号");Invoke(session,"SetColor",Colors.White);Invoke(session,"Begin",new Point(-450,-250));
        Check(inline.Annotations.Last().Number==1&&HasDarkNumber(DocumentRenderer.Render(inline),new Point(50,50))&&Application.Current.Windows.Count==0,"Inline white numbering shares the readable export path with no native windows");
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}
