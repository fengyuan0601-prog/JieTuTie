using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;

internal static partial class Program
{
    private sealed record HomeResourceCase(CaptureDocument[] Documents,WeakReference Home,WeakReference[] Rows);
    private static void RunHomeResourceProbe(App app,string path)
    {
        var previous=app.History.ToArray();var oldOcr=app.Ocr;using var ocr=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,ocr);app.History.Clear();var held=new List<HomeResourceCase>();
        try
        {
            CreateClosedHomes(app,held);DrainAndCollect();int homesAlive=held.Count(c=>c.Home.IsAlive),rowsAlive=held.Sum(c=>c.Rows.Count(r=>r.IsAlive));
            var docs=ReleaseHomeDocuments(held);DrainAndCollect();int docsAlive=docs.Count(d=>d.IsAlive);bool passed=homesAlive==0&&rowsAlive==0&&docsAlive==0;
            var report=new{utc=DateTimeOffset.UtcNow,scope="30 own never-shown HomeWindows measured at 640x560, including shared row layout, and 90 in-memory session rows/documents; documents held while checking closed subscriptions, then released. No desktop, native windows, input, clipboard, application launching or long-duration pressure acceptance.",layoutMeasuredBeforeClose=true,configurationWarningActive=app.ConfigNeedsAttention&&!string.IsNullOrWhiteSpace(app.ConfigStatus),windowsCreatedAndClosed=30,rowsCreatedAndDisposed=90,documentsReleased=90,closedHomesAliveWhileDocumentsHeld=homesAlive,disposedRowsAliveWhileDocumentsHeld=rowsAlive,releasedDocumentsAlive=docsAlive,passed};Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));if(!passed)throw new InvalidOperationException("Home resource probe retained objects; inspect "+path);Console.WriteLine("RESOURCE PASS: 30 measured closed HomeWindows, 90 disposed rows and 90 released documents have no live weak references.");
        }
        finally{app.History.Clear();app.History.AddRange(previous);typeof(App).GetProperty("Ocr")!.SetValue(app,oldOcr);}
    }
    [MethodImpl(MethodImplOptions.NoInlining)]private static void CreateClosedHomes(App app,List<HomeResourceCase> held){for(int i=0;i<30;i++)held.Add(CreateClosedHome(app));}
    [MethodImpl(MethodImplOptions.NoInlining)]private static HomeResourceCase CreateClosedHome(App app)
    {
        var docs=Enumerable.Range(0,3).Select(_=>new CaptureDocument(Image(160,100),"自制订阅释放")).ToArray();app.History.AddRange(docs);var home=new HomeWindow();ArrangeContent(home,640,560);var rows=((IDictionary)FieldOrNull(home,"historyItems")!).Values.Cast<object>().Select(r=>new WeakReference(r)).ToArray();home.Close();app.History.Clear();return new(docs,new WeakReference(home),rows);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]private static WeakReference[] ReleaseHomeDocuments(List<HomeResourceCase> held){var weak=held.SelectMany(c=>c.Documents).Select(d=>new WeakReference(d)).ToArray();held.Clear();return weak;}
}
