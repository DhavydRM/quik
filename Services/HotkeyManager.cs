using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QuickTV.Services;

// Mostra de qual forma o atalho global foi registrado (Win32, Hook ou Falhou)
public enum HotkeyRegistrationMode
{
    Failed,
    Win32HotKey,
    LowLevelHook
}

// Registra e escuta os atalhos globais de teclado no Windows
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

    // Funções nativas do Windows para registrar atalhos e ler teclas globalmente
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

    // Janela invisível usada apenas para receber os avisos de atalho do Windows
    private sealed class HotkeyMessageWindow : NativeWindow, IDisposable
    {
        private readonly Action<int> _onHotkey;

        // Cria a janela invisível de mensagens
        public HotkeyMessageWindow(Action<int> onHotkey)
        {
            _onHotkey = onHotkey;
            CreateHandle(new CreateParams
            {
                Caption = "QUIK_HotkeySink"
            });
        }

        // Intercepta mensagens do Windows para avisar quando um atalho for apertado
        protected override void WndProc(ref Message m)
        {
            // Se a mensagem recebida for de atalho global, chama a ação correspondente
            if (m.Msg == WM_HOTKEY)
            {
                _onHotkey(m.WParam.ToInt32());
                return;
            }
            base.WndProc(ref m);
        }

        // Destrói o handle da janela ao encerrar
        public void Dispose()
        {
            // Só destrói se o handle ainda estiver ativo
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

    // Inicializa a janela invisível que vai escutar os atalhos
    public HotkeyManager()
    {
        _messageWindow = new HotkeyMessageWindow(OnWin32Hotkey);
    }

    // Registra um atalho global (tenta o modo padrão do Windows e, se falhar, usa o hook alternativo)
    public HotkeyRegistrationMode Register(uint modifiers, uint vk, Action callback)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        int id = _currentId++;
        uint cleanModifiers = modifiers & ~MOD_NOREPEAT;

        // Tenta registrar pelo método padrão do Windows
        if (_messageWindow.Handle != IntPtr.Zero &&
            RegisterHotKey(_messageWindow.Handle, id, cleanModifiers | MOD_NOREPEAT, vk))
        {
            _win32Hotkeys[id] = callback;
            return HotkeyRegistrationMode.Win32HotKey;
        }

        // Se já estiver ocupado por outro app, tenta registrar pelo hook alternativo de teclado
        _hookBindings.Add(new HookBinding(cleanModifiers, vk, callback));
        if (EnsureLowLevelHook())
        {
            return HotkeyRegistrationMode.LowLevelHook;
        }

        return HotkeyRegistrationMode.Failed;
    }

    // Executa a ação vinculada ao ID do atalho pressionado
    private void OnWin32Hotkey(int id)
    {
        // Se existir uma ação cadastrada para esse ID, executa
        if (_win32Hotkeys.TryGetValue(id, out Action? action))
        {
            action.Invoke();
        }
    }

    // Liga o hook alternativo de teclado caso ele ainda não esteja ativo
    private bool EnsureLowLevelHook()
    {
        // Se o hook já está instalado, não cria outro
        if (_hookHandle != IntPtr.Zero)
        {
            return true;
        }

        // Guarda a referência do callback e instala o hook global de teclado no processo atual
        _hookCallback = HookProc;
        using Process currentProcess = Process.GetCurrentProcess();
        using ProcessModule? mainModule = currentProcess.MainModule;
        nint moduleHandle = mainModule != null ? GetModuleHandle(mainModule.ModuleName) : IntPtr.Zero;

        _hookHandle = SetWindowsHookEx(WH_KEYBOARD_LL, _hookCallback, moduleHandle, 0);
        return _hookHandle != IntPtr.Zero;
    }

    // Monitora as teclas pressionadas no hook alternativo e dispara o atalho correspondente
    private nint HookProc(int nCode, nint wParam, nint lParam)
    {
        // Só processa o evento se o código do Windows for válido
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            KBDLLHOOKSTRUCT kb = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);

            // Se a tecla foi solta, remove da lista de teclas seguras
            if (msg == WM_KEYUP || msg == WM_SYSKEYUP)
            {
                _pressedHookKeys.Remove(kb.vkCode);
            }
            // Se a tecla foi pressionada (incluindo com Alt), verifica se bate com algum atalho
            else if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
            {
                // Só dispara na primeira vez que a tecla desce (evita repetir se ficar segurando)
                if (_pressedHookKeys.Add(kb.vkCode))
                {
                    // Verifica quais teclas modificadoras (Alt, Ctrl, Shift) estão pressionadas agora
                    bool altDown = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
                    bool ctrlDown = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
                    bool shiftDown = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;

                    uint currentMods = MOD_NONE;
                    if (altDown) currentMods |= MOD_ALT;
                    if (ctrlDown) currentMods |= MOD_CONTROL;
                    if (shiftDown) currentMods |= MOD_SHIFT;

                    // Percorre todos os atalhos cadastrados no hook procurando correspondência
                    foreach (HookBinding binding in _hookBindings)
                    {
                        // Se a tecla e os modificadores (Alt/Ctrl/Shift) baterem, dispara a ação em paralelo
                        if (binding.Vk == kb.vkCode && binding.Modifiers == currentMods)
                        {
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

    // Desregistra todos os atalhos e libera os recursos do Windows ao sair
    public void Dispose()
    {
        // Evita liberar duas vezes
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        // Percorre cada atalho padrão registrado para remover do Windows
        foreach (int id in _win32Hotkeys.Keys)
        {
            UnregisterHotKey(_messageWindow.Handle, id);
        }
        _win32Hotkeys.Clear();
        _messageWindow.Dispose();

        // Se o hook alternativo foi instalado, desliga ele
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
