using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using System.Windows.Interop;

namespace JieTuTie.Platform;

public sealed class HotkeyService : IDisposable
{
    public const uint Alt = 0x0001, Ctrl = 0x0002, Shift = 0x0004, Win = 0x0008;
    private readonly HwndSource source;
    private readonly Dictionary<int, Action> actions = new();
    private bool disposed;
    public HotkeyService()
    {
        source = new HwndSource(new HwndSourceParameters("JieTuTie.Hotkeys") { Width = 0, Height = 0, WindowStyle = 0 });
        source.AddHook(HandleMessage);
    }
    public bool Register(int id, uint modifiers, Key key, Action callback)
    {
        ObjectDisposedException.ThrowIf(disposed, this); ArgumentNullException.ThrowIfNull(callback);
        Unregister(id);
        if (key == Key.None || !NativeMethods.RegisterHotKey(source.Handle, id, modifiers | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(key))) return false;
        actions[id] = callback; return true;
    }
    public void Unregister(int id)
    {
        if (!disposed && actions.Remove(id)) NativeMethods.UnregisterHotKey(source.Handle, id);
    }
    private IntPtr HandleMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x0312 && actions.TryGetValue(wParam.ToInt32(), out var callback))
        { handled = true; source.Dispatcher.BeginInvoke(callback); }
        return IntPtr.Zero;
    }
    public void Dispose()
    {
        if (disposed) return;
        foreach (int id in actions.Keys.ToArray()) Unregister(id);
        source.RemoveHook(HandleMessage); source.Dispose(); disposed = true;
    }
}
