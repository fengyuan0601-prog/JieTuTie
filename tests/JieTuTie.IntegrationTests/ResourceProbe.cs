using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Platform;

internal static partial class Program
{
    [DllImport("user32.dll")] private static extern int GetGuiResources(IntPtr process,int flags);
    private sealed record ClosedViews(CaptureDocument Document,WeakReference Editor,WeakReference Pin,WeakReference Scroll,WeakReference Settings);
    private sealed record ResourceSample(int Batch,int DocumentsHeld,int ClosedWindowsStillAlive,int ApplicationWindows,long ManagedBytes,long PrivateBytes,long WorkingSet,int ProcessHandles,int GdiObjects,int UserObjects);

    private static void RunResourceProbe(string path)
    {
        int baselineWindows=Application.Current.Windows.Count;
        var views=new List<ClosedViews>();var samples=new List<ResourceSample>();
        DrainAndCollect();samples.Add(MeasureResources(0,0,0));
        for(int batch=1;batch<=5;batch++)
        {
            CreateClosedBatch(views);
            DrainAndCollect();
            int alive=views.Sum(v=>(v.Editor.IsAlive?1:0)+(v.Pin.IsAlive?1:0)+(v.Scroll.IsAlive?1:0)+(v.Settings.IsAlive?1:0));
            var sample=MeasureResources(batch,views.Count,alive);samples.Add(sample);
            Console.WriteLine($"RESOURCE batch={batch}, held-documents={views.Count}, closed-windows-alive={alive}, managed={sample.ManagedBytes}, handles={sample.ProcessHandles}");
        }
        var documents=ReleaseDocuments(views);DrainAndCollect();
        int aliveDocuments=documents.Count(d=>d.IsAlive);var afterRelease=MeasureResources(6,0,0);samples.Add(afterRelease);
        bool passed=samples.All(s=>s.ClosedWindowsStillAlive==0&&s.ApplicationWindows==baselineWindows)&&aliveDocuments==0;
        var report=new{
            scope="Synthetic images and never-shown WPF objects; not real screenshot or desktop stress acceptance",
            iterations=100,windowsCreatedAndClosed=400,documentsAliveAfterRelease=aliveDocuments,passed,
            documentsWereHeldDuringBatchesToCheckClosedWindowSubscriptions=true,
            realCapturePerformed=false,clipboardAccessed=false,windowsShown=false,
            os=Environment.OSVersion.ToString(),runtime=Environment.Version.ToString(),samples
        };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
        if(!passed)throw new InvalidOperationException("Synthetic resource probe retained closed windows or documents; inspect "+path);
        Console.WriteLine("RESOURCE PASS: 400 closed windows and 100 released documents have no live weak references; metrics are not a process peak-memory guarantee.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CreateClosedBatch(List<ClosedViews> views)
    {for(int i=0;i<20;i++)views.Add(CreateAndCloseViews());}

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ClosedViews CreateAndCloseViews()
    {
        var document=new CaptureDocument(Image(640,360),"合成资源检查");
        var editor=new EditorWindow(document);var pin=new PinWindow(document);var scroll=new ScrollWindow(new CaptureResult(document.Source,new Int32Rect(0,0,640,360)));var settings=new SettingsWindow(false);
        var result=new ClosedViews(document,new WeakReference(editor),new WeakReference(pin),new WeakReference(scroll),new WeakReference(settings));
        editor.Close();pin.Close();scroll.Close();settings.Close();return result;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] ReleaseDocuments(List<ClosedViews> views)
    {var weak=views.Select(v=>new WeakReference(v.Document)).ToArray();views.Clear();return weak;}

    private static void DrainAndCollect()
    {
        var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);
        GC.Collect(GC.MaxGeneration,GCCollectionMode.Forced,true,true);GC.WaitForPendingFinalizers();GC.Collect(GC.MaxGeneration,GCCollectionMode.Forced,true,true);
    }

    private static ResourceSample MeasureResources(int batch,int documents,int alive)
    {
        using var process=Process.GetCurrentProcess();process.Refresh();
        return new(batch,documents,alive,Application.Current.Windows.Count,GC.GetTotalMemory(false),process.PrivateMemorySize64,process.WorkingSet64,process.HandleCount,GetGuiResources(process.Handle,0),GetGuiResources(process.Handle,1));
    }
}
