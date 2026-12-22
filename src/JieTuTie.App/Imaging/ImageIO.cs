// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;

namespace JieTuTie.Imaging;

public static class ImageIO
{
    public static BitmapSource Import(string path)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not ".png" and not ".jpg" and not ".jpeg") throw new NotSupportedException("仅支持 PNG 和 JPEG 图片。");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        // Inspect header dimensions before allocating the decoded pixel buffer.
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
        if (decoder is not PngBitmapDecoder && decoder is not JpegBitmapDecoder) throw new NotSupportedException("文件内容必须为 PNG 或 JPEG。");
        var frame = decoder.Frames[0]; CaptureDocument.ValidateDimensions(frame.PixelWidth, frame.PixelHeight);
        ushort orientation = 1;
        if (frame.Metadata is BitmapMetadata metadata)
        {
            try { if (metadata.GetQuery("/app1/ifd/{ushort=274}") is object value) orientation = Convert.ToUInt16(value); }
            catch (Exception ex) when (ex is NotSupportedException or System.Runtime.InteropServices.COMException or FormatException or InvalidCastException) { }
        }
        BitmapSource source = frame;
        var transform = OrientationTransform(orientation);
        if (transform != null) source = new TransformedBitmap(source, transform);
        return DetachPixels(source);
    }

    // A view such as CroppedBitmap still owns its entire input. Only copy the
    // requested pixels, with no metadata, decoder, stream or off-crop storage.
    internal static BitmapSource DetachPixels(BitmapSource source, Int32Rect? region = null)
    {
        var area = region ?? new Int32Rect(0, 0, source.PixelWidth, source.PixelHeight);
        CaptureDocument.ValidateDimensions(area.Width, area.Height);
        if (source.Format != PixelFormats.Bgra32)
            source = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var result = new WriteableBitmap(area.Width, area.Height, 96, 96, PixelFormats.Bgra32, null);
        result.Lock();
        try
        {
            source.CopyPixels(area, result.BackBuffer, checked(result.BackBufferStride * area.Height), result.BackBufferStride);
            result.AddDirtyRect(new Int32Rect(0, 0, area.Width, area.Height));
        }
        finally { result.Unlock(); }
        result.Freeze(); return result;
    }

    private static Transform? OrientationTransform(ushort orientation)
    {
        // Matrices implement EXIF's eight orientations; TransformedBitmap translates output into positive bounds.
        return orientation switch
        {
            2 => new MatrixTransform(-1, 0, 0, 1, 0, 0),
            3 => new MatrixTransform(-1, 0, 0, -1, 0, 0),
            4 => new MatrixTransform(1, 0, 0, -1, 0, 0),
            5 => new MatrixTransform(0, 1, 1, 0, 0, 0),
            6 => new MatrixTransform(0, 1, -1, 0, 0, 0),
            7 => new MatrixTransform(0, -1, -1, 0, 0, 0),
            8 => new MatrixTransform(0, -1, 1, 0, 0, 0),
            _ => null
        };
    }

    // JPEG has no alpha. The encoder would drop it and turn transparent areas black.
    private static BitmapSource OverWhite(BitmapSource image)
    {
        if (image.Format != PixelFormats.Pbgra32) image = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        int width = image.PixelWidth, height = image.PixelHeight, rows = Math.Max(1, 262144 / width);
        WriteableBitmap? result = null;
        var strip = new uint[width * Math.Min(rows, height)];
        for (int top = 0; top < height; top += rows)
        {
            var area = new Int32Rect(0, top, width, Math.Min(rows, height - top));
            var pixels = strip.AsSpan(0, width * area.Height);
            image.CopyPixels(area, strip, width * 4, 0);
            if (pixels.IndexOfAnyExceptInRange(0xff000000u, uint.MaxValue) < 0) continue;
            // Premultiplied channels never exceed alpha, so adding white cannot carry.
            foreach (ref uint pixel in pixels) pixel += (255 - (pixel >> 24)) * 0x01010101u;
            (result ??= new WriteableBitmap(image)).WritePixels(area, strip, width * 4, 0);
        }
        result?.Freeze();
        return result ?? image;
    }

    public static void Save(BitmapSource snapshot, string path)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string fullPath = Path.GetFullPath(path);
        string extension = Path.GetExtension(fullPath).ToLowerInvariant();
        BitmapEncoder encoder = extension switch
        {
            ".png" => new PngBitmapEncoder(),
            ".jpg" or ".jpeg" => new JpegBitmapEncoder { QualityLevel = 95 },
            _ => throw new NotSupportedException("保存格式须为 PNG 或 JPEG。")
        };
        if (encoder is JpegBitmapEncoder) snapshot = OverWhite(snapshot);
        // A new frame deliberately excludes source metadata, thumbnails and color-context payloads.
        encoder.Frames.Add(BitmapFrame.Create(snapshot, null, null, null));
        string temp = Path.Combine(Path.GetDirectoryName(fullPath)!, "." + Path.GetFileName(fullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { encoder.Save(stream); stream.Flush(true); }
            if (File.Exists(fullPath)) File.Replace(temp, fullPath, null);
            else File.Move(temp, fullPath);
        }
        finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
