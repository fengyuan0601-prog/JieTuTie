// SPDX-License-Identifier: GPL-3.0-or-later
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Imaging;

namespace JieTuTie.Tests;

internal static partial class Program
{
    private static CaptureDocument MarkedSource(Color secret, int size = 18, int coordinate = 4)
    {
        var bitmap = new WriteableBitmap(Solid(size, size, Colors.White));
        byte[] pixel = { secret.B, secret.G, secret.R, 255 };
        bitmap.WritePixels(new Int32Rect(coordinate, coordinate, 1, 1), pixel, 4, 0);
        bitmap.Freeze();
        return new CaptureDocument(bitmap);
    }

    private static Annotation Mosaic(int size) => new()
    {
        Kind = AnnotationKind.Mosaic, End = new Point(size, size), StrokeWidth = 3
    };

    private static Annotation Cover(int coordinate) => new()
    {
        Kind = AnnotationKind.SolidRedaction, Color = Colors.Black,
        Start = new Point(coordinate, coordinate), End = new Point(coordinate + 1, coordinate + 1)
    };

    private static void RunProtectedFileTests()
    {
        foreach (string format in new[] { "png", "jpg" })
        foreach (bool crop in new[] { false, true })
        {
            string boundary = crop ? "crop" : "redaction";
            Test($"saved {format} is independent of the discarded sample at a {boundary} edge", () =>
            {
                byte[] Save(Color secret, string marker)
                {
                    var doc = MarkedSource(secret);
                    doc.Add(Mosaic(18));
                    if (crop) doc.SetCrop(new Rect(5, 0, 13, 18));
                    else doc.Add(Cover(4));
                    var path = System.IO.Path.Combine(_scratch, $"protected-{boundary}-{marker}.{format}");
                    ImageIO.Save(DocumentRenderer.Render(doc), path);
                    var loaded = ImageIO.Import(path);
                    Equal(crop ? 13 : 18, loaded.PixelWidth);
                    Equal(18, loaded.PixelHeight);
                    return System.IO.File.ReadAllBytes(path);
                }
                True(Save(Colors.Red, "red").SequenceEqual(Save(Colors.Blue, "blue")));
            });
        }
    }

    private static void RunPixelPrivacyTests()
    {
        foreach (string kind in new[] { "direct", "crop", "scaled", "converted", "frame" })
        Test($"document detaches {kind} pixels from a frozen render target that can still be cleared", () =>
        {
            var target = (RenderTargetBitmap)DocumentRenderer.Render(new CaptureDocument(Solid(16, 16, Colors.Blue)));
            BitmapSource input = kind switch
            {
                "crop" => new CroppedBitmap(target, new Int32Rect(2, 3, 8, 8)),
                "scaled" => new TransformedBitmap(target, new ScaleTransform(.5, .5)),
                "converted" => new FormatConvertedBitmap(target, PixelFormats.Bgra32, null, 0),
                "frame" => BitmapFrame.Create(target),
                _ => target
            };
            if (!input.IsFrozen) input.Freeze();
            var doc = new CaptureDocument(input);
            Equal(Colors.Blue, Pixel(doc.Source, 2, 2));
            target.Clear();
            Equal((byte)0, Pixel(target, 2, 2).A);
            Equal(Colors.Blue, Pixel(doc.Source, 2, 2));
            Equal(Colors.Blue, Pixel(DocumentRenderer.Render(doc), 2, 2));
            True(doc.Source.IsFrozen && doc.Source.PixelWidth == input.PixelWidth && doc.Source.PixelHeight == input.PixelHeight);
            Equal(0L, doc.Revision);
        });
        Test("independent frozen capture and import buffers remain zero-copy document inputs", () =>
        {
            var capture = Solid(16, 16, Colors.Blue);
            var import = new WriteableBitmap(capture);
            import.Freeze();
            True(ReferenceEquals(capture, new CaptureDocument(capture).Source));
            True(ReferenceEquals(import, new CaptureDocument(import).Source));
        });
        Test("changing a hidden pixel cannot change a visible part of a mosaic block", () =>
        {
            BitmapSource Export(Color secret)
            {
                var doc = MarkedSource(secret);
                doc.Add(Cover(4));
                doc.Add(Mosaic(18));
                return DocumentRenderer.Render(doc);
            }
            var red = Export(Colors.Red);
            var blue = Export(Colors.Blue);
            Equal(Colors.Black, Pixel(red, 4, 4));
            Equal(Pixel(red, 1, 1), Pixel(blue, 1, 1));
            True(Pixels(red).SequenceEqual(Pixels(blue)));
        });
        Test("a mosaic crossing a crop cannot carry a discarded pixel into an export", () =>
        {
            BitmapSource Export(Color secret)
            {
                var doc = MarkedSource(secret);
                doc.Add(Mosaic(18));
                doc.SetCrop(new Rect(5, 0, 13, 18));
                return DocumentRenderer.Render(doc);
            }
            var red = Export(Colors.Red);
            var blue = Export(Colors.Blue);
            Equal(Pixel(red, 0, 4), Pixel(blue, 0, 4));
            True(Pixels(red).SequenceEqual(Pixels(blue)));
        });
        Test("downsampling a preview cannot carry a hidden pixel across a redaction edge", () =>
        {
            BitmapSource Preview(Color secret)
            {
                var doc = MarkedSource(secret);
                doc.Add(Cover(4));
                return DocumentRenderer.RenderPreview(doc, 6, 6);
            }
            var red = Preview(Colors.Red);
            var blue = Preview(Colors.Blue);
            Equal(Pixel(red, 1, 1), Pixel(blue, 1, 1));
            True(Pixels(red).SequenceEqual(Pixels(blue)));
        });
        Test("downsampling a cropped preview cannot blend in pixels from the discarded area", () =>
        {
            BitmapSource Preview(Color secret)
            {
                var doc = MarkedSource(secret);
                doc.SetCrop(new Rect(5, 0, 13, 18));
                return DocumentRenderer.RenderPreview(doc, 6, 6);
            }
            True(Pixels(Preview(Colors.Red)).SequenceEqual(Pixels(Preview(Colors.Blue))));
        });
        Test("the last overlapping opaque mask wins even when the mosaic was added first", () =>
        {
            var doc = MarkedSource(Colors.Red);
            doc.Add(Mosaic(18));
            doc.Add(Cover(4));
            doc.Add(Cover(4) with { Color = Color.FromArgb(0, 1, 35, 67), Start = new(4.9,4.8), End = new(4.1,4.2) });
            var output = DocumentRenderer.Render(doc);
            Equal(Color.FromRgb(1,35,67), Pixel(output, 1, 1));
            Equal(Color.FromRgb(1,35,67), Pixel(output, 4, 4));
            Equal(Colors.White, Pixel(output, 10, 1));
            doc.Undo();
            Equal(Colors.Black, Pixel(DocumentRenderer.Render(doc), 1, 1));
            doc.Redo();
            True(Pixels(output).SequenceEqual(Pixels(DocumentRenderer.Render(doc))));
            Equal(Colors.Red, Pixel(doc.Source, 4, 4));
        });
        Test("moving a mask previews its new position and releases the old mosaic sample", () =>
        {
            var doc = MarkedSource(Colors.Red);
            var cover = Cover(4);
            doc.Add(cover);
            doc.Add(Mosaic(18));
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) DocumentRenderer.Draw(dc, doc, cover.Translate(new Vector(9, 9)));
            var image = new RenderTargetBitmap(18, 18, 96, 96, PixelFormats.Pbgra32);
            image.Render(visual);
            Equal(Colors.Red, Pixel(image, 1, 1));
            Equal(Colors.Black, Pixel(image, 10, 10));
            Equal(Colors.Black, Pixel(DocumentRenderer.Render(doc), 1, 1));
        });
        Test("masked preview spans multiple pixel strips, fractional scale and an offset crop", () =>
        {
            CaptureDocument Build(Color secret)
            {
                var doc = MarkedSource(secret, 769, 350);
                doc.SetCrop(new Rect(7, 3, 754, 751));
                doc.Add(Cover(350) with { Start = new(348.6, 349.8), End = new(362.3, 358.1) });
                return doc;
            }
            var a = Build(Colors.Red);
            var b = Build(Colors.Blue);
            foreach (int size in new[] { 1, 73, 512 })
            {
                var image = DocumentRenderer.RenderPreview(a, size, size);
                Equal(size, image.PixelWidth);
                True(Pixels(image).SequenceEqual(Pixels(DocumentRenderer.RenderPreview(b, size, size))));
                if (size > 1) Equal(Colors.White, Pixel(image, 0, 0));
            }
        });
        Test("each crop edge uses only the retained part of a mosaic, including a one-pixel crop", () =>
        {
            foreach (var crop in new[] {new Rect(0,0,4,18), new Rect(0,0,18,4), new Rect(0,5,18,13), new Rect(5,5,1,1)})
            {
                var doc = MarkedSource(Colors.Blue);
                doc.Add(Mosaic(18));
                doc.SetCrop(crop);
                True(Pixels(DocumentRenderer.Render(doc)).All(p => p == 255));
                True(Pixels(DocumentRenderer.RenderPreview(doc, 4, 4)).All(p => p == 255));
            }
        });
    }
}
