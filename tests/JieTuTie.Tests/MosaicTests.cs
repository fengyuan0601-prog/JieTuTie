// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Imaging;

namespace JieTuTie.Tests;

internal static partial class Program
{
    private static CaptureDocument Pattern(int width, int height, bool alpha, Rect region, int stroke)
    {
        var pixels = new byte[width * height * 4];
        new Random(20261214).NextBytes(pixels);
        if (!alpha) for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        var source = BitmapSource.Create(width, height, 120, 120, PixelFormats.Bgra32, null, pixels, width * 4);
        source.Freeze();
        var document = new CaptureDocument(source);
        document.Add(Mosaic(width) with { Start = region.BottomRight, End = region.TopLeft, StrokeWidth = stroke });
        return document;
    }

    // Frozen 1.0 sampling and rectangle compositing for unmasked, uncropped documents only.
    // One deliberate difference: 1.0 painted a translucent sample as is, so the pixels it was
    // meant to replace stayed visible. The sample is now blended over white first.
    private static BitmapSource RectangleReference(CaptureDocument doc)
    {
        var visual = new DrawingVisual();
        var frame = new Rect(0, 0, doc.Width, doc.Height);
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(frame));
            dc.PushTransform(new ScaleTransform(1, 1));
            dc.PushTransform(new TranslateTransform(0, 0));
            dc.PushClip(new RectangleGeometry(frame));
            dc.DrawImage(doc.Source, frame);
            var mosaic = doc.Annotations.Single();
            Rect area = CaptureDocument.RectFromPixels(Rect.Intersect(frame, mosaic.Bounds));
            int block = Math.Max(6, (int)(mosaic.StrokeWidth * 3));
            block = Math.Max(block, (int)Math.Ceiling(Math.Sqrt(area.Width * area.Height / 100000.0)));
            var sample = new byte[4];
            for (int y = (int)area.Top; y < (int)area.Bottom; y += block)
            for (int x = (int)area.Left; x < (int)area.Right; x += block)
            {
                int w = Math.Min(block, (int)area.Right - x), h = Math.Min(block, (int)area.Bottom - y);
                doc.Source.CopyPixels(new Int32Rect(x + w / 2, y + h / 2, 1, 1), sample, 4, 0);
                byte White(byte c) => (byte)((c * sample[3] + 255 * (255 - sample[3]) + 127) / 255);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(White(sample[2]), White(sample[1]), White(sample[0]))),
                    null, new Rect(x, y, w, h));
            }
            dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
        }
        var result = new RenderTargetBitmap(doc.Width, doc.Height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }

    private static void CheckMosaic(CaptureDocument doc)
    {
        var old = Pixels(RectangleReference(doc));
        var current = Pixels(DocumentRenderer.Render(doc));
        int index = old.AsSpan().CommonPrefixLength(current);
        if (index < old.Length)
            throw new Exception($"({index / 4 % doc.Width},{index / 4 / doc.Width}) channel {index % 4}: {old[index]} vs {current[index]}");
    }

    private static void RunMosaicTests()
    {
        Test("mosaic preserves edges, partial blocks, and a fractional reversed selection", () =>
        {
            foreach (var region in new[] { new Rect(2.1,3.7,93.4,62.3), new Rect(-3,-5,122,106), new Rect(7,1,1,5) })
            foreach (int stroke in new[]{1, 3, 8})
                CheckMosaic(Pattern(103, 79, false, region, stroke));
        });
        Test("mosaic cells of translucent imported pixels are opaque over white and keep their geometry", () =>
            CheckMosaic(Pattern(123, 67, true, new Rect(3, 4, 111, 57), 2)));
        Test("very narrow or tall mosaics preserve their partial final cell", () =>
        {
            CheckMosaic(Pattern(1, 1501, false, new Rect(0,0,1,1501), 3));
            CheckMosaic(Pattern(1501, 1, false, new Rect(0,0,1501,1), 3));
        });
    }

    // Opt-in paired measurements. No benchmark is counted as another regression.
    private static void RunMosaicBenchmark()
    {
        var doc = Pattern(1920, 1080, false, new Rect(0, 0, 1920, 1080), 3);
        CheckMosaic(doc);
        Console.WriteLine("1920x1080 opaque, 9px cells, 120dpi, equal pixels. Trial,renderer,ms,threadManagedBytes");
        for (int i = 0; i < 5; i++)
        {
            void Measure(string name, Func<CaptureDocument,BitmapSource> render)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long t = Stopwatch.GetTimestamp();
                var bitmap = render(doc);
                var elapsed = Stopwatch.GetElapsedTime(t);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Console.WriteLine(FormattableString.Invariant($"{i},{name},{elapsed.TotalMilliseconds:F3},{bytes}"));
                GC.KeepAlive(bitmap);
            }
            if (i % 2 == 0) Measure("rectangles", RectangleReference);
            Measure("candidate", DocumentRenderer.Render);
            if (i % 2 == 1) Measure("rectangles", RectangleReference);
        }
    }
}
