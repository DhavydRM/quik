using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using QuickTV.Models;
using QuickTV.Services;
using QuickTV.Views;

namespace QuickTV;

public partial class MainWindow : Window
{
    private HotkeyManager? _hotkeyManager;
    private NotifyIcon? _trayIcon;
    private readonly WindowsOcrService _ocrService = new WindowsOcrService();
    private bool _isCapturing;
    private bool _autoConnectTeamViewer = true;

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
            Text = "QUIK (Alt+Q ou F8)",
            Visible = true
        };

        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("Capturar Área (Alt+Q / F8)", null, (s, e) => TriggerCapture());

        ToolStripMenuItem autoConnectItem = new ToolStripMenuItem("Conectar automaticamente no TeamViewer")
        {
            Checked = _autoConnectTeamViewer,
            CheckOnClick = true
        };
        autoConnectItem.Click += (s, e) =>
        {
            _autoConnectTeamViewer = autoConnectItem.Checked;
        };
        menu.Items.Add(autoConnectItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair", null, (s, e) => ExitApplication());

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (s, e) => TriggerCapture();
        _trayIcon.ShowBalloonTip(2000, "QUIK Iniciado", "Pressione Alt+Q ou F8 para capturar e conectar.", ToolTipIcon.Info);
    }

    private void SetupHotkeys()
    {
        try
        {
            WindowInteropHelper helper = new WindowInteropHelper(this);
            nint handle = helper.Handle;
            if (handle == IntPtr.Zero)
            {
                helper.EnsureHandle();
                handle = helper.Handle;
            }

            _hotkeyManager = new HotkeyManager(handle);
            _hotkeyManager.Register(HotkeyManager.MOD_ALT, 81u, TriggerCapture); // Alt + Q
            _hotkeyManager.Register(0u, 119u, TriggerCapture);                   // F8
        }
        catch (Exception)
        {
        }
    }

    private void TriggerCapture()
    {
        if (_isCapturing)
        {
            return;
        }

        _isCapturing = true;
        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                SnippingWindow snippingWindow = new SnippingWindow();
                snippingWindow.ShowDialog();

                Bitmap? bitmap = snippingWindow.CapturedBitmap;
                if (bitmap != null)
                {
                    string rawText = await _ocrService.RecognizeBitmapAsync(bitmap);
                    RemoteCredentials credentials = CredentialParser.Parse(rawText);
                    string clipboardText = (_autoConnectTeamViewer && !string.IsNullOrEmpty(credentials.Id))
                        ? credentials.Id
                        : credentials.GetClipboardText();

                    if (!string.IsNullOrWhiteSpace(clipboardText))
                    {
                        System.Windows.Clipboard.SetText(clipboardText);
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
                                tipText = "ID: " + credentials.Id + "\nSenha: " + credentials.Password;
                            }
                        }
                        else if (!string.IsNullOrEmpty(credentials.Id))
                        {
                            if (connected)
                            {
                                tipTitle = "TeamViewer: Conectando...";
                                tipText = "ID: " + credentials.Id + "\n(Aguardando conexão...)";
                            }
                            else
                            {
                                tipTitle = "ID Copiado!";
                                tipText = "ID: " + credentials.Id;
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

                    bitmap.Dispose();
                }
            }
            catch (Exception)
            {
            }
            finally
            {
                _isCapturing = false;
            }
        });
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
