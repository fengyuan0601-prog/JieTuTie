// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Platform;

internal static partial class Program
{
    private static Func<BitmapSource> ReadSelection(BitmapSource image, Int32Rect local)
    {
        var type = typeof(CaptureOverlay).GetNestedType("Session", BindingFlags.NonPublic)!;
        var session = Activator.CreateInstance(type, Private | BindingFlags.Public, null, new object[] { true }, null)!;
        var frame = new Int32Rect(-1234, -225, image.PixelWidth, image.PixelHeight);
        Set(session, "Frame", new CaptureResult(image, frame));
        Set(session, "Selection", new Int32Rect(frame.X + local.X, frame.Y + local.Y, local.Width, local.Height));
        return type.GetMethod("CaptureSource", Private)!.CreateDelegate<Func<BitmapSource>>(session);
    }

    private static byte[] SelectionBytes(BitmapSource image)
    {
        var bytes = new byte[image.PixelWidth * image.PixelHeight * 4];
        image.CopyPixels(bytes, image.PixelWidth * 4, 0);
        return bytes;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference, BitmapSource) CropAndRelease()
    {
        var image = Image(80, 40);
        return (new WeakReference(image), ReadSelection(image, new Int32Rect(76, 33, 4, 7))());
    }

    private static void TestFrameSelection()
    {
        const int w = 37, h = 29;
        var pixels = new byte[w * h * 4];
        new Random(42).NextBytes(pixels);
        var source = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
        source.Freeze();
        foreach (var box in new[] { new Int32Rect(1, 5, 7, 17), new Int32Rect(0, 0, 1, 1),
            new Int32Rect(36, 28, 1, 1), new Int32Rect(-8, -7, 12, 16), new Int32Rect(30, 20, 40, 40) })
        {
            var area = DesktopCapture.Intersect(box, new Int32Rect(0, 0, w, h));
            var actual = ReadSelection(source, box)();
            var expected = new byte[area.Width * area.Height * 4];
            source.CopyPixels(area, expected, area.Width * 4, 0);
            Check(actual.IsFrozen && actual.PixelWidth == area.Width && actual.PixelHeight == area.Height &&
                actual.Format == PixelFormats.Bgra32 && actual.DpiX == 96 && actual.DpiY == 96 &&
                SelectionBytes(actual).SequenceEqual(expected), "Selection owns exactly the clipped image at " + box);
        }
        bool refused = false;
        try { ReadSelection(source, new Int32Rect(w + 1, 2, 2, 2))(); }
        catch (InvalidOperationException) { refused = true; }
        Check(refused, "A disjoint selection never falls back to the full frame");
        var (original, result) = CropAndRelease();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Check(!original.IsAlive && result.PixelWidth == 4 && SelectionBytes(result).All(b => b == 255),
            "Retaining a small selection does not retain the full screenshot");
        var mutable = new WriteableBitmap(source);
        var full = new Int32Rect(0, 0, w, h);
        var owned = ReadSelection(mutable, full)();
        if (!mutable.IsFrozen) mutable.WritePixels(full, new byte[pixels.Length], w * 4, 0);
        Check(!mutable.IsFrozen && owned.IsFrozen && SelectionBytes(owned).SequenceEqual(pixels),
            "Mutable inputs remain writable and their selections are detached");
        var bgr = BitmapSource.Create(2, 1, 120, 120, PixelFormats.Bgr24, null, new byte[] { 1,2,3,4,5,6 }, 6);
        bgr.Freeze();
        var converted = ReadSelection(bgr, new Int32Rect(0, 0, 2, 1))();
        Check(converted.DpiX == 96 && converted.DpiY == 96 &&
            SelectionBytes(converted).SequenceEqual(new byte[] {1,2,3,255,4,5,6,255}),
            "Synthetic non-native input normalizes color channels and DPI before selecting");
        Check(ReferenceEquals(source, ReadSelection(source, full)()), "A frozen complete desktop frame is shared without copying its pixels");
    }

    private static void MeasureFrameSelections()
    {
        var source = Image(1920, 1080);
        foreach (var box in new[] { new Int32Rect(0, 0, 1920, 1080), new Int32Rect(76, 34, 1501, 902) })
        {
            var read = ReadSelection(source, box);
            BitmapSource Baseline()
            {
                var image = new CroppedBitmap(source, box);
                image.Freeze();
                int stride = box.Width * 4;
                byte[] bytes = new byte[stride * box.Height];
                image.CopyPixels(bytes, stride, 0);
                var detached = BitmapSource.Create(box.Width, box.Height, 96, 96, PixelFormats.Bgra32, null, bytes, stride);
                detached.Freeze();
                return detached;
            }
            void Sample(Func<BitmapSource> action, string name, int index)
            {
                long start = Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
                var frame = action();
                var elapsed = Stopwatch.GetElapsedTime(start);
                var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
                if (frame.PixelWidth != box.Width || frame.PixelHeight != box.Height || !frame.IsFrozen) throw new Exception("Invalid frame");
                Console.WriteLine($"CROP {box.Width} {name} {index} {elapsed.TotalMilliseconds:F5} {allocated}");
                GC.KeepAlive(frame);
            }
            if (!SelectionBytes(read()).SequenceEqual(SelectionBytes(Baseline()))) throw new Exception("Selection mismatch");
            for (int i = 0; i < 7; ++i)
            {
                if (i % 2 == 0) Sample(Baseline, "before", i);
                Sample(read, "current", i);
                if (i % 2 != 0) Sample(Baseline, "before", i);
            }
        }
    }
}
