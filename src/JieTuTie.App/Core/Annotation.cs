// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace JieTuTie.Core;

public enum AnnotationKind { Rectangle, Ellipse, Arrow, Freehand, Text, Number, SolidRedaction, Highlight, Mosaic }

/// <summary>All positions and widths are source-image pixels, independent of display DPI.</summary>
public sealed record Annotation
{
    internal const int MaxPoints = 100_000;
    public Guid Id { get; init; } = Guid.NewGuid();
    public AnnotationKind Kind { get; init; }
    public Point Start { get; init; }
    public Point End { get; init; }
    public IReadOnlyList<Point> Points { get; init; } = Array.Empty<Point>();
    public Color Color { get; init; } = Color.FromRgb(240, 82, 82);
    public double StrokeWidth { get; init; } = 3;
    public string Text { get; init; } = "";
    public double FontSize { get; init; } = 24;
    public int Number { get; init; } = 1;

    public Rect Bounds
    {
        get
        {
            if (Kind == AnnotationKind.Text)
            {
                var text = CreateText();
                return new Rect(Start, new Size(Math.Max(1, text.WidthIncludingTrailingWhitespace), Math.Max(1, text.Height)));
            }
            if (Kind == AnnotationKind.Number)
            {
                double size = Math.Max(28, FontSize * 1.6);
                return new Rect(Start.X - size / 2, Start.Y - size / 2, size, size);
            }
            if (Kind == AnnotationKind.Freehand && Points.Count > 0)
            {
                var (min, max) = Points is Stroke stroke ? stroke.Limits : Extrema(Points);
                return new Rect(min, max);
            }
            return new Rect(Start, End);
        }
    }

    private static (Point Min, Point Max) Extrema(IReadOnlyList<Point> points)
    {
        var min = points[0];
        var max = min;
        for (int i = 1; i < points.Count; i++)
        {
            var p = points[i];
            min = new Point(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y));
            max = new Point(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y));
        }
        return (min, max);
    }

    // A drag reads a committed immutable path. Translation and positive per-axis
    // scale preserve extrema. Flatten on commit or composition, never chain views.
    private sealed class Stroke(Point[] samples, (Point Min, Point Max) extrema, Func<Point, Point>? map = null) : IReadOnlyList<Point>
    {
        public int Count => samples.Length;
        public Point this[int i] => map == null ? samples[i] : map(samples[i]);
        public (Point, Point) Limits => map == null ? extrema : (map(extrema.Min), map(extrema.Max));
        public IEnumerator<Point> GetEnumerator() { for (int i = 0; i < Count; i++) yield return this[i]; }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

        public static IReadOnlyList<Point> Freeze(IReadOnlyList<Point> source, Func<Point, Point>? transform = null)
        {
            if (source.Count == 0) return Array.Empty<Point>();
            if (source is Stroke path && path.IsFlat) return path.Project(transform);
            var copy = new Point[source.Count];
            for (int i = 0; i < copy.Length; i++)
                copy[i] = transform == null ? source[i] : transform(source[i]);
            return new Stroke(copy, Extrema(copy));
        }

        private bool IsFlat => map == null;
        private Stroke Project(Func<Point, Point>? transform) => transform == null ? this : new Stroke(samples, extrema, transform);
        private WeakReference<StreamGeometry>? geometry;

        // Keep the exact sampled coordinates. Translating a previous WPF drawing
        // can round its antialiased edges differently from the committed output.
        public StreamGeometry? Ink()
        {
            if (!IsFlat || Count < 2) return null;
            if (geometry != null && geometry.TryGetTarget(out var existing)) return existing;
            var shape = new StreamGeometry();
            using (var ctx = shape.Open())
            {
                ctx.BeginFigure(samples[0], false, false);
                ctx.PolyLineTo(new ArraySegment<Point>(samples, 1, Count - 1), true, false);
            }
            shape.Freeze();
            geometry = new(shape);
            return shape;
        }
    }

    internal StreamGeometry? FrozenInk => (Points as Stroke)?.Ink();

    public Annotation Translate(Vector offset) => this with
    {
        Start = Start + offset,
        End = End + offset,
        Points = Stroke.Freeze(Points, p => p + offset)
    };

    /// <summary>Resize from the displayed bottom-right handle, keeping the top-left anchor fixed.</summary>
    public Annotation ResizeTo(Point bottomRight)
    {
        var b = Bounds;
        double newWidth = Math.Max(1, bottomRight.X - b.Left), newHeight = Math.Max(1, bottomRight.Y - b.Top);
        double sx = newWidth / Math.Max(1, b.Width), sy = newHeight / Math.Max(1, b.Height);
        if (Kind is AnnotationKind.Text or AnnotationKind.Number)
        {
            // Text stays readable with a uniform font scale. Either handle axis can drive the change.
            double scale = Math.Abs(sx - 1) > Math.Abs(sy - 1) ? sx : sy;
            double size = Math.Clamp(FontSize * scale, 6, 512);
            if (Kind == AnnotationKind.Text) return this with { FontSize = size };
            double diameter = Math.Max(28, size * 1.6);
            var center = new Point(b.Left + diameter / 2, b.Top + diameter / 2);
            return this with { FontSize = size, Start = center, End = center };
        }
        Point ScalePoint(Point p) => new(b.Left + (p.X - b.Left) * sx, b.Top + (p.Y - b.Top) * sy);
        if (Kind == AnnotationKind.Freehand)
            return this with { Start = ScalePoint(Start), End = ScalePoint(End), Points = Stroke.Freeze(Points, ScalePoint) };
        if (Kind == AnnotationKind.Arrow)
        {
            Point ArrowPoint(Point p)
            {
                double x = b.Width > .001 ? (p.X - b.Left) / b.Width : (b.Height > .001 ? (p.Y - b.Top) / b.Height : 0);
                double y = b.Height > .001 ? (p.Y - b.Top) / b.Height : (b.Width > .001 ? (p.X - b.Left) / b.Width : 0);
                return new Point(b.Left + x * newWidth, b.Top + y * newHeight);
            }
            return this with { Start = ArrowPoint(Start), End = ArrowPoint(End) };
        }
        // Normalize reverse-drag rectangles so the visible handle always changes the intended corner.
        return this with { Start = b.TopLeft, End = new Point(b.Left + newWidth, b.Top + newHeight) };
    }

    public FormattedText CreateText(string? overrideText = null, Brush? brush = null) => new(
        overrideText ?? Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
        Math.Clamp(FontSize, 6, 512), brush ?? new SolidColorBrush(Color), 1.0);

    internal Annotation Snapshot() => this with { Points = Stroke.Freeze(Points), Text = Text ?? "" };

    internal bool SameContent(Annotation other)=>Id==other.Id&&Kind==other.Kind&&Start==other.Start&&End==other.End&&Color==other.Color&&StrokeWidth==other.StrokeWidth&&FontSize==other.FontSize&&Number==other.Number&&string.Equals(Text??"",other.Text??"",StringComparison.Ordinal)&&Points.SequenceEqual(other.Points);

    // Conservative content accounting, not a process peak-memory measurement.
    internal long EstimatedBytes=>192L+Points.Count*16L+(Text?.Length??0)*2L;

    internal void Validate()
    {
        static bool Finite(Point p) => double.IsFinite(p.X) && double.IsFinite(p.Y);
        if(Points==null||Points.Count>MaxPoints||(Text?.Length??0)>100000)throw new ArgumentException("标注内容超过容量限制或点集无效。");
        if(!Enum.IsDefined(Kind))throw new ArgumentException("标注类型无效。");
        if (!Finite(Start) || !Finite(End) || Points.Any(p => !Finite(p))) throw new ArgumentException("标注坐标无效。");
        if (!double.IsFinite(StrokeWidth) || StrokeWidth < 0.5 || StrokeWidth > 512) throw new ArgumentException("线宽须为 0.5–512 像素。");
        if (!double.IsFinite(FontSize) || FontSize < 6 || FontSize > 512) throw new ArgumentException("字号须为 6–512 像素。");
    }
}
