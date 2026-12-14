// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace JieTuTie.Core;

// Both editors supply document pixels. Only the active pen draft borrows the
// sample list. CaptureDocument freezes its own snapshot before the list clears.
internal static class AnnotationGesture
{
    internal static Annotation? Transform(Annotation? original, Point start, Point end, bool resize, Vector offset)
        => original == null || start == end ? null :
            resize ? original.ResizeTo(end + offset) : original.Translate(end - start);

    internal static Annotation Shape(string tool, Point start, Point end, Color color, double width,
        List<Point> points, Annotation? draft, ref bool limitReported, out string? warning)
    {
        warning = null;
        if (tool == "画笔" && (points.Count == 0 || points[^1] != end))
        {
            if (points.Count < Annotation.MaxPoints) points.Add(end);
            else
            {
                points[^1] = end;
                if (!limitReported) warning = "笔迹点数已达上限，后续仅更新终点；请松开后另画一笔。";
                limitReported = true;
            }
        }
        if (draft != null) return draft with { End = end, Color = color, StrokeWidth = width };
        var kind = tool switch
        {
            "矩形" => AnnotationKind.Rectangle, "椭圆" => AnnotationKind.Ellipse,
            "箭头" => AnnotationKind.Arrow, "画笔" => AnnotationKind.Freehand,
            "高亮" => AnnotationKind.Highlight, "马赛克" => AnnotationKind.Mosaic,
            "遮挡" => AnnotationKind.SolidRedaction,
            _ => throw new ArgumentException("未知绘图工具。", nameof(tool))
        };
        return new Annotation { Kind = kind, Start = start, End = end, Color = color, StrokeWidth = width,
            Points = kind == AnnotationKind.Freehand ? points.AsReadOnly() : Array.Empty<Point>() };
    }

    internal static Annotation? Commit(CaptureDocument document, Annotation draft, bool replace)
    {
        if (replace) document.Replace(draft);
        else if (draft.Kind == AnnotationKind.Freehand && draft.Points.Count > 0 ||
                 draft.Bounds.Width >= 1 || draft.Bounds.Height >= 1) document.Add(draft);
        else return null;
        return document.Annotations.FirstOrDefault(a => a.Id == draft.Id);
    }
}
