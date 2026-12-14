// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Imaging;

namespace JieTuTie.Tests;
internal static partial class Program
{
    static void RunFreehandRenderTests()
    {
        Test("document annotation view cannot silently remove a committed redaction", () =>
        {
            var doc = new CaptureDocument(Solid(48, 48, Colors.White));
            var view = doc.Annotations;
            doc.Add(new Annotation { Kind = AnnotationKind.SolidRedaction, Start = new(5, 5), End = new(24, 24), Color = Colors.Black });
            if (view is ICollection storage && storage.SyncRoot is List<Annotation> list) list.Clear();
            Equal(Colors.Black, Pixel(DocumentRenderer.Render(doc), 12, 12));
            Equal(1, view.Count);
            Equal(1L, doc.Revision);
            doc.Undo();
            Equal(0, view.Count);
            doc.Redo();
            Equal(1, view.Count);
        });
        Test("committed stroke data has no writable backing collection visible through public collection interfaces", () =>
        {
            var doc = new CaptureDocument(Solid(48, 48, Colors.White));
            doc.Add(new Annotation { Kind = AnnotationKind.Freehand, Points = new Point[] { new(8, 8), new(40, 8) } });
            var saved = doc.Annotations[0];
            var before = Pixels(DocumentRenderer.Render(doc));
            long revision = doc.Revision;
            if (saved.Points is ICollection storage && storage.SyncRoot is Point[] samples)
                samples[1] = new Point(40, 40);
            True(before.SequenceEqual(Pixels(DocumentRenderer.Render(doc))));
            Equal(revision, doc.Revision);
            Equal(new Point(40, 8), saved.Points[1]);
        });
        Test("cached pen bounds follow mutable drafts and replacement lists while old snapshots stay fixed", () =>
        {
            var builder = new List<Point> { new(13, 5), new(22, 15) };
            var stroke = new Annotation { Kind = AnnotationKind.Freehand, Points = builder.AsReadOnly() };
            var doc = new CaptureDocument(Solid(64, 48, Colors.White));
            doc.Add(stroke);
            var saved = doc.Annotations[0];
            Equal(saved.Bounds, stroke.Bounds);
            builder.Add(new(50, 40));
            Equal(new Rect(13, 5, 37, 35), stroke.Bounds);
            Equal(stroke.Bounds, (saved with { Points = builder }).Bounds);
            var shifted = stroke.Translate(new Vector(-3, 2));
            var scaled = stroke.ResizeTo(new Point(87, 75));
            builder.Clear();
            Equal(new Rect(10, 7, 37, 35), shifted.Bounds);
            Equal(new Rect(13, 5, 74, 70), scaled.Bounds);
            Equal(new Rect(13, 5, 9, 10), saved.Bounds);
            Equal(new Point(50, 40), shifted.Points[^1] - new Vector(-3, 2));
        });
        Test("transformed committed strokes are stable through repeated nonuniform resize, shift and undo", () =>
        {
            var doc = new CaptureDocument(Solid(64, 48, Colors.White));
            Point[] line = { new(5.25, 7.75), new(30, 11), new(39.5, 15), new(5.25, 20.125) };
            doc.Add(new Annotation { Kind = AnnotationKind.Freehand, Points = line });
            var first = Pixels(DocumentRenderer.Render(doc));
            var stroke = doc.Annotations[0];
            for (int n = 0; n < 40; n++)
            {
                var shift = new Vector(.125, -.125);
                var dest = new Point(50 + n % 7, 22 + n % 11);
                var x = line.Min(p => p.X);
                var y = line.Min(p => p.Y);
                double sx = (dest.X - x) / (line.Max(p => p.X) - x);
                double sy = (dest.Y - y) / (line.Max(p => p.Y) - y);
                line = line.Select(p => new Point(x + (p.X - x) * sx, y + (p.Y - y) * sy) + shift).ToArray();
                stroke = stroke.ResizeTo(dest).Translate(shift);
                True(line.SequenceEqual(stroke.Points));
                Equal(new Rect(new Point(line.Min(p => p.X), line.Min(p => p.Y)),
                    new Point(line.Max(p => p.X), line.Max(p => p.Y))), stroke.Bounds);
            }
            doc.Replace(stroke);
            var output = Pixels(DocumentRenderer.Render(doc));
            True(!output.SequenceEqual(first));
            doc.Undo();
            True(first.SequenceEqual(Pixels(DocumentRenderer.Render(doc))));
            doc.Redo();
            True(output.SequenceEqual(Pixels(DocumentRenderer.Render(doc))));
        });
        Test("dragging a committed long stroke does not allocate a point buffer per input event", () =>
        {
            var doc = new CaptureDocument(Solid(64, 48, Colors.White));
            var points = Enumerable.Range(0, Annotation.MaxPoints).Select(i => new Point(i % 60, i % 42)).ToArray();
            doc.Add(new Annotation { Kind = AnnotationKind.Freehand, Points = points });
            var original = doc.Annotations[0];
            Annotation Move(int i) => i % 2 == 0 ? original.Translate(new Vector(i, 1)) : original.ResizeTo(new Point(45, 30 + i));
            _ = Move(0).Bounds;
            _ = Move(1).Bounds;
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            double sum = 0;
            for (int i = 0; i < 12; i++)
            {
                var preview = Move(i);
                sum += preview.Bounds.Width + preview.Points[i].Y;
            }
            var extra = GC.GetAllocatedBytesForCurrentThread() - bytes;
            Console.WriteLine($"12 long stroke model updates allocated {extra} current thread bytes, sum={sum:R}");
            True(sum > 0 && extra < 64 * 1024);
            Equal(1L, doc.Revision);
        });
        Test("translated and resized transient strokes draw exactly the same pixels as flattened points", () =>
        {
            var doc = new CaptureDocument(Solid(48, 48, Colors.White));
            var points = Enumerable.Range(0, 120).Select(i => new Point(i * .36, 22 + 15 * Math.Sin(i * .08))).ToArray();
            doc.Add(new Annotation { Kind = AnnotationKind.Freehand, Points = points, StrokeWidth = 3.25, Color = Color.FromArgb(123, 32, 82, 234) });
            var stroke = doc.Annotations[0];
            var before = Pixels(FreehandBitmap(stroke));
            foreach (var preview in new[] { stroke.Translate(new Vector(-.875, 3.19)), stroke.Translate(new Vector(4, -5)),
                stroke.ResizeTo(new Point(26, 32)), stroke.Translate(new Vector(3, 4)) with { Color = Colors.Firebrick } })
            {
                var expected = Pixels(FreehandBitmap(preview with { Points = preview.Points.ToArray() }));
                True(!before.SequenceEqual(expected));
                True(expected.SequenceEqual(Pixels(FreehandBitmap(preview))));
            }
            True(before.SequenceEqual(Pixels(FreehandBitmap(stroke))));
        });
        Test("a subpixel pen drag keeps the exact coverage of its committed image", () =>
        {
            var doc = new CaptureDocument(Solid(128, 96, Colors.White));
            var path = Enumerable.Range(0, 2048).Select(i =>
                new Point(-2 + (double)i * 117 / 2048, 45 + 26 * Math.Sin(12.0 * i / 2048))).ToArray();
            doc.Add(new Annotation { Kind = AnnotationKind.Freehand, Color = Color.FromArgb(165, 92, 180, 200),
                Points = path, Start = path[0], End = path[^1] });
            var preview = doc.Annotations[0].Translate(new Vector(.8206251719131252, 2.204257101381317));
            var before = Pixels(FreehandBitmap(preview, 128, 96));
            doc.Replace(preview);
            True(before.SequenceEqual(Pixels(FreehandBitmap(doc.Annotations[0], 128, 96))));
        });
        // References captured from actual frozen .35 before changing the renderer.
        // Inputs, component hash and full scope: evidence/freehand-render-prototype-0.6.35.json.
        foreach (var fixture in FreehandFixtures())
        {
            var current = fixture;
            Test("freehand pixels retain frozen .35 reference: " + current.Name, () =>
            {
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 128, 96));
                    DocumentRenderer.DrawAnnotation(dc, new Annotation { Kind = AnnotationKind.Freehand, Points = current.Points, Color = current.Color, StrokeWidth = current.Width });
                }
                var image = new RenderTargetBitmap(128, 96, 96, 96, PixelFormats.Pbgra32); image.Render(visual);
                Equal(current.Hash, Convert.ToHexString(SHA256.HashData(Pixels(image))).ToLowerInvariant());
            });
        }
        Test("freehand drawing consumes the current read-only point list without retaining its backing builder", () =>
        {
            var points = new List<Point> { new(8, 8), new(40, 8) };
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) DocumentRenderer.DrawAnnotation(dc, new Annotation { Kind = AnnotationKind.Freehand, Points = points.AsReadOnly(), Color = Colors.Red, StrokeWidth = 4 });
            points[1] = new Point(40, 40); points.Clear();
            var image = new RenderTargetBitmap(48, 48, 96, 96, PixelFormats.Pbgra32); image.Render(visual);
            Equal(Colors.Red, Pixel(image, 30, 8)); Equal((byte)0, Pixels(image)[(30 * 48 + 30) * 4 + 3]);
        });
        Test("freehand drafts redraw appended points while earlier retained drawings remain unchanged", () =>
        {
            var points = new List<Point> { new(8, 8), new(40, 8) };
            var a = new Annotation { Kind = AnnotationKind.Freehand, Points = points.AsReadOnly(), Color = Colors.Red, StrokeWidth = 4 };
            var first = FreehandBitmap(a); points.Add(new Point(40, 40)); var second = FreehandBitmap(a);
            Equal((byte)0, Pixels(first)[(30 * 48 + 40) * 4 + 3]); Equal(Colors.Red, Pixel(second, 40, 30));
        });
        Test("freehand output still places final opaque redactions over a later stroke and preview", () =>
        {
            var doc = new CaptureDocument(Solid(64, 48, Colors.White));
            doc.Add(new Annotation { Kind = AnnotationKind.SolidRedaction, Start = new(16, 0), End = new(48, 48), Color = Color.FromArgb(1, 0, 0, 0) });
            doc.Add(new Annotation { Kind = AnnotationKind.Freehand, Points = new[] { new Point(0, 24), new Point(64, 24) }, Color = Colors.Red, StrokeWidth = 8 });
            Equal(Colors.Black, Pixel(DocumentRenderer.Render(doc), 32, 24));
            Equal(Colors.Black, Pixel(DocumentRenderer.RenderPreview(doc, 32, 24), 16, 12));
        });
        Test("freehand committed output remains independent through builder changes crop undo and redo", () =>
        {
            var points = new List<Point> { new(8, 24), new(56, 24) }; var doc = new CaptureDocument(Solid(64, 48, Colors.White));
            doc.Add(new Annotation { Kind = AnnotationKind.Freehand, Points = points, Color = Colors.Red, StrokeWidth = 4 }); points.Clear();
            doc.SetCrop(new Rect(16, 8, 32, 32)); var image = DocumentRenderer.Render(doc);
            Equal(32, image.PixelWidth); Equal(Colors.Red, Pixel(image, 16, 16));
            doc.Undo(); Equal(64, DocumentRenderer.Render(doc).PixelWidth); doc.Undo(); Equal(Colors.White, Pixel(DocumentRenderer.Render(doc), 32, 24));
            doc.Redo(); doc.Redo(); True(Pixels(image).SequenceEqual(Pixels(DocumentRenderer.Render(doc))));
        });
        Test("freehand rendering accepts a point source implementing only IReadOnlyList", () =>
        {
            var points = new OnlyReadOnlyPoints(new[] { new Point(8, 8), new Point(40, 8) });
            var image = FreehandBitmap(new Annotation { Kind = AnnotationKind.Freehand, Points = points, Color = Colors.Red, StrokeWidth = 4 });
            Equal(Colors.Red, Pixel(image, 30, 8)); Equal(2, points.Count);
        });
    }
    static BitmapSource FreehandBitmap(Annotation a, int width = 48, int height = 48)
    {
        var visual = new DrawingVisual(); using (var dc = visual.RenderOpen()) DocumentRenderer.DrawAnnotation(dc, a);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual); bitmap.Freeze(); return bitmap;
    }
    static IEnumerable<(string Name,IReadOnlyList<Point> Points,Color Color,double Width,string Hash)> FreehandFixtures()
    {
        yield return ("empty",Array.Empty<Point>(),Colors.Red,3,"abd8e2a70d51a53287941838446e6ed141005d401faf597fd7c6de0bbc8c329d");
        yield return ("dot",new[]{new Point(10.25,20.75)},Colors.Red,7,"297acece081d7fcfa1a4cde71484d938762749e38c15387564d177020dfa0cbe");
        yield return ("diagonal",new[]{new Point(-2.5,1.25),new Point(120.5,88.75)},Colors.Blue,.75,"818ec4de31ba1faf3b036c14b1124e305271bb205b0cba9ff4000fc5cd5a2d57");
        yield return ("joins",new[]{new Point(15.25,70),new Point(30,10.5),new Point(30,10.5),new Point(45.75,70),new Point(110,25)},Colors.Red,12,"21e83fbdfa363fa9b82313b35a7504233c43fa5ecb5f94f7bf105013c43ee95b");
        yield return ("alpha",new[]{new Point(1.25,40),new Point(50,10.75),new Point(90,80),new Point(20,25)},Color.FromArgb(96,85,60,210),5.5,"8849565859664d7b2d3fe990a568f3eda2a219d5c255f7ba556fc556fc2ca00a");
        yield return ("repeated",new[]{new Point(60,50),new Point(60,50),new Point(60,50)},Colors.Black,13,"0212fc2f3b365a4941db0035ffb6f8235fbfae9df33f3b3060b8485e95f77b77");
        yield return ("dense",Array.AsReadOnly(Enumerable.Range(0,1000).Select(i=>new Point(i*.12,48+25*Math.Sin(i*.06))).ToArray()),Colors.ForestGreen,2.25,"71d9ffb9fc17aa143d52fc14285ef9eeb5c6dc91a9d5b43777316c0e87524283");
    }
    sealed class OnlyReadOnlyPoints : IReadOnlyList<Point>
    {
        readonly Point[] points; public OnlyReadOnlyPoints(Point[] points) => this.points = points;
        public int Count => points.Length; public Point this[int index] => points[index];
        public IEnumerator<Point> GetEnumerator() => ((IEnumerable<Point>)points).GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
