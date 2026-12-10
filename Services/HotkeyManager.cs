using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QuickTV.Services;

public enum HotkeyRegistrationMode
{
    Failed,
    Win32HotKey,
    LowLevelHook
}

public sealed class HotkeyManager : IDisposable
{
    public const uint MOD_NONE = 0x0000;
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;

    private const int WM_HOTKEY = 0x0312;
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;

    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12;

    private delegate nint LowLevelKeyboardProc(int nCode, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public nuint dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern nint GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private sealed class HotkeyMessageWindow : NativeWindow, IDisposable
    {
        private readonly Action<int> _onHotkey;

        public HotkeyMessageWindow(Action<int> onHotkey)
        {
            _onHotkey = onHotkey;
            CreateHandle(new CreateParams
            {
                Caption = "QUIK_HotkeySink"
            });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                _onHotkey(m.WParam.ToInt32());
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }

    private sealed record HookBinding(uint Modifiers, uint Vk, Action Callback);

    private readonly HotkeyMessageWindow _messageWindow;
    private readonly Dictionary<int, Action> _win32Hotkeys = new();
    private readonly List<HookBinding> _hookBindings = new();
    private readonly HashSet<uint> _pressedHookKeys = new();

    private LowLevelKeyboardProc? _hookCallback;
    private nint _hookHandle = IntPtr.Zero;
    private int _currentId = 1;
    private bool _disposed;

    public HotkeyManager()
    {
        _messageWindow = new HotkeyMessageWindow(OnWin32Hotkey);
    }

    public HotkeyRegistrationMode Register(uint modifiers, uint vk, Action callback)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        int id = _currentId++;
        uint cleanModifiers = modifiers & ~MOD_NOREPEAT;

        if (_messageWindow.Handle != IntPtr.Zero &&
            RegisterHotKey(_messageWindow.Handle, id, cleanModifiers | MOD_NOREPEAT, vk))
        {
            _win32Hotkeys[id] = callback;
            return HotkeyRegistrationMode.Win32HotKey;
        }

        // Fallback para Low-Level Keyboard Hook caso outro aplicativo já tenha registrado o atalho no Windows 11
        _hookBindings.Add(new HookBinding(cleanModifiers, vk, callback));
        if (EnsureLowLevelHook())
        {
            return HotkeyRegistrationMode.LowLevelHook;
        }

        return HotkeyRegistrationMode.Failed;
    }

    private void OnWin32Hotkey(int id)
    {
        if (_win32Hotkeys.TryGetValue(id, out Action? action))
        {
            action.Invoke();
        }
    }

    private bool EnsureLowLevelHook()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            return true;
        }

        _hookCallback = HookProc;
        using Process currentProcess = Process.GetCurrentProcess();
        using ProcessModule? mainModule = currentProcess.MainModule;
        nint moduleHandle = mainModule != null ? GetModuleHandle(mainModule.ModuleName) : IntPtr.Zero;

        _hookHandle = SetWindowsHookEx(WH_KEYBOARD_LL, _hookCallback, moduleHandle, 0);
        return _hookHandle != IntPtr.Zero;
    }

    private nint HookProc(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            KBDLLHOOKSTRUCT kb = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);

            if (msg == WM_KEYUP || msg == WM_SYSKEYUP)
            {
                _pressedHookKeys.Remove(kb.vkCode);
            }
            else if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
            {
                if (_pressedHookKeys.Add(kb.vkCode))
                {
                    bool altDown = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
                    bool ctrlDown = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
                    bool shiftDown = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;

                    uint currentMods = MOD_NONE;
                    if (altDown) currentMods |= MOD_ALT;
                    if (ctrlDown) currentMods |= MOD_CONTROL;
                    if (shiftDown) currentMods |= MOD_SHIFT;

                    foreach (HookBinding binding in _hookBindings)
                    {
                        if (binding.Vk == kb.vkCode && binding.Modifiers == currentMods)
                        {
                            // Dispara fora do hook para nunca estourar o LowLevelHooksTimeout do Windows 11
                            Action cb = binding.Callback;
                            System.Threading.ThreadPool.QueueUserWorkItem(_ => cb());
                            break;
                        }
                    }
                }
            }
        }

        return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        foreach (int id in _win32Hotkeys.Keys)
        {
            UnregisterHotKey(_messageWindow.Handle, id);
        }
        _win32Hotkeys.Clear();
        _messageWindow.Dispose();

        if (_hookHandle != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
        _hookBindings.Clear();
        _pressedHookKeys.Clear();
        _hookCallback = null;
    }
}
