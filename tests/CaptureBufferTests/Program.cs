// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Platform;

public static class BufferCases
{
    // The synthetic compositor uses the destination grid for its generated pattern.
    public static BitmapSource Capture(Int32Rect bounds, Int32Rect[] areas, byte[] pattern, string fault)
    {
        NativeMethods.Fault = fault;
        NativeMethods.Areas = areas;
        NativeMethods.Pixels = pattern;
        NativeMethods.Copies = NativeMethods.Flushes = 0;
        try
        {
            var frame = DesktopCapture.CaptureRegion(bounds);
            if (frame.Bounds != bounds || frame.Image.Format != PixelFormats.Bgra32 || !frame.Image.IsFrozen ||
                frame.Image.DpiX != 96 || frame.Image.DpiY != 96 ||
                frame.Image.PixelWidth != bounds.Width || frame.Image.PixelHeight != bounds.Height)
                throw new Exception("Image contract changed");
            return frame.Image;
        }
        finally
        {
            if (NativeMethods.Handles != 0) throw new Exception("Simulated resource remains open");
        }
    }

    [STAThread]
    public static int Main()
    {
        int passed = 0, failed = 0;
        void Check(bool ok, string description)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + description);
            if (ok) passed++; else failed++;
        }
        var random = new Random(592);
        var bounds = new Int32Rect(-8, -2, 33, 9);
        Int32Rect[] split = [new(-10, -3, 16, 9), new(10, 1, 28, 6)];
        byte[] Pattern(Int32Rect r)
        {
            var data = new byte[r.Width * r.Height * 4];
            random.NextBytes(data);
            return data;
        }
        foreach (var fault in new[] { "source", "destination", "bitmap", "selection", "badHandle", "copy", "copy2", "flush" })
        {
            bool rejected = false;
            try { Capture(bounds, split, Pattern(bounds), fault); }
            catch (Win32Exception) { rejected = true; }
            bool stop = fault switch
            {
                "copy" => NativeMethods.Copies == 1,
                "copy2" => NativeMethods.Copies == 2,
                "flush" => NativeMethods.Flushes == 1 && NativeMethods.Copies == 2,
                _ => NativeMethods.Copies == 0
            };
            Check(rejected && stop, $"{fault} rejects an unusable frame and releases its resources (rejected={rejected}, copies={NativeMethods.Copies})");
        }
        void PatternCheck(string label, Int32Rect target, params Int32Rect[] screens)
        {
            var pattern = Pattern(target);
            var expected = (byte[])pattern.Clone();
            for (int y = 0; y < target.Height; y++)
            for (int x = 0; x < target.Width; x++)
            {
                int i = 4 * (y * target.Width + x);
                int u = target.X + x, v = target.Y + y;
                if (screens.Any(r => u >= r.X && v >= r.Y && u < r.X + r.Width && v < r.Y + r.Height)) expected[i+3] = 255;
                else expected.AsSpan(i, 4).Clear();
            }
            // Overwrite all source bytes, including alpha and any gaps, before
            // freeing the simulated DIB. A borrowed image would now be incorrect.
            var frame = Capture(target, screens, pattern, "overwrite");
            Array.Fill(pattern, (byte)0x55);
            var actual = new byte[expected.Length];
            frame.CopyPixels(actual, target.Width * 4, 0);
            Check(expected.AsSpan().SequenceEqual(actual) && NativeMethods.Flushes == 1, label);
        }
        PatternCheck("negative origin, clipping, transparent gaps and alpha", bounds, split);
        PatternCheck("overlapping regions", bounds, new Int32Rect(-8, -2, 20, 9), new Int32Rect(1, -1, 40, 7));
        PatternCheck("one screen contains the selected area", bounds, new Int32Rect(-20, -10, 60, 40));
        PatternCheck("selected area outside all screens", bounds, new Int32Rect(200, 120, 5, 8));
        foreach (int w in new[] { 1, 3, 7, 8, 9, 15, 16, 17, 31, 32, 33, 1920 })
        {
            var r = new Int32Rect(19, 10, w, 3);
            PatternCheck($"full rows width {w}", r, r);
        }
        Console.WriteLine($"RESULT {passed} passed, {failed} failed. Local buffers only.");
        return failed == 0 ? 0 : 1;
    }
}
