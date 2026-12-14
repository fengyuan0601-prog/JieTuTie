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
                return new Rect(new Point(Points.Min(p => p.X), Points.Min(p => p.Y)), new Point(Points.Max(p => p.X), Points.Max(p => p.Y)));
            return new Rect(Start, End);
        }
    }

    public Annotation Translate(Vector offset) => this with
    {
        Start = Start + offset,
        End = End + offset,
        Points = Array.AsReadOnly(Points.Select(p => p + offset).ToArray())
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
            return this with { Start = ScalePoint(Start), End = ScalePoint(End), Points = Array.AsReadOnly(Points.Select(ScalePoint).ToArray()) };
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

    internal Annotation Snapshot() => this with { Points = Array.AsReadOnly(Points.ToArray()), Text = Text ?? "" };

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
