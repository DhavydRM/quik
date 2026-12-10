using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Media;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using QuickTV.Models;
using QuickTV.Services;
using QuickTV.Views;

namespace QuickTV;

public partial class MainWindow : Window
{
    private const uint VK_Q = 0x51;
    private const uint VK_F8 = 0x77;

    private HotkeyManager? _hotkeyManager;
    private NotifyIcon? _trayIcon;
    private readonly WindowsOcrService _ocrService = new WindowsOcrService();
    private int _isCapturing;
    private bool _autoConnectTeamViewer = true;
    private string _activeHotkeysSummary = "Alt+Q, F8 ou Ctrl+Shift+Q";

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        SetupHotkeys();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SetupTrayIcon();
    }

    private void SetupTrayIcon()
    {
        Icon? icon = null;
        try
        {
            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app_icon.ico");
            if (File.Exists(iconPath))
            {
                icon = new Icon(iconPath);
            }
            else
            {
                string? exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                }
            }
        }
        catch
        {
            icon = SystemIcons.Application;
        }

        _trayIcon = new NotifyIcon
        {
            Icon = icon ?? SystemIcons.Application,
            Text = "QUIK (Alt+Q / F8 / Ctrl+Shift+Q)",
            Visible = true
        };

        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("Capturar Área (Alt+Q / F8 / Ctrl+Shift+Q)", null, (_, _) => TriggerCapture());

        ToolStripMenuItem autoConnectItem = new ToolStripMenuItem("Conectar automaticamente no TeamViewer")
        {
            Checked = _autoConnectTeamViewer,
            CheckOnClick = true
        };
        autoConnectItem.Click += (_, _) =>
        {
            _autoConnectTeamViewer = autoConnectItem.Checked;
        };
        menu.Items.Add(autoConnectItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => ExitApplication());

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => TriggerCapture();

        string startupMsg = $"Pressione {_activeHotkeysSummary} para capturar e conectar.";
        if (!_ocrService.IsAvailable)
        {
            startupMsg += "\nAviso: nenhum pacote de idioma OCR do Windows foi encontrado.";
        }

        _trayIcon.ShowBalloonTip(2500, "QUIK Iniciado", startupMsg, _ocrService.IsAvailable ? ToolTipIcon.Info : ToolTipIcon.Warning);
    }

    private void SetupHotkeys()
    {
        try
        {
            _hotkeyManager = new HotkeyManager();

            List<string> active = new();
            List<string> failed = new();

            RegisterAndTrack("Alt+Q", HotkeyManager.MOD_ALT, VK_Q, active, failed);
            RegisterAndTrack("F8", HotkeyManager.MOD_NONE, VK_F8, active, failed);
            RegisterAndTrack("Ctrl+Shift+Q", HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_SHIFT, VK_Q, active, failed);

            if (active.Count > 0)
            {
                _activeHotkeysSummary = string.Join(", ", active);
            }
            else
            {
                _activeHotkeysSummary = "o ícone na bandeja";
            }

            if (failed.Count > 0)
            {
                App.WriteLog("quicktv_error.log", $"Atalhos não registrados: {string.Join(", ", failed)}");
            }
        }
        catch (Exception ex)
        {
            App.WriteLog("quicktv_error.log", $"Erro ao configurar atalhos globais: {ex}");
        }
    }

    private void RegisterAndTrack(string label, uint modifiers, uint vk, List<string> active, List<string> failed)
    {
        HotkeyRegistrationMode mode = _hotkeyManager!.Register(modifiers, vk, TriggerCapture);
        if (mode != HotkeyRegistrationMode.Failed)
        {
            active.Add(label);
        }
        else
        {
            failed.Add(label);
        }
    }

    private void TriggerCapture()
    {
        if (Interlocked.CompareExchange(ref _isCapturing, 1, 0) != 0)
        {
            return;
        }

        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (!_ocrService.IsAvailable)
                {
                    _trayIcon?.ShowBalloonTip(3000, "QUIK - OCR indisponível", "Instale um pacote de idioma OCR nas Configurações do Windows.", ToolTipIcon.Warning);
                    return;
                }

                SnippingWindow snippingWindow = new SnippingWindow();
                snippingWindow.ShowDialog();

                using Bitmap? bitmap = snippingWindow.CapturedBitmap;
                if (bitmap != null)
                {
                    string rawText = await _ocrService.RecognizeBitmapAsync(bitmap);
                    RemoteCredentials credentials = CredentialParser.Parse(rawText);
                    string clipboardText = (_autoConnectTeamViewer && !string.IsNullOrEmpty(credentials.Id))
                        ? credentials.Id
                        : credentials.GetClipboardText();

                    if (!string.IsNullOrWhiteSpace(clipboardText))
                    {
                        TrySetClipboardText(clipboardText);
                        SystemSounds.Asterisk.Play();

                        bool connected = false;
                        if (_autoConnectTeamViewer && !string.IsNullOrEmpty(credentials.Id))
                        {
                            connected = TeamViewerService.Connect(credentials.Id, credentials.Password);
                        }

                        string tipTitle;
                        string tipText;
                        if (!string.IsNullOrEmpty(credentials.Id) && !string.IsNullOrEmpty(credentials.Password))
                        {
                            if (connected)
                            {
                                tipTitle = "TeamViewer: Conectando...";
                                tipText = $"ID: {credentials.Id}\nSenha: {credentials.Password}\n(Iniciando sessão remota...)";
                            }
                            else
                            {
                                tipTitle = "Copiado para o Clipboard!";
                                tipText = $"ID: {credentials.Id}\nSenha: {credentials.Password}";
                            }
                        }
                        else if (!string.IsNullOrEmpty(credentials.Id))
                        {
                            if (connected)
                            {
                                tipTitle = "TeamViewer: Conectando...";
                                tipText = $"ID: {credentials.Id}\n(Aguardando conexão...)";
                            }
                            else
                            {
                                tipTitle = "ID Copiado!";
                                tipText = $"ID: {credentials.Id}";
                            }
                        }
                        else
                        {
                            tipTitle = "Texto Copiado!";
                            tipText = clipboardText.Length > 80
                                ? clipboardText.Substring(0, 80) + "..."
                                : clipboardText;
                        }

                        _trayIcon?.ShowBalloonTip(2500, tipTitle, tipText, ToolTipIcon.Info);
                    }
                    else
                    {
                        _trayIcon?.ShowBalloonTip(2000, "QUIK", "Nenhum texto detectado.", ToolTipIcon.Warning);
                    }
                }
            }
            catch (Exception ex)
            {
                App.WriteLog("quicktv_error.log", $"Erro durante captura/OCR: {ex}");
                _trayIcon?.ShowBalloonTip(2500, "QUIK - Erro", "Falha ao processar a captura. Veja o log em %LocalAppData%\\QUIK.", ToolTipIcon.Error);
            }
            finally
            {
                Interlocked.Exchange(ref _isCapturing, 0);
            }
        });
    }

    private static void TrySetClipboardText(string text)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                System.Windows.Clipboard.SetDataObject(text, true);
                return;
            }
            catch
            {
                Thread.Sleep(25);
            }
        }
    }

    private void ExitApplication()
    {
        _trayIcon?.Dispose();
        _hotkeyManager?.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    protected override void OnClosed(EventArgs e)
    {
        _trayIcon?.Dispose();
        _hotkeyManager?.Dispose();
        base.OnClosed(e);
    }
}
