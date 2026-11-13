using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using JieTuTie.ScrollCapture;
namespace JieTuTie.Tests;
internal static partial class Program
{
    private sealed record PreviewRun(ScrollStitcher Stitcher,byte[] Expected,WeakReference[] Previews,int MaxPreviewPixels,long ElapsedMilliseconds);
    private static void RunScrollPreviewProbe(string path)
    {
        var run=CreatePreviewRun();GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();int alive=run.Previews.Count(p=>p.IsAlive);bool cacheAbsent=typeof(ScrollStitcher).GetField("_composite",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(run.Stitcher)==null;
        var output=Pixels(run.Stitcher.Composite);bool exact=output.SequenceEqual(run.Expected),passed=alive==0&&cacheAbsent&&exact;
        using var process=Process.GetCurrentProcess();var report=new{utc=DateTimeOffset.UtcNow,scope="Bounded single-process synthetic scroll/preview run. 40 exact appends and 80 small previews; no native windows, real application scrolling, desktop/input, clipboard or actual memory exhaustion. Process metrics and elapsed time are samples, not formal pressure/latency acceptance.",width=256,frameHeight=400,shift=137,appends=40,finalHeight=run.Stitcher.Height,previewsCreated=run.Previews.Length,maxPreviewPixels=run.MaxPreviewPixels,previewsAliveAfterRelease=alive,fullCompositeCacheAbsentUntilOutput=cacheAbsent,finalOutputByteExact=exact,expectedOutputSha256=Convert.ToHexString(SHA256.HashData(run.Expected)).ToLowerInvariant(),run.ElapsedMilliseconds,managedBytes=GC.GetTotalMemory(false),privateBytes=process.PrivateMemorySize64,passed};Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));if(!passed)throw new InvalidOperationException("Scroll preview probe failed; inspect "+path);Console.WriteLine("PASS scroll preview probe: 40 appends, 80 released previews, no full composite until exact final output.");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]private static PreviewRun CreatePreviewRun()
    {
        const int width=256,height=400,shift=137,appends=40;var all=Noise(width,height+shift*appends);var stitch=new ScrollStitcher(Slice(all,width,0,height));var weak=new System.Collections.Generic.List<WeakReference>();int max=0;var clock=Stopwatch.StartNew();
        for(int i=1;i<=appends;i++){if(stitch.TryAppend(Slice(all,width,i*shift,height))!=AppendResult.Appended)throw new InvalidOperationException("Synthetic exact append refused");var overview=stitch.CreatePreview();var recent=stitch.CreatePreview(128,128,height);max=Math.Max(max,Math.Max(overview.PixelWidth*overview.PixelHeight,recent.PixelWidth*recent.PixelHeight));weak.Add(new WeakReference(overview));weak.Add(new WeakReference(recent));}
        clock.Stop();return new(stitch,all,weak.ToArray(),max,clock.ElapsedMilliseconds);
    }
}
