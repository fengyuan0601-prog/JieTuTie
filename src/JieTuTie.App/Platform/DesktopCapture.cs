using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using JieTuTie.Core;
using Lanes = System.Numerics.Vector<uint>;

namespace JieTuTie.Platform;

public sealed record MonitorInfo(IntPtr Handle, Int32Rect Bounds, Int32Rect WorkArea, double ScaleX, double ScaleY, bool Primary);
public enum CaptureAction { Edit, Pin, Copied, Saved, Scroll }
public sealed record CaptureResult(BitmapSource Image, Int32Rect Bounds, CaptureAction Action = CaptureAction.Edit, CaptureDocument? Document = null);

/// <summary>All rectangles in this service are physical desktop pixels, including negative coordinates.</summary>
public static class DesktopCapture
{
    public const long MaximumPixels = 80_000_000;
    public static IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var result = new List<MonitorInfo>();
        NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref NativeMethods.RECT rect, IntPtr data) =>
        {
            var info = new NativeMethods.MONITORINFO { Size = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
            if (NativeMethods.GetMonitorInfo(h, ref info))
            {
                uint x = 96, y = 96;
                try { if (NativeMethods.GetDpiForMonitor(h, 0, out x, out y) != 0) x = y = 96; } catch (DllNotFoundException) { }
                result.Add(new(h, ToRect(info.Monitor), ToRect(info.Work), Math.Max(x, 96) / 96.0, Math.Max(y, 96) / 96.0, (info.Flags & 1) != 0));
            }
            return true;
        }, IntPtr.Zero);
        if (result.Count == 0) throw new InvalidOperationException("未检测到可用显示器。");
        return result;
    }

    public static Point GetCursorPosition() { NativeMethods.GetCursorPos(out var p); return new Point(p.X, p.Y); }
    public static MonitorInfo GetCurrentMonitor()
    {
        var p = GetCursorPosition(); var monitors = GetMonitors();
        return monitors.FirstOrDefault(m => Contains(m.Bounds, p)) ?? monitors.FirstOrDefault(m => m.Primary) ?? monitors[0];
    }
    public static Int32Rect GetVirtualBounds() => Union(GetMonitors().Select(m => m.Bounds));
    public static Int32Rect? GetForegroundWindowBounds() => GetWindowBounds(NativeMethods.GetForegroundWindow());
    public static CaptureResult CaptureDesktop() => CaptureRegion(GetVirtualBounds());
    public static CaptureResult CaptureCurrentMonitor() => CaptureRegion(GetCurrentMonitor().Bounds);
    public static CaptureResult? CaptureForegroundWindow() => GetForegroundWindowBounds() is { } rect ? CaptureRegion(rect) : null;

    /// <summary>Positions an existing WPF window in physical desktop pixels without activating or resizing it.</summary>
    public static void PlaceWindowPhysical(Window window, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(window); window.Dispatcher.VerifyAccess();
        var handle = new WindowInteropHelper(window).EnsureHandle();
        if (!NativeMethods.SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010))
            throw new InvalidOperationException("无法移动贴图窗口。");
    }

    public static Int32Rect? GetWindowPhysicalBounds(Window window)
    {
        ArgumentNullException.ThrowIfNull(window); window.Dispatcher.VerifyAccess();
        var handle = new WindowInteropHelper(window).Handle;
        return handle != IntPtr.Zero && NativeMethods.GetWindowRect(handle, out var r) ? ToRect(r) : null;
    }

    public static CaptureResult CaptureRegion(Int32Rect bounds)
    {
        ValidateBounds(bounds);
        int stride = checked(bounds.Width * 4); int length = checked(stride * bounds.Height);
        IntPtr screen = NativeMethods.GetDC(IntPtr.Zero), memory = IntPtr.Zero, bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            if (screen == IntPtr.Zero) throw new Win32Exception("无法读取当前桌面。");
            memory = NativeMethods.CreateCompatibleDC(screen);
            if (memory == IntPtr.Zero) throw new Win32Exception("无法创建截图缓冲区。");
            var info = new NativeMethods.BITMAPINFO { Header = new NativeMethods.BITMAPINFOHEADER { Size = 40, Width = bounds.Width, Height = -bounds.Height, Planes = 1, BitCount = 32, SizeImage = (uint)length } };
            bitmap = NativeMethods.CreateDIBSection(screen, ref info, 0, out var bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero || bits == IntPtr.Zero) throw new Win32Exception("无法创建截图像素缓冲区。");
            var selected = NativeMethods.SelectObject(memory, bitmap);
            if (selected == IntPtr.Zero || selected == new IntPtr(-1)) throw new Win32Exception("无法选择截图缓冲区。");
            previous = selected;
            // This top-down 32-bit DIB owns exactly length bytes through DeleteObject.
            // Always clear gaps, and only read the bitmap after a successful flush.
            Span<uint> pixels;
            unsafe { pixels = new Span<uint>((void*)bits, length / sizeof(uint)); }
            pixels.Clear();
            var intersections = GetMonitors().Select(m => Intersect(bounds, m.Bounds)).Where(r => r.Width > 0 && r.Height > 0).ToArray();
            foreach (var r in intersections)
                if (!NativeMethods.BitBlt(memory, r.X - bounds.X, r.Y - bounds.Y, r.Width, r.Height, screen, r.X, r.Y, 0x00CC0020 | 0x40000000))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "桌面截图失败，请退出安全桌面后重试。");
            if (!NativeMethods.GdiFlush()) throw new Win32Exception("截图未能完整写入，请重试。");
            foreach (var r in intersections)
            {
                int start = checked((r.Y - bounds.Y) * bounds.Width + (r.X - bounds.X));
                if (r.Width == bounds.Width) SetOpaque(pixels.Slice(start, r.Width * r.Height));
                else for (int row = 0; row < r.Height; row++)
                    SetOpaque(pixels.Slice(start + row * bounds.Width, r.Width));
            }
            var image = BitmapSource.Create(bounds.Width, bounds.Height, 96, 96, PixelFormats.Bgra32, null, bits, length, stride);
            image.Freeze();
            return new CaptureResult(image, bounds);
        }
        finally
        {
            if (previous != IntPtr.Zero && memory != IntPtr.Zero) NativeMethods.SelectObject(memory, previous);
            if (bitmap != IntPtr.Zero) NativeMethods.DeleteObject(bitmap);
            if (memory != IntPtr.Zero) NativeMethods.DeleteDC(memory);
            if (screen != IntPtr.Zero) NativeMethods.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    private static void SetOpaque(Span<uint> pixels)
    {
        const uint alpha = 0xff000000;
        var groups = MemoryMarshal.Cast<uint, Lanes>(pixels);
        var mask = new Lanes(alpha);
        for (int i = 0; i < groups.Length; i++) groups[i] |= mask;
        for (int i = groups.Length * Lanes.Count; i < pixels.Length; i++) pixels[i] |= alpha;
    }

    internal static void ValidateBounds(Int32Rect bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0 || bounds.Width > CaptureDocument.MaxDimension || bounds.Height > CaptureDocument.MaxDimension || (long)bounds.Width * bounds.Height > MaximumPixels)
            throw new ArgumentOutOfRangeException(nameof(bounds), "截图区域为空或超过上限（单边 60,000 像素、总计 8000 万像素）。");
    }

    internal static IReadOnlyList<Int32Rect> GetVisibleWindowBounds()
    {
        var windows = new List<Int32Rect>(); uint own = (uint)Environment.ProcessId; var desktop = GetVirtualBounds();
        NativeMethods.EnumWindows((window, _) =>
        {
            NativeMethods.GetWindowThreadProcessId(window, out uint process);
            if (process != own && GetWindowBounds(window, desktop) is { } r) windows.Add(r);
            return true;
        }, IntPtr.Zero);
        return windows;
    }
    // Cloaking drops the app's own windows from the very next composed frame; a plain Hide() still plays the close animation, which leaked them into full-desktop captures (VM Q9).
    public static bool SetCloaked(IntPtr window, bool cloaked)
    {
        int value = cloaked ? 1 : 0;
        try { return window != IntPtr.Zero && NativeMethods.DwmSetWindowAttribute(window, 13, ref value, sizeof(int)) == 0; } catch (DllNotFoundException) { return false; }
    }
    public static bool IsCloaked(IntPtr window) => NativeMethods.DwmGetCloaked(window, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0;
    public static void WaitForComposition(int frames = 2) { for (int i = 0; i < frames; i++) if (NativeMethods.DwmFlush() != 0) break; }
    internal static Int32Rect? GetWindowBounds(IntPtr window, Int32Rect? desktop = null)
    {
        if (window == IntPtr.Zero || !NativeMethods.IsWindowVisible(window) || NativeMethods.IsIconic(window)) return null;
        if (NativeMethods.DwmGetCloaked(window, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return null;
        if (NativeMethods.DwmGetWindowAttribute(window, 9, out var rect, Marshal.SizeOf<NativeMethods.RECT>()) != 0 && !NativeMethods.GetWindowRect(window, out rect)) return null;
        var result = Intersect(ToRect(rect), desktop ?? GetVirtualBounds());
        return result.Width > 1 && result.Height > 1 ? result : null;
    }
    internal static Int32Rect ToRect(NativeMethods.RECT r) => new(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));
    public static bool Contains(Int32Rect r, Point p) => p.X >= r.X && p.X < (long)r.X + r.Width && p.Y >= r.Y && p.Y < (long)r.Y + r.Height;
    public static Int32Rect Intersect(Int32Rect a, Int32Rect b)
    {
        int x = Math.Max(a.X, b.X), y = Math.Max(a.Y, b.Y);
        int right = Math.Min(a.X + a.Width, b.X + b.Width), bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);
        return new(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
    }
    internal static Int32Rect Union(IEnumerable<Int32Rect> source)
    {
        var r = source.ToArray(); int x = r.Min(a => a.X), y = r.Min(a => a.Y);
        return new(x, y, r.Max(a => a.X + a.Width) - x, r.Max(a => a.Y + a.Height) - y);
    }
}
