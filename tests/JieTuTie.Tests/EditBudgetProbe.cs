using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using JieTuTie.Core;

namespace JieTuTie.Tests;
internal static partial class Program
{
    private static void RunEditBudgetProbe(string reportPath)
    {
        var sample=CreateBudgetSample();GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
        int oldAlive=sample.Old.Count(w=>w.IsAlive);bool docAlive=sample.Document.IsAlive;
        bool passed=sample.Rejected&&sample.MaxContent<=CaptureDocument.DefaultAnnotationBudgetBytes&&sample.MaxHistory<=CaptureDocument.DefaultHistoryBudgetBytes&&oldAlive==0&&!docAlive;
        var report=new{utc=DateTimeOffset.UtcNow,scope="Single process, self-authored 400x300 bitmap, 200 rectangles and 20 strokes of 100,000 points each; 60 large replacements. Logical retained-content estimates and weak references only. No desktop, native windows, source-image maximum, actual gestures, clipboard, or long-duration peak-memory acceptance.",smallAnnotations=200,largeAnnotations=20,pointsPerLargeAnnotation=100000,replacements=60,annotationBudgetBytes=CaptureDocument.DefaultAnnotationBudgetBytes,historyBudgetBytes=CaptureDocument.DefaultHistoryBudgetBytes,maxContentBytes=sample.MaxContent,maxHistoryBytes=sample.MaxHistory,extraLargeAnnotationRejectedBeforeMutation=sample.Rejected,operationMilliseconds=sample.Times,oldReplacedAnnotationsAlive=oldAlive,documentAlive=docAlive,passed};
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);File.WriteAllText(reportPath,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
        if(!passed)throw new InvalidOperationException("Synthetic edit-budget probe failed; inspect "+reportPath);
        Console.WriteLine("PASS synthetic edit-budget probe: capacity rejection, retained-history budget and released documents/old annotations. Timing samples are not desktop latency acceptance.");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Document,WeakReference[] Old,long MaxContent,long MaxHistory,bool Rejected,double[] Times) CreateBudgetSample()
    {
        var doc=new CaptureDocument(Solid(400,300,Colors.White));for(int i=0;i<200;i++)doc.Add(Box());
        var points=Enumerable.Range(0,100000).Select(i=>new Point(i%400,(i/400)%300)).ToArray();
        for(int i=0;i<20;i++)doc.Add(new Annotation{Kind=AnnotationKind.Freehand,Points=points});
        long revision=doc.Revision;bool rejected=false;try{doc.Add(new Annotation{Kind=AnnotationKind.Freehand,Points=points});}catch(InvalidOperationException){rejected=doc.Revision==revision&&doc.Annotations.Count==220;}
        var old=new List<WeakReference>();var times=new List<double>();long maxContent=doc.EstimatedAnnotationBytes,maxHistory=doc.EstimatedHistoryBytes;Guid edited=doc.Annotations[^1].Id;
        for(int i=0;i<60;i++)
        {
            var current=doc.Annotations.First(a=>a.Id==edited);if(i<10)old.Add(new WeakReference(current));var clock=Stopwatch.StartNew();doc.Replace(current with{Start=new Point(i+1,0)});clock.Stop();times.Add(clock.Elapsed.TotalMilliseconds);maxContent=Math.Max(maxContent,doc.EstimatedAnnotationBytes);maxHistory=Math.Max(maxHistory,doc.EstimatedHistoryBytes);
        }
        return(new WeakReference(doc),old.ToArray(),maxContent,maxHistory,rejected,times.ToArray());
    }
}
