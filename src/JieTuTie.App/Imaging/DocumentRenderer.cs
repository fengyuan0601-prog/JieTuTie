// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;

namespace JieTuTie.Imaging;

public static class DocumentRenderer
{
    /// <summary>The only external-output route: new flat pixels, no layers or metadata.</summary>
    public static BitmapSource Render(CaptureDocument document)
        => RenderToSize(document,(int)document.CropBounds.Width,(int)document.CropBounds.Height);

    /// <summary>Small in-memory preview through the same crop/annotation/redaction pipeline; no full export allocation.</summary>
    public static BitmapSource RenderPreview(CaptureDocument document,int maxWidth=192,int maxHeight=128)
    {
        ArgumentNullException.ThrowIfNull(document);
        if(maxWidth<1||maxHeight<1||maxWidth>512||maxHeight>512)throw new ArgumentOutOfRangeException(nameof(maxWidth),"预览边长须为 1–512 像素。");
        var crop=document.CropBounds;double scale=Math.Min(1,Math.Min(maxWidth/crop.Width,maxHeight/crop.Height));
        int width=Math.Clamp((int)Math.Round(crop.Width*scale),1,maxWidth),height=Math.Clamp((int)Math.Round(crop.Height*scale),1,maxHeight);
        return RenderToSize(document,width,height);
    }

    private static BitmapSource RenderToSize(CaptureDocument document,int width,int height)
    {
        var crop = document.CropBounds;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height)));
            dc.PushTransform(new ScaleTransform(width/crop.Width,height/crop.Height));
            dc.PushTransform(new TranslateTransform(-crop.X, -crop.Y));
            Draw(dc, document);
            dc.Pop(); dc.Pop();dc.Pop();
        }
        var result = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        result.Render(visual); result.Freeze(); return result;
    }

    public static void Draw(DrawingContext dc, CaptureDocument document, Annotation? transient = null)
    {
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, document.Width, document.Height)));
        dc.DrawImage(document.Source, new Rect(0, 0, document.Width, document.Height));
        foreach (var a in document.Annotations.Where(a => a.Kind != AnnotationKind.SolidRedaction && a.Id != transient?.Id)) DrawAnnotation(dc, a, document.Source);
        if (transient != null && transient.Kind != AnnotationKind.SolidRedaction) DrawAnnotation(dc, transient, document.Source);
        // Redaction is a security boundary: later mosaics must never sample and reveal covered source pixels.
        foreach (var a in document.Annotations.Where(a => a.Kind == AnnotationKind.SolidRedaction && a.Id != transient?.Id)) DrawAnnotation(dc, a, document.Source);
        if (transient?.Kind == AnnotationKind.SolidRedaction) DrawAnnotation(dc, transient, document.Source);
        dc.Pop();
    }

    public static void DrawAnnotation(DrawingContext dc, Annotation a, BitmapSource? source = null)
    {
        var brush = new SolidColorBrush(a.Color);
        var pen = new Pen(brush, a.StrokeWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        // A freehand path uses its points directly; computing its bounds scans them four times.
        var bounds = a.Kind == AnnotationKind.Freehand ? Rect.Empty : a.Bounds;
        switch (a.Kind)
        {
            case AnnotationKind.Rectangle:
                dc.DrawRectangle(null, pen, bounds); break;
            case AnnotationKind.Ellipse:
                dc.DrawEllipse(null, pen, new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2), bounds.Width / 2, bounds.Height / 2); break;
            case AnnotationKind.Arrow:
                // Keep the rounded shaft cap inside the filled head, leaving a clean arrow tip.
                if(ArrowShaftEnd(a) is { } shaftEnd)dc.DrawLine(pen, a.Start, shaftEnd);
                if (CreateArrowHead(a) is { } head) dc.DrawGeometry(brush, null, head);
                break;
            case AnnotationKind.Freehand:
                if (a.Points.Count == 1) dc.DrawEllipse(brush, null, a.Points[0], a.StrokeWidth / 2, a.StrokeWidth / 2);
                else if (a.Points.Count > 1)
                {
                    var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(a.Points[0], false, false); c.PolyLineTo(new PointTail(a.Points), true, false); }
                    g.Freeze(); dc.DrawGeometry(null, pen, g);
                }
                break;
            case AnnotationKind.Text:
                dc.DrawText(a.CreateText(), a.Start); break;
            case AnnotationKind.Number:
                dc.DrawEllipse(brush, null, a.Start, bounds.Width / 2, bounds.Height / 2);
                var text = CreateNumberLabel(a);
                dc.DrawText(text, new Point(a.Start.X - text.Width / 2, a.Start.Y - text.Height / 2)); break;
            case AnnotationKind.SolidRedaction:
                // Alpha is intentionally ignored. Outward-rounded edges cover every affected source pixel.
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(a.Color.R, a.Color.G, a.Color.B)), null, CaptureDocument.RectFromPixels(bounds)); break;
            case AnnotationKind.Highlight:
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(75, a.Color.R, a.Color.G, a.Color.B)), null, bounds); break;
            case AnnotationKind.Mosaic:
                if (source != null) DrawMosaic(dc, source, bounds, Math.Max(6, (int)(a.StrokeWidth * 3)));
                break;
        }
    }

    // WPF consumes these points synchronously into the frozen geometry. This short-lived view
    // avoids a second full point array while leaving committed document snapshots independent.
    private sealed class PointTail : IList<Point>
    {
        private readonly IReadOnlyList<Point> points;
        public PointTail(IReadOnlyList<Point> points) { this.points = points; Count = points.Count - 1; }
        public int Count { get; }
        public bool IsReadOnly => true;
        public Point this[int index]
        {
            get => index >= 0 && index < Count ? points[index + 1] : throw new ArgumentOutOfRangeException(nameof(index));
            set => throw new NotSupportedException();
        }
        public int IndexOf(Point item) { for (int i = 0; i < Count; i++) if (this[i] == item) return i; return -1; }
        public bool Contains(Point item) => IndexOf(item) >= 0;
        public void CopyTo(Point[] array, int arrayIndex)
        {
            ArgumentNullException.ThrowIfNull(array);
            if (arrayIndex < 0 || arrayIndex > array.Length) throw new ArgumentOutOfRangeException(nameof(arrayIndex));
            if (array.Length - arrayIndex < Count) throw new ArgumentException("目标点数组空间不足。", nameof(array));
            for (int i = 0; i < Count; i++) array[arrayIndex + i] = this[i];
        }
        public IEnumerator<Point> GetEnumerator() { for (int i = 0; i < Count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public void Add(Point item) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public void Insert(int index, Point item) => throw new NotSupportedException();
        public bool Remove(Point item) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException();
    }

    private static StreamGeometry? CreateArrowHead(Annotation annotation)
    {
        Vector direction=annotation.End-annotation.Start;if(direction.Length<=.01)return null;
        direction.Normalize();double size=ArrowHeadSize(annotation);var across=new Vector(-direction.Y,direction.X);
        var geometry=new StreamGeometry();using(var context=geometry.Open())
        {
            context.BeginFigure(annotation.End,true,true);
            context.LineTo(annotation.End-direction*size+across*size*.45,true,false);
            context.LineTo(annotation.End-direction*size-across*size*.45,true,false);
        }
        geometry.Freeze();return geometry;
    }

    private static double ArrowHeadSize(Annotation annotation)=>Math.Max(10,annotation.StrokeWidth*4);
    private static Point? ArrowShaftEnd(Annotation annotation)
    {
        Vector direction=annotation.End-annotation.Start;double length=direction.Length;
        if(length<=.01)return annotation.End;
        double inset=ArrowHeadSize(annotation)/2;
        return length<=inset?null:annotation.End-direction*(inset/length);
    }

    internal static Color NumberInk(Color fill)
    {
        static double Linear(byte component){double value=component/255.0;return value<=.04045?value/12.92:Math.Pow((value+.055)/1.055,2.4);}
        static double Luminance(Color color)=>.2126*Linear(color.R)+.7152*Linear(color.G)+.0722*Linear(color.B);
        double background=Luminance(fill);var navy=Color.FromRgb(23,35,61);
        // Preserve the chosen badge fill. Pick readable ink, including white and mid-tone fills.
        return 1.05/(background+.05)>=4.5?Colors.White:(background+.05)/(Luminance(navy)+.05)>=4.5?navy:Colors.Black;
    }

    internal static FormattedText CreateNumberLabel(Annotation annotation)
    {
        var text=new FormattedText(annotation.Number.ToString(CultureInfo.InvariantCulture),CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),annotation.FontSize,new SolidColorBrush(NumberInk(annotation.Color)),1.0);
        double available=annotation.Bounds.Width*.70;
        double fit=Math.Min(1,Math.Min(available/Math.Max(1,text.WidthIncludingTrailingWhitespace),available/Math.Max(1,text.Height)));
        if(fit<1)text.SetFontSize(annotation.FontSize*fit);
        return text;
    }

    private static void DrawMosaic(DrawingContext dc, BitmapSource source, Rect area, int block)
    {
        area.Intersect(new Rect(0, 0, source.PixelWidth, source.PixelHeight));
        if (area.IsEmpty || area.Width < 1 || area.Height < 1) return;
        area = CaptureDocument.RectFromPixels(area);
        block = Math.Max(block, (int)Math.Ceiling(Math.Sqrt(area.Width * area.Height / 100000.0)));
        BitmapSource bgra = source.Format == PixelFormats.Bgra32 ? source : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var sample = new byte[4];
        for (int y = (int)area.Top; y < (int)area.Bottom; y += block)
        for (int x = (int)area.Left; x < (int)area.Right; x += block)
        {
            int w = Math.Min(block, (int)area.Right - x), h = Math.Min(block, (int)area.Bottom - y);
            bgra.CopyPixels(new Int32Rect(x + w / 2, y + h / 2, 1, 1), sample, 4, 0);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(sample[3], sample[2], sample[1], sample[0])), null, new Rect(x, y, w, h));
        }
    }

    public static Annotation? HitTest(CaptureDocument document, Point point, double tolerance = 6)
    {
        // Match Draw: opaque redactions are always painted above all other annotations.
        for(int pass=0;pass<2;pass++)
        for (int i = document.Annotations.Count - 1; i >= 0; i--)
        {
            var a = document.Annotations[i];
            if((a.Kind==AnnotationKind.SolidRedaction)!=(pass==0))continue;
            double t = tolerance + a.StrokeWidth / 2;
            if(a.Kind==AnnotationKind.Arrow)
            {
                // The filled head extends outside the shaft's bounding box; select the pixels users see.
                if(ArrowShaftEnd(a) is { } shaftEnd&&Distance(point,a.Start,shaftEnd)<=t)return a;
                double headReach=ArrowHeadSize(a)*1.1+Math.Max(0,tolerance);
                if((point-a.End).LengthSquared>headReach*headReach)continue;
                if(CreateArrowHead(a) is { } head && (head.FillContains(point)||(tolerance>0&&head.StrokeContains(new Pen(Brushes.Black,tolerance*2),point))))return a;
                continue;
            }
            var b = a.Bounds; b.Inflate(t, t); if (!b.Contains(point)) continue;
            if (a.Kind == AnnotationKind.Freehand && a.Points.Count > 1 && !a.Points.Zip(a.Points.Skip(1), (p, q) => Distance(point, p, q)).Any(d => d <= t)) continue;
            if (a.Kind == AnnotationKind.Rectangle)
            {
                var inner = a.Bounds; inner.Inflate(-Math.Min(t, inner.Width / 2), -Math.Min(t, inner.Height / 2));
                if (inner.Width > 0 && inner.Height > 0 && inner.Contains(point)) continue;
            }
            if (a.Kind == AnnotationKind.Ellipse && a.Bounds.Width > 0 && a.Bounds.Height > 0)
            {
                var center = new Point(a.Bounds.X + a.Bounds.Width / 2, a.Bounds.Y + a.Bounds.Height / 2);
                double norm = Math.Sqrt(Math.Pow((point.X - center.X) / (a.Bounds.Width / 2), 2) + Math.Pow((point.Y - center.Y) / (a.Bounds.Height / 2), 2));
                if (Math.Abs(norm - 1) * Math.Min(a.Bounds.Width, a.Bounds.Height) / 2 > t) continue;
            }
            return a;
        }
        return null;
    }

    private static double Distance(Point p, Point a, Point b)
    {
        Vector v = b - a; double len = v.LengthSquared; if (len < .000001) return (p - a).Length;
        double t = Math.Clamp(Vector.Multiply(p - a, v) / len, 0, 1); return (p - (a + v * t)).Length;
    }
}
