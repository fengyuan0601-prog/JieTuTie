// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Platform;

internal static partial class Program
{
    [DllImport("gdi32.dll")] private static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bits, byte[] data);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);

    // Clipboard.GetImage turns CF_BITMAP into a source through this same WPF conversion.
    // GDI programs commonly leave the fourth byte at zero. No system clipboard is opened.
    private static BitmapSource FromGdi(params byte[] pixels)
    {
        IntPtr handle = CreateBitmap(pixels.Length / 4, 1, 1, 32, pixels);
        if (handle == IntPtr.Zero) throw new InvalidOperationException("CreateBitmap failed");
        try { return Imaging.CreateBitmapSourceFromHBitmap(handle, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
        finally { DeleteObject(handle); }
    }

    private static byte[] ReadBgra(BitmapSource image)
    {
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
        bgra.CopyPixels(pixels, image.PixelWidth * 4, 0);
        return pixels;
    }

    private static void TestClipboardAlpha(Action<bool, string> check)
    {
        var raw = FromGdi(10, 20, 30, 0, 40, 50, 60, 0);
        Console.WriteLine($"INFO GDI bitmap arrives as {raw.Format} with alpha {ReadBgra(raw)[3]}");
        check(ReadBgra(ClipboardService.RepairAlpha(raw)).SequenceEqual(new byte[] { 10, 20, 30, 255, 40, 50, 60, 255 }),
            "a clipboard bitmap whose alpha byte was never written becomes opaque with its own colors");
        var mixed = FromGdi(10, 20, 30, 0, 40, 50, 60, 255);
        check(ReadBgra(ClipboardService.RepairAlpha(mixed)).SequenceEqual(ReadBgra(mixed)), "a clipboard bitmap with real transparency is unchanged");
        var opaque = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr24, null, new byte[] { 1, 2, 3 }, 3);
        check(ReferenceEquals(ClipboardService.RepairAlpha(opaque), opaque), "a clipboard bitmap without an alpha channel is unchanged");
    }
}
