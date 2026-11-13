using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using JieTuTie.Core;

namespace JieTuTie.Tests;
internal static partial class Program
{
    static partial void RunEditBudgetTests()
    {
        Test("same annotation content is a no-op across copied point collections",()=>{
            var doc=new CaptureDocument(Solid(32,32,Colors.White));var item=new Annotation{Kind=AnnotationKind.Freehand,Points=new[]{new Point(2,2),new Point(8,8)}};doc.Add(item);long revision=doc.Revision;int notifications=0;doc.Changed+=(_,_)=>notifications++;doc.Replace(doc.Annotations[0] with{Points=new[]{new Point(2,2),new Point(8,8)}});Equal(revision,doc.Revision);Equal(0,notifications);doc.Undo();Equal(0,doc.Annotations.Count);
        });
        Test("no-op replacement preserves redo and does not consume history",()=>{
            var doc=new CaptureDocument(Solid(32,32,Colors.White));var item=Box();doc.Add(item);doc.Replace(item with{Color=Colors.Blue});doc.Undo();long revision=doc.Revision;doc.Replace(doc.Annotations[0] with{});True(doc.CanRedo);Equal(revision,doc.Revision);doc.Redo();Equal(Colors.Blue,doc.Annotations[0].Color);
        });
        Test("null and empty normalized text do not create a false edit",()=>{
            var doc=new CaptureDocument(Solid(32,32,Colors.White));var item=Box() with{Text=""};doc.Add(item);long revision=doc.Revision;doc.Replace(doc.Annotations[0] with{Text=null!});Equal(revision,doc.Revision);
        });
        Test("real content changes still advance revision and remain undoable",()=>{
            var doc=new CaptureDocument(Solid(32,32,Colors.White));var item=Box();doc.Add(item);long revision=doc.Revision;doc.Replace(doc.Annotations[0] with{StrokeWidth=5});Equal(revision+1,doc.Revision);doc.Undo();Equal(3.0,doc.Annotations[0].StrokeWidth);
        });
        Test("aggregate annotation budget rejects before changing state",()=>{
            var doc=new CaptureDocument(Solid(32,32,Colors.White),"budget fixture",4096,8192);Annotation Stroke(int x)=>new(){Kind=AnnotationKind.Freehand,Start=new Point(x,1),Points=Enumerable.Range(0,100).Select(i=>new Point(i%30,x)).ToArray()};doc.Add(Stroke(1));doc.Add(Stroke(2));long revision=doc.Revision,bytes=doc.EstimatedAnnotationBytes;Throws<InvalidOperationException>(()=>doc.Add(Stroke(3)));Equal(2,doc.Annotations.Count);Equal(revision,doc.Revision);Equal(bytes,doc.EstimatedAnnotationBytes);True(bytes<=4096);
        });
        Test("rejected large replacement preserves redo, source and annotation",()=>{
            var doc=new CaptureDocument(Solid(32,32,Colors.White),"budget fixture",4096,8192);var item=Box();doc.Add(item);doc.Replace(item with{Color=Colors.Blue});doc.Undo();long revision=doc.Revision;var source=doc.Source;Throws<InvalidOperationException>(()=>doc.Replace(doc.Annotations[0] with{Text=new string('x',3000)}));Equal(revision,doc.Revision);True(doc.CanRedo);True(ReferenceEquals(source,doc.Source));doc.Redo();Equal(Colors.Blue,doc.Annotations[0].Color);
        });
        Test("deleting content returns its annotation budget",()=>{
            var doc=new CaptureDocument(Solid(32,32,Colors.White),"budget fixture",4096,8192);var item=Box() with{Text=new string('x',1500)};doc.Add(item);long bytes=doc.EstimatedAnnotationBytes;doc.Delete(item.Id);Equal(0L,doc.EstimatedAnnotationBytes);doc.Add(item with{Id=Guid.NewGuid()});Equal(bytes,doc.EstimatedAnnotationBytes);doc.Undo();Equal(0L,doc.EstimatedAnnotationBytes);doc.Redo();Equal(bytes,doc.EstimatedAnnotationBytes);
        });
        Test("history payload budget retains nearest undo and redo states",()=>{
            var doc=new CaptureDocument(Solid(32,32,Colors.White),"history fixture",30000,50000);var item=new Annotation{Kind=AnnotationKind.Freehand,Points=Enumerable.Range(0,1000).Select(i=>new Point(i%30,i%30)).ToArray()};doc.Add(item);
            for(int i=1;i<=10;i++){doc.Replace(item with{Start=new Point(i,0)});True(doc.EstimatedHistoryBytes<=50000);}
            int steps=0;while(doc.CanUndo){doc.Undo();steps++;True(doc.EstimatedHistoryBytes<=50000);}True(steps>=1&&steps<10);Equal(new Point(10-steps,0),doc.Annotations[0].Start);
            int redo=0;while(doc.CanRedo){doc.Redo();redo++;True(doc.EstimatedHistoryBytes<=50000);}Equal(steps,redo);Equal(new Point(10,0),doc.Annotations[0].Start);
        });
        Test("shared current annotations are not charged for every history snapshot",()=>{
            var doc=new CaptureDocument(Solid(32,32,Colors.White),"shared fixture",30000,2000);doc.Add(new Annotation{Kind=AnnotationKind.Freehand,Points=Enumerable.Range(0,1000).Select(i=>new Point(i%30,i%30)).ToArray()});for(int i=0;i<6;i++)doc.SetCrop(new Rect(i,0,32-i,32));True(doc.EstimatedHistoryBytes<=2000);int undos=0;while(doc.CanUndo){doc.Undo();undos++;}True(undos>=5);
        });
        Test("zero history budget still commits edits and preserves rendered pixels",()=>{
            var doc=new CaptureDocument(Solid(16,16,Colors.Red),"zero history",4096,0);doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(0,0),End=new Point(16,16),Color=Colors.Black});True(!doc.CanUndo&&!doc.CanRedo);Equal(0L,doc.EstimatedHistoryBytes);Equal(Colors.Black,Pixel(JieTuTie.Imaging.DocumentRenderer.Render(doc),8,8));
        });
        Test("invalid annotation kind and null points fail before mutation",()=>{
            var doc=new CaptureDocument(Solid(16,16,Colors.White));Throws<ArgumentException>(()=>doc.Add(Box() with{Kind=(AnnotationKind)999}));Throws<ArgumentException>(()=>doc.Add(Box() with{Points=null!}));Equal(0L,doc.Revision);True(!doc.CanUndo);Equal(0L,doc.EstimatedAnnotationBytes);
        });
        Test("negative content or history budgets are rejected",()=>{Throws<ArgumentOutOfRangeException>(()=>new CaptureDocument(Solid(4,4,Colors.White),"invalid",-1,1));Throws<ArgumentOutOfRangeException>(()=>new CaptureDocument(Solid(4,4,Colors.White),"invalid",1,-1));});
    }
}
