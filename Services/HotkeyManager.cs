using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace QuickTV.Services;

public class HotkeyManager : IDisposable
{
    public const uint MOD_ALT = 1u;
    public const uint MOD_CONTROL = 2u;
    public const uint MOD_SHIFT = 4u;
    public const uint MOD_NOREPEAT = 16384u;
    public const int WM_HOTKEY = 786;

    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _hotkeyActions = new Dictionary<int, Action>();
    private int _currentId = 1;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    public HotkeyManager(nint handle)
    {
        _source = HwndSource.FromHwnd(handle) ?? throw new ArgumentException("Handle inválido para HwndSource.");
        _source.AddHook(HwndHook);
    }

    public int Register(uint modifiers, uint vk, Action callback)
    {
        int id = _currentId++;
        _hotkeyActions[id] = callback;
        RegisterHotKey(_source.Handle, id, modifiers | MOD_NOREPEAT, vk);
        return id;
    }

    private nint HwndHook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = ((IntPtr)wParam).ToInt32();
            if (_hotkeyActions.TryGetValue(id, out Action? action))
            {
                action?.Invoke();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (int id in _hotkeyActions.Keys)
        {
            UnregisterHotKey(_source.Handle, id);
        }
        _hotkeyActions.Clear();
        _source.RemoveHook(HwndHook);
    }
}
