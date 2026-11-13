// SPDX-License-Identifier: GPL-3.0-or-later
using System.Windows;
using System.Windows.Media;
using JieTuTie.Core;

namespace JieTuTie.Imaging;

/// <summary>Editing feedback in screen DIP; never used by document export.</summary>
internal static class SelectionChrome
{
    private static readonly SolidColorBrush Accent=CreateAccent();
    private static readonly Pen Halo=CreatePen(Brushes.White,3.5,false),Outline=CreatePen(Accent,1.5,false),Dashed=CreatePen(Accent,1.5,true);
    private static readonly SolidColorBrush DraftFill=CreateDraftFill();
    private static SolidColorBrush CreateAccent(){var brush=new SolidColorBrush(Color.FromRgb(72,91,193));brush.Freeze();return brush;}
    private static SolidColorBrush CreateDraftFill(){var brush=new SolidColorBrush(Color.FromArgb(30,72,91,193));brush.Freeze();return brush;}
    private static Pen CreatePen(Brush brush,double width,bool dashed){var pen=new Pen(brush,width);if(dashed)pen.DashStyle=DashStyles.Dash;pen.Freeze();return pen;}
    private static Rect Scale(Rect bounds,double sx,double sy)=>new(bounds.X*sx,bounds.Y*sy,bounds.Width*sx,bounds.Height*sy);
    internal static Rect Handle(Annotation annotation,double sx,double sy)
    {
        var corner=annotation.Bounds.BottomRight;return new Rect(corner.X,corner.Y,8/sx,8/sy);
    }
    internal static bool HitHandle(Annotation annotation,Point point,double sx,double sy)
    {
        var handle=Handle(annotation,sx,sy);handle.Inflate(4/sx,4/sy);return handle.Contains(point);
    }
    internal static void DrawSelection(DrawingContext dc,Annotation annotation,double sx,double sy)
    {
        // Cancel only the image scale while retaining the caller's position/clip.
        dc.PushTransform(new ScaleTransform(1/sx,1/sy));
        var bounds=Scale(annotation.Bounds,sx,sy);bounds.Inflate(4,4);dc.DrawRectangle(null,Halo,bounds);dc.DrawRectangle(null,Dashed,bounds);
        dc.DrawRoundedRectangle(Brushes.White,Outline,Scale(Handle(annotation,sx,sy),sx,sy),1.5,1.5);dc.Pop();
    }
    internal static void DrawCrop(DrawingContext dc,Rect crop,double sx,double sy,bool pending)
    {
        dc.PushTransform(new ScaleTransform(1/sx,1/sy));var bounds=Scale(crop,sx,sy);if(pending)dc.DrawRectangle(DraftFill,null,bounds);dc.DrawRectangle(null,Halo,bounds);dc.DrawRectangle(null,pending?Outline:Dashed,bounds);dc.Pop();
    }
}
