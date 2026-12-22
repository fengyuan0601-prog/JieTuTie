// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Imaging;

namespace JieTuTie.Tests;

internal static partial class Program
{
    // One opaque or translucent pixel on a transparent canvas, away from every mosaic sample point.
    private static CaptureDocument TransparentSource(Color? mark)
    {
        var data = new byte[18 * 18 * 4];
        if (mark is { } c) new[] { c.B, c.G, c.R, c.A }.CopyTo(data, (2 * 18 + 2) * 4);
        var bitmap = BitmapSource.Create(18, 18, 96, 96, PixelFormats.Bgra32, null, data, 72);
        bitmap.Freeze();
        return new CaptureDocument(bitmap, "导入");
    }

    private static void RunTransparencyTests()
    {
        foreach (byte alpha in new byte[] { 255, 90 })
        Test($"a mosaic replaces pixels of a transparent image instead of blending over them ({alpha})", () =>
        {
            byte[] Export(Color? mark)
            {
                var doc = TransparentSource(mark);
                doc.Add(Mosaic(18));
                return Pixels(DocumentRenderer.Render(doc));
            }
            True(Export(Color.FromArgb(alpha, 255, 0, 0)).SequenceEqual(Export(null)));
        });
        Test("a mosaic over a transparent area also hides an annotation drawn below it", () =>
        {
            byte[] Export(bool below)
            {
                var doc = TransparentSource(null);
                if (below) doc.Add(new Annotation { Kind = AnnotationKind.Highlight, Start = new(1, 1), End = new(9, 9), Color = Colors.Red });
                doc.Add(Mosaic(18));
                return Pixels(DocumentRenderer.Render(doc));
            }
            True(Export(true).SequenceEqual(Export(false)));
        });
        Test("a mosaic leaves transparent pixels outside its own area untouched", () =>
        {
            var doc = TransparentSource(Colors.Red);
            doc.Add(Mosaic(18) with { Start = new(9, 9) });
            var output = DocumentRenderer.Render(doc);
            Equal(Colors.Red, Pixel(output, 2, 2));
            Equal((byte)0, Pixel(output, 5, 5).A);
        });
        Test("JPEG export blends transparency over white, like the DIB clipboard format", () =>
        {
            string path = Path.Combine(_scratch, "transparent.jpg");
            ImageIO.Save(DocumentRenderer.Render(TransparentSource(null)), path);
            var loaded = Pixels(ImageIO.Import(path));
            True(loaded.Where((_, i) => i % 4 != 3).All(p => p >= 250));
            string png = Path.Combine(_scratch, "transparent.png");
            ImageIO.Save(DocumentRenderer.Render(TransparentSource(null)), png);
            Equal((byte)0, Pixel(ImageIO.Import(png), 5, 5).A);
            ImageIO.Save(DocumentRenderer.Render(new CaptureDocument(Solid(700, 700, Color.FromArgb(128, 255, 0, 0)))), path);
            foreach (int at in new[] { 3, 650 })
            {
                var half = Pixel(ImageIO.Import(path), at, at);
                True(half.R >= 250 && Math.Abs(half.G - 127) <= 4 && Math.Abs(half.B - 127) <= 4);
            }
        });
        foreach (int size in new[] { 7, 11, 23, 37 })
        Test($"a reduced preview cannot show an annotation that lies wholly under a redaction ({size})", () =>
        {
            byte[] Preview(bool below)
            {
                var doc = new CaptureDocument(Solid(60, 60, Colors.White));
                if (below) doc.Add(new Annotation { Kind = AnnotationKind.Mosaic, Start = new(13, 13), End = new(41, 41) });
                if (below) doc.Add(new Annotation { Kind = AnnotationKind.Highlight, Start = new(13, 13), End = new(41, 41), Color = Colors.Red });
                doc.Add(new Annotation { Kind = AnnotationKind.SolidRedaction, Start = new(13, 13), End = new(41, 41), Color = Colors.Black });
                return Pixels(DocumentRenderer.RenderPreview(doc, size, size));
            }
            True(Preview(true).SequenceEqual(Preview(false)));
        });
        Test("a mosaic in a reduced preview never samples a covered pixel at any scale", () =>
        {
            byte[] Preview(int at, int size, Color secret)
            {
                var doc = MarkedSource(secret, 54, at);
                doc.Add(Cover(at));
                doc.Add(Mosaic(54));
                return Pixels(DocumentRenderer.RenderPreview(doc, size, size));
            }
            // 13, 22 and 31 are cell centers of the 9 px mosaic.
            foreach (int at in new[] { 13, 22, 31 })
            for (int size = 5; size < 54; size++)
                True(Preview(at, size, Colors.Red).SequenceEqual(Preview(at, size, Colors.Blue)));
        });
    }
}
