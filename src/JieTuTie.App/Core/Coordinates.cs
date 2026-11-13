// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Windows;

namespace JieTuTie.Core;

/// <summary>Explicit conversions prevent the primary monitor DPI leaking into other monitor mappings.</summary>
public static class Coordinates
{
    public static Point DesktopToDocument(Point desktopPhysical, Point capturePhysicalOrigin) =>
        new(desktopPhysical.X - capturePhysicalOrigin.X, desktopPhysical.Y - capturePhysicalOrigin.Y);
    public static Point DocumentToView(Point document, double zoom) { CheckScale(zoom); return new(document.X * zoom, document.Y * zoom); }
    public static Point ViewToDocument(Point dip, double zoom) { CheckScale(zoom); return new(dip.X / zoom, dip.Y / zoom); }
    public static Point PhysicalToDip(Point physical, Point monitorPhysicalOrigin, double dpiX, double dpiY)
    {
        CheckScale(dpiX); CheckScale(dpiY);
        return new((physical.X - monitorPhysicalOrigin.X) * 96 / dpiX, (physical.Y - monitorPhysicalOrigin.Y) * 96 / dpiY);
    }
    /// <summary>Physical rectangles must leave a 32-DIP grip on one work area; smaller windows remain fully visible.</summary>
    public static bool HasUsableVisibleArea(Rect window, Rect workArea, double dpiX, double dpiY)
    {
        CheckArea(window,nameof(window));CheckArea(workArea,nameof(workArea));CheckScale(dpiX);CheckScale(dpiY);
        var visible=Rect.Intersect(window,workArea);
        return !visible.IsEmpty&&visible.Width>0&&visible.Height>0
            &&visible.Width>=Math.Min(window.Width,32*dpiX/96)
            &&visible.Height>=Math.Min(window.Height,32*dpiY/96);
    }
    /// <summary>Recover into a physical work area with a DIP inset, keeping a nearly full-size window inside.</summary>
    public static Point RecoveryOrigin(Rect window, Rect workArea, double dpiX, double dpiY, double insetDip=24)
    {
        CheckArea(window,nameof(window));CheckArea(workArea,nameof(workArea));CheckScale(dpiX);CheckScale(dpiY);
        if(!double.IsFinite(insetDip)||insetDip<0)throw new ArgumentOutOfRangeException(nameof(insetDip));
        return new(workArea.Left+Math.Min(insetDip*dpiX/96,Math.Max(0,workArea.Width-window.Width)),
            workArea.Top+Math.Min(insetDip*dpiY/96,Math.Max(0,workArea.Height-window.Height)));
    }
    private static void CheckArea(Rect area,string name)
    {
        if(area.IsEmpty||area.Width<=0||area.Height<=0||!double.IsFinite(area.Left)||!double.IsFinite(area.Top)||!double.IsFinite(area.Right)||!double.IsFinite(area.Bottom))
            throw new ArgumentException("窗口与工作区须为有效的正尺寸矩形。",name);
    }
    private static void CheckScale(double scale) { if (!double.IsFinite(scale) || scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale)); }
}
