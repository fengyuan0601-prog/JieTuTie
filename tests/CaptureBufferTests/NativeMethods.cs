// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace JieTuTie.Platform;

// Test implementation with no P/Invoke. Every pixel belongs to a test fixture.
internal static class NativeMethods
{
    internal record struct POINT(int X, int Y);
    internal record struct RECT(int Left, int Top, int Right, int Bottom);
    internal record struct MONITORINFO(int Size, RECT Monitor, RECT Work, uint Flags);
    internal record struct BITMAPINFOHEADER(uint Size, int Width, int Height, ushort Planes, ushort BitCount, uint SizeImage);
    internal record struct BITMAPINFO(BITMAPINFOHEADER Header);
    internal delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref RECT rect, IntPtr data);
    internal delegate bool EnumWindowsProc(IntPtr window, IntPtr data);

    internal static Int32Rect[] Areas = [];
    internal static byte[] Pixels = [];
    internal static string Fault = "";
    internal static int Handles, Copies, Flushes;
    private static IntPtr memory;
    private static int stride;
    private static bool selected;

    internal static bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data)
    {
        var rect = default(RECT);
        for (int i = 0; i < Areas.Length; i++) callback(i + 1, 0, ref rect, 0);
        return true;
    }
    internal static bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info)
    {
        var r = Areas[monitor.ToInt32() - 1];
        info.Monitor = info.Work = new RECT(r.X, r.Y, r.X + r.Width, r.Y + r.Height);
        return true;
    }
    internal static int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y) { x = y = 96; return 0; }
    internal static IntPtr GetDC(IntPtr window)
    {
        if (Fault == "source") return 0;
        Handles++;
        return 1;
    }
    internal static IntPtr CreateCompatibleDC(IntPtr dc)
    {
        if (Fault == "destination") return 0;
        Handles++;
        return 2;
    }
    internal static IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO info, uint usage, out IntPtr bits, IntPtr section, uint offset)
    {
        bits = 0;
        if (Fault == "bitmap") return 0;
        var h = info.Header;
        if (h.Height >= 0 || h.BitCount != 32 || h.SizeImage != Pixels.Length || h.Width * -h.Height * 4 != Pixels.Length || memory != 0)
            throw new Exception("Invalid test buffer descriptor");
        stride = checked(4 * h.Width);
        memory = bits = Marshal.AllocHGlobal(Pixels.Length);
        Handles++;
        return 3;
    }
    internal static IntPtr SelectObject(IntPtr dc, IntPtr obj)
    {
        if (obj == 3 && Fault == "selection") return 0;
        if (obj == 3 && Fault == "badHandle") return -1;
        if (obj == 3 && !selected) { selected = true; return 4; }
        if (obj == 4 && selected) { selected = false; return 3; }
        return 0;
    }
    internal static bool BitBlt(IntPtr dst, int x, int y, int width, int height, IntPtr src, int sx, int sy, uint operation)
    {
        Copies++;
        if (Fault == "copy" || Fault == "copy2" && Copies == 2) return false;
        if (!selected) return true; // Simulate writing into a different bitmap.
        if (dst != 2 || src != 1 || x < 0 || y < 0 || width < 1 || height < 1 ||
            x + width > stride / 4 || y + height > Pixels.Length / stride) throw new Exception("Unexpected copy bounds");
        if (width * 4 == stride)
            Marshal.Copy(Pixels, y * stride, memory + y * stride, height * stride);
        else for (int row = y; row < y + height; row++)
        {
            int at = row * stride + x * 4;
            Marshal.Copy(Pixels, at, memory + at, width * 4);
        }
        return true;
    }
    internal static bool GdiFlush() { Flushes++; return Fault != "flush"; }
    internal static bool DeleteObject(IntPtr obj)
    {
        if (selected || obj != 3 || memory == 0) throw new Exception("Invalid object disposal");
        if (Fault == "overwrite") Marshal.Copy(Pixels, 0, memory, Pixels.Length);
        Marshal.FreeHGlobal(memory);
        memory = 0;
        Handles--;
        return true;
    }
    internal static bool DeleteDC(IntPtr dc) { Handles--; return true; }
    internal static int ReleaseDC(IntPtr window, IntPtr dc) { Handles--; return 1; }

    internal static bool GetCursorPos(out POINT point) => throw new NotSupportedException();
    internal static IntPtr GetForegroundWindow() => throw new NotSupportedException();
    internal static bool SetWindowPos(IntPtr w, IntPtr a, int x, int y, int width, int height, uint flags) => throw new NotSupportedException();
    internal static bool GetWindowRect(IntPtr w, out RECT rect) => throw new NotSupportedException();
    internal static void EnumWindows(EnumWindowsProc callback, IntPtr data) => throw new NotSupportedException();
    internal static void GetWindowThreadProcessId(IntPtr w, out uint proc) => throw new NotSupportedException();
    internal static int DwmSetWindowAttribute(IntPtr w, uint a, ref int value, int size) => throw new NotSupportedException();
    internal static int DwmGetCloaked(IntPtr w, uint a, out int value, int size) => throw new NotSupportedException();
    internal static int DwmFlush() => throw new NotSupportedException();
    internal static bool IsWindowVisible(IntPtr w) => throw new NotSupportedException();
    internal static bool IsIconic(IntPtr w) => throw new NotSupportedException();
    internal static int DwmGetWindowAttribute(IntPtr w, uint a, out RECT rect, int size) => throw new NotSupportedException();
}
