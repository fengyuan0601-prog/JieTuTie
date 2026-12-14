using System;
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
    private static object DrawingSession()
    {
        var type=typeof(CaptureOverlay).GetNestedType("Session",BindingFlags.NonPublic)!;var session=Activator.CreateInstance(type,Private|BindingFlags.Public,null,new object[]{true},null)!;
        Set(session,"Frame",new CaptureResult(Image(128,128),new Int32Rect(-100,-80,128,128)));Set(session,"Selection",new Int32Rect(-100,-80,128,128));Set(session,"HasSelection",true);Set(session,"Document",new CaptureDocument(Image(128,128)));return session;
    }
    private static void SeedEditorDrawing(EditorWindow editor,string tool,Point start,Annotation? original=null,bool resize=false)
    {
        Set(editor,"tool",tool);var surface=FieldOrNull(editor,"surface")!;Set(surface,"start",start);Set(surface,"points",new List<Point>{start});Set(surface,"draft",null);Set(surface,"original",original);Set(surface,"resizing",resize);Set(surface,"redactionNotified",false);Set(surface,"pointLimitNotified",false);Set(surface,"dragging",true);
    }
    private static void TestGestureCommit()
    {
        TestUnchangedHandlesAndShapePaths();
        var doc=new CaptureDocument(Image(128,128));var editor=new EditorWindow(doc);var surface=FieldOrNull(editor,"surface")!;
        try
        {
            foreach(string theme in new[]{"浅色","深色"})
            {
                typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});ArrangeContent(editor,760,500);var root=(FrameworkElement)editor.Content;
                var actions=LogicalDescendants(root).OfType<Button>().Where(button=>button.Content is string label&&new[]{"撤销","重做","删除选中","取消裁剪"}.Contains(label)).ToArray();var locations=actions.Select(button=>button.TranslatePoint(new Point(0,0),root)).ToArray();
                Check(actions.Length==4&&locations.Max(point=>point.Y)-locations.Min(point=>point.Y)<1&&actions.Select((button,index)=>locations[index].X+button.ActualWidth<=root.ActualWidth+.1).All(value=>value),theme+" compact editor keeps all style actions on one row without losing controls");
            }
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
            SeedEditorDrawing(editor,"画笔",new Point(20,20));Invoke(surface,"CompleteGesture",new Point(20,20));var dot=doc.Annotations.Single();var output=DocumentRenderer.Render(doc);
            Check(dot.Kind==AnnotationKind.Freehand&&dot.Points.Count==1&&dot.Points[0]==new Point(20,20)&&DocumentRenderer.HitTest(doc,new Point(20,20))?.Id==dot.Id,"Editor one-click pen produces a selectable one-point stroke");
            var bytes=new byte[4];output.CopyPixels(new Int32Rect(20,20,1,1),bytes,4,0);Check(bytes[2]>bytes[0]&&bytes[3]==255,"One-point pen exports an opaque colored dot rather than an unchanged source");
            doc.Undo();Check(doc.Annotations.Count==0,"Pen click undo removes its one-point stroke");doc.Redo();Check(doc.Annotations.Single().Points.Count==1,"Pen click redo restores its committed independent point snapshot");
            foreach(string tool in new[]{"矩形","椭圆","箭头","遮挡","画笔"})
            {
                SeedEditorDrawing(editor,tool,new Point(10,10));Invoke(surface,"UpdateDraft",new Point(20,20));Invoke(surface,"CompleteGesture",new Point(80,70));var accepted=doc.Annotations.Last();
                Check(accepted.Start==new Point(10,10)&&accepted.End==new Point(80,70)&&!Field<bool>(surface,"dragging")&&FieldOrNull(surface,"draft")==null,tool+" editor completion uses the release coordinate and clears its active draft");
            }
            var pen=doc.Annotations.Last();var saved=pen.Points.ToArray();SeedEditorDrawing(editor,"画笔",new Point(5,5));Invoke(surface,"UpdateDraft",new Point(12,12));surface.GetType().GetMethod("CancelGesture")!.Invoke(surface,null);Check(pen.Points.SequenceEqual(saved),"Later mutable draft edits and cancellation cannot mutate committed pen points");
            long revision=doc.Revision;SeedEditorDrawing(editor,"矩形",new Point(5,5));Invoke(surface,"CompleteGesture",new Point(5,5));Check(doc.Revision==revision,"A zero-size non-pen gesture still creates no annotation or undo revision");
            var original=doc.Annotations.First(a=>a.Kind==AnnotationKind.Rectangle);SeedEditorDrawing(editor,"选择",new Point(10,10),original);Invoke(surface,"UpdateDraft",new Point(20,20));Invoke(surface,"CompleteGesture",new Point(30,40));Check(doc.Annotations.Single(a=>a.Id==original.Id).Start==original.Start+new Vector(20,30),"Moving an object includes the release displacement after the final move event");
            original=doc.Annotations.First(a=>a.Kind==AnnotationKind.Rectangle);SeedEditorDrawing(editor,"选择",original.Bounds.BottomRight,original,true);Invoke(surface,"CompleteGesture",new Point(125,120));Check(doc.Annotations.Single(a=>a.Id==original.Id).Bounds.BottomRight==new Point(125,120),"Object resizing commits the final release corner without requiring another move event");
            Check(new WindowInteropHelper(editor).Handle==IntPtr.Zero&&!((UIElement)surface).IsMouseCaptured,"Editor commit checks use explicit controller points and no native window or actual mouse capture");
        }
        finally{Set(surface,"dragging",false);editor.Close();}
        var session=DrawingSession();var inline=Field<CaptureDocument>(session,"Document");Invoke(session,"SetTool","画笔");Invoke(session,"Begin",new Point(-80,-60));Invoke(session,"End",new Point(-80,-60));var inlineDot=inline.Annotations.Single();
        Check(inlineDot.Points.Count==1&&inlineDot.Points[0]==new Point(20,20)&&((Annotation)FieldOrNull(session,"Selected")!).Points.Count==1,"Inline pen click preserves its point and selected handle after draft cleanup at a negative synthetic origin");
        Invoke(session,"Begin",new Point(-90,-70));Invoke(session,"Move",new Point(-70,-50));Invoke(session,"End",new Point(-40,-30));var line=inline.Annotations.Last();var snapshot=line.Points.ToArray();
        Check(snapshot.SequenceEqual(new[]{new Point(10,10),new Point(30,30),new Point(60,50)})&&((Annotation)FieldOrNull(session,"Selected")!).Points.SequenceEqual(snapshot),"Inline pen includes the release sample and selection uses the committed points");
        Invoke(session,"Begin",new Point(-95,-75));Invoke(session,"End",new Point(-90,-70));Check(line.Points.SequenceEqual(snapshot),"A subsequent inline stroke cannot modify the previous committed point list");
        Invoke(session,"SetTool","遮挡");Invoke(session,"SetColor",Colors.Black);Invoke(session,"Begin",new Point(-90,-70));Invoke(session,"Move",new Point(-80,-60));Invoke(session,"End",new Point(-30,-20));Check(inline.Annotations.Last().End==new Point(70,60)&&IsOpaqueBlack(DocumentRenderer.Render(inline),60,50),"Inline redaction keeps its release corner and opaque final pixels");
        var capped=DrawingSession();Invoke(capped,"SetTool","画笔");Invoke(capped,"Begin",new Point(-80,-60));var list=Field<List<Point>>(capped,"annotationPoints");while(list.Count<100000)list.Add(new Point(30,30));Invoke(capped,"End",new Point(-10,10));var limited=Field<CaptureDocument>(capped,"Document").Annotations.Single();
        Check(limited.Points.Count==100000&&limited.Points[^1]==new Point(90,90)&&Field<string>(capped,"Message").Contains("仅更新终点"),"Inline point budget preserves a final endpoint and explicitly explains its sampling limit");
        var limitedDoc=(CaptureDocument)Activator.CreateInstance(typeof(CaptureDocument),Private|BindingFlags.Public,null,new object[]{Image(128,128),"拒绝笔迹",192L,4096L},null)!;var rejected=new EditorWindow(limitedDoc);var rejectedSurface=FieldOrNull(rejected,"surface")!;
        try{SeedEditorDrawing(rejected,"画笔",new Point(20,20));Invoke(rejectedSurface,"CompleteGesture",new Point(20,20));Check(limitedDoc.Revision==0&&limitedDoc.Annotations.Count==0&&!Field<bool>(rejectedSurface,"dragging")&&FieldOrNull(rejectedSurface,"draft")==null&&Field<TextBlock>(rejected,"status").Text.Contains("容量预算"),"A rejected pen commit preserves the document and returns to an idle recoverable state");}finally{Set(rejectedSurface,"dragging",false);rejected.Close();}
    }
    private static void TestUnchangedHandlesAndShapePaths()
    {
        var errors = new List<string>();
        foreach (var kind in new[] { AnnotationKind.Rectangle, AnnotationKind.SolidRedaction })
        {
            foreach (bool roundTrip in new[] { false, true })
            {
                var session = DrawingSession();
                var doc = Field<CaptureDocument>(session, "Document");
                doc.Add(new Annotation { Kind = kind, Start = new Point(84, 80), End = new Point(14, 23) });
                doc.Add(new Annotation { Start = new Point(5, 6), End = new Point(10, 10) });
                doc.Undo();
                var selected = doc.Annotations.Single();
                var revision = doc.Revision;
                var expected = HistoryPixels(doc);
                var editor = new EditorWindow(doc);
                var surface = FieldOrNull(editor, "surface")!;
                try
                {
                    SelectAnnotation(surface, selected);
                    SeedEditorOcr(editor);
                    var corner = selected.Bounds.BottomRight - new Vector(1, 1);
                    Set(surface, "start", corner);
                    Invoke(surface, "BeginSelection", corner, 1);
                    Set(surface, "dragging", true);
                    if (!Field<bool>(surface, "resizing")) throw new InvalidOperationException("Test missed the resize handle.");
                    if (roundTrip) Invoke(surface, "UpdateDraft", corner + new Vector(11, 14));
                    Invoke(surface, "CompleteGesture", corner);
                    bool ocrCleared = FieldOrNull(editor, "ocrResult") == null;
                    if (doc.Revision != revision || !doc.CanRedo || !ReferenceEquals(selected, doc.Annotations.Single()) ||
                        !HistoryPixels(doc).SequenceEqual(expected) || ocrCleared != (kind == AnnotationKind.SolidRedaction && roundTrip))
                        errors.Add($"editor {kind} loop={roundTrip} rev={doc.Revision} redo={doc.CanRedo} ocrCleared={ocrCleared}");
                    if (new WindowInteropHelper(editor).Handle != IntPtr.Zero) throw new InvalidOperationException("Unexpected HWND.");
                }
                finally { Set(surface, "dragging", false); editor.Close(); }

                // Repeat independently in overlay coordinates. The starting and ending
                // physical point is one pixel inside the bottom-right resize handle.
                doc = new CaptureDocument(Image(128, 128));
                Set(session, "Document", doc);
                doc.Add(selected);
                doc.Add(new Annotation { Start = new Point(5, 6), End = new Point(10, 10) });
                doc.Undo();
                selected = doc.Annotations.Single();
                Invoke(session, "SetTool", "选择");
                Set(session, "Selected", selected);
                var physical = selected.Bounds.BottomRight - new Vector(101, 81);
                Invoke(session, "Begin", physical);
                if (!Field<bool>(session, "resizing")) throw new InvalidOperationException("Test missed the overlay handle.");
                if (roundTrip) Invoke(session, "Move", physical + new Vector(11, 14));
                Invoke(session, "End", physical);
                if (doc.Revision != revision || !doc.CanRedo || !ReferenceEquals(selected, doc.Annotations.Single()) ||
                    !ReferenceEquals(selected, FieldOrNull(session, "Selected")) || !HistoryPixels(doc).SequenceEqual(expected))
                    errors.Add($"overlay {kind} loop={roundTrip} rev={doc.Revision} redo={doc.CanRedo}");
            }
        }
        var probe = new EditorWindow(new CaptureDocument(Image(128,128)));
        var canvas = FieldOrNull(probe, "surface")!;
        try
        {
            foreach (var tool in new[] { "矩形", "裁剪", "高亮", "马赛克", "遮挡", "箭头", "椭圆" })
            {
                SeedEditorDrawing(probe, tool, new Point(2, 3));
                for (int i = 0; i < 256; ++i) Invoke(canvas, "UpdateDraft", new Point(i % 128, i / 8));
                var count = Field<List<Point>>(canvas, "points").Count;
                if (count > 2) errors.Add($"{tool} retained {count} samples");
                Invoke(canvas, "CompleteGesture", new Point(110, 95));
                if (tool == "裁剪" && probe.Document.CropBounds != new Rect(2, 3, 108, 92))
                    errors.Add("Crop lost its final endpoint");
            }
            Check(errors.Count == 0, "Unchanged handles preserve redo and edits, shape drags keep only endpoints: " + string.Join(" / ", errors));
        }
        finally { Set(canvas, "dragging", false); probe.Close(); }
    }

    private static void RunGestureAllocationProbe(string path)
    {
        var session=DrawingSession();Invoke(session,"SetTool","画笔");Invoke(session,"Begin",new Point(-80,-60));var list=Field<List<Point>>(session,"annotationPoints");for(int i=1;i<50000;i++)list.Add(new Point(i%128,(i/128)%128));Invoke(session,"Move",new Point(-70,-40));
        long before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<128;i++)Invoke(session,"Move",new Point(-70+i*.01,-40));long bytes=GC.GetAllocatedBytesForCurrentThread()-before;Invoke(session,"End",new Point(-20,-10));var doc=Field<CaptureDocument>(session,"Document");bool snapshotSafe=doc.Annotations.Single().Points.Count>50000&&Field<List<Point>>(session,"annotationPoints").Count==0;
        var report=new{scope="Own inline controller, explicit synthetic points at a negative synthetic origin; managed bytes during 128 update callbacks of a 50,000-point in-progress stroke. No rendering/real input, desktop, native windows, P95 or peak-memory acceptance. The committed snapshot remains independent after builder cleanup.",initialPoints=50000,updates=128,managedAllocatedBytes=bytes,committedSnapshotIndependent=snapshotSafe,passed=bytes<8L*1024*1024&&snapshotSafe};Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));if(!report.passed)throw new InvalidOperationException("Drawing update allocation/snapshot regression");Console.WriteLine($"PASS: bounded gesture update allocation {bytes} managed bytes; not a desktop latency claim.");
    }
}
