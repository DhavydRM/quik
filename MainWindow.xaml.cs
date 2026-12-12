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

// Janela oculta que mantém o ícone na bandeja, os atalhos e o fluxo de captura/conexão
public partial class MainWindow : Window
{
    private const uint VK_A = 0x41;
    private const uint VK_Q = 0x51;
    private const uint VK_F8 = 0x77;
    private const uint VK_F9 = 0x78;

    private HotkeyManager? _hotkeyManager;
    private NotifyIcon? _trayIcon;
    private readonly WindowsOcrService _ocrService = new WindowsOcrService();
    private int _isCapturing;
    private bool _autoConnect = true;

    // Prepara a janela e liga os eventos de inicialização
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    // Chamado quando a janela fica pronta para registrar os atalhos
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        SetupHotkeys();
    }

    // Chamado ao carregar a janela para criar o ícone na bandeja
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SetupTrayIcon();
    }

    // Cria o ícone na bandeja do Windows, o menu de opções e o aviso de inicialização
    private void SetupTrayIcon()
    {
        Icon? icon = null;
        try
        {
            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app_icon.ico");

            // Se o arquivo de ícone existe na pasta do app, carrega ele
            if (File.Exists(iconPath))
            {
                icon = new Icon(iconPath);
            }
            else
            {
                // Caso contrário, tenta extrair o ícone do próprio executável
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

        // Cria o ícone que fica visível ao lado do relógio do Windows
        _trayIcon = new NotifyIcon
        {
            Icon = icon ?? SystemIcons.Application,
            Text = "QUIK (TV: Alt+Q/F8 | AnyDesk: Alt+A/F9)",
            Visible = true
        };

        // Monta o menu do botão direito no ícone da bandeja
        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("Capturar → TeamViewer (Alt+Q / F8)", null, (_, _) => TriggerCapture(RemoteAppTarget.TeamViewer));
        menu.Items.Add("Capturar → AnyDesk (Alt+A / F9)", null, (_, _) => TriggerCapture(RemoteAppTarget.AnyDesk));
        menu.Items.Add(new ToolStripSeparator());

        // Opção de ligar/desligar a conexão automática após a captura
        ToolStripMenuItem autoConnectItem = new ToolStripMenuItem("Conectar automaticamente")
        {
            Checked = _autoConnect,
            CheckOnClick = true
        };
        autoConnectItem.Click += (_, _) =>
        {
            _autoConnect = autoConnectItem.Checked;
        };
        menu.Items.Add(autoConnectItem);

        // Adiciona a opção de sair no final do menu
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => ExitApplication());

        // Vincula o menu e faz o duplo clique no ícone iniciar uma captura do TeamViewer
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => TriggerCapture(RemoteAppTarget.TeamViewer);

        // Monta e exibe a notificação inicial avisando que o QUIK está pronto
        string startupMsg = "TeamViewer: Alt+Q ou F8\nAnyDesk: Alt+A ou F9";

        // Se não há pacote de OCR disponível, adiciona aviso na notificação
        if (!_ocrService.IsAvailable)
        {
            startupMsg += "\nAviso: nenhum pacote de idioma OCR do Windows foi encontrado.";
        }

        _trayIcon.ShowBalloonTip(3000, "QUIK Iniciado", startupMsg, _ocrService.IsAvailable ? ToolTipIcon.Info : ToolTipIcon.Warning);
    }

    // Registra os atalhos globais do TeamViewer e do AnyDesk
    private void SetupHotkeys()
    {
        try
        {
            _hotkeyManager = new HotkeyManager();

            List<string> failed = new();

            // Atalhos do TeamViewer (seleção azul)
            RegisterAndTrack("Alt+Q", HotkeyManager.MOD_ALT, VK_Q, RemoteAppTarget.TeamViewer, failed);
            RegisterAndTrack("F8", HotkeyManager.MOD_NONE, VK_F8, RemoteAppTarget.TeamViewer, failed);
            RegisterAndTrack("Ctrl+Shift+Q", HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_SHIFT, VK_Q, RemoteAppTarget.TeamViewer, failed);

            // Atalhos do AnyDesk (seleção vermelha)
            RegisterAndTrack("Alt+A", HotkeyManager.MOD_ALT, VK_A, RemoteAppTarget.AnyDesk, failed);
            RegisterAndTrack("F9", HotkeyManager.MOD_NONE, VK_F9, RemoteAppTarget.AnyDesk, failed);
            RegisterAndTrack("Ctrl+Shift+A", HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_SHIFT, VK_A, RemoteAppTarget.AnyDesk, failed);

            // Se algum atalho falhou, salva no log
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

    // Registra um atalho e anota na lista de falhas se não conseguir ativar
    private void RegisterAndTrack(string label, uint modifiers, uint vk, RemoteAppTarget target, List<string> failed)
    {
        HotkeyRegistrationMode mode = _hotkeyManager!.Register(modifiers, vk, () => TriggerCapture(target));

        // Se falhou o registro do atalho, guarda o nome dele para log
        if (mode == HotkeyRegistrationMode.Failed)
        {
            failed.Add(label);
        }
    }

    // Abre a tela de recorte, lê o texto da imagem e envia para o fluxo do app escolhido
    private void TriggerCapture(RemoteAppTarget target)
    {
        // Validação para não abrir duas capturas ao mesmo tempo
        if (Interlocked.CompareExchange(ref _isCapturing, 1, 0) != 0)
        {
            return;
        }

        // Executa o fluxo na thread da interface para poder abrir a janela de captura
        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                // Valida se o OCR do Windows está disponível antes de capturar
                if (!_ocrService.IsAvailable)
                {
                    _trayIcon?.ShowBalloonTip(3000, "QUIK - OCR indisponível", "Instale um pacote de idioma OCR nas Configurações do Windows.", ToolTipIcon.Warning);
                    return;
                }

                // Abre a tela de recorte e aguarda o usuário selecionar a área ou cancelar
                SnippingWindow snippingWindow = new SnippingWindow(target);
                snippingWindow.ShowDialog();

                using Bitmap? bitmap = snippingWindow.CapturedBitmap;

                // Só processa o OCR se o usuário realmente recortou uma área (não cancelou)
                if (bitmap != null)
                {
                    // Lê o texto da imagem e extrai ID/senha
                    string rawText = await _ocrService.RecognizeBitmapAsync(bitmap);
                    RemoteCredentials credentials = CredentialParser.Parse(rawText);

                    // Escolhe o fluxo de conexão conforme o atalho acionado
                    if (target == RemoteAppTarget.AnyDesk)
                    {
                        HandleAnyDeskResult(credentials);
                    }
                    else
                    {
                        HandleTeamViewerResult(credentials);
                    }
                }
            }
            catch (Exception ex)
            {
                // Registra qualquer erro inesperado no log e avisa na bandeja
                App.WriteLog("quicktv_error.log", $"Erro durante captura/OCR ({target}): {ex}");
                _trayIcon?.ShowBalloonTip(2500, "QUIK - Erro", "Falha ao processar a captura. Veja o log em %LocalAppData%\\QUIK.", ToolTipIcon.Error);
            }
            finally
            {
                // Libera a trava para permitir uma nova captura
                Interlocked.Exchange(ref _isCapturing, 0);
            }
        });
    }

    // Copia o ID/texto encontrado e tenta abrir o AnyDesk automaticamente
    private void HandleAnyDeskResult(RemoteCredentials credentials)
    {
        string clipboardText = !string.IsNullOrEmpty(credentials.Id)
            ? credentials.Id
            : credentials.RawText.Trim();

        // Se nada foi lido na imagem, avisa o usuário e encerra
        if (string.IsNullOrWhiteSpace(clipboardText))
        {
            _trayIcon?.ShowBalloonTip(2000, "QUIK (AnyDesk)", "Nenhum texto detectado.", ToolTipIcon.Warning);
            return;
        }

        TrySetClipboardText(clipboardText);
        SystemSounds.Asterisk.Play();

        // Se encontrou um ID válido, tenta conectar no AnyDesk
        if (!string.IsNullOrEmpty(credentials.Id))
        {
            bool connected = _autoConnect && AnyDeskService.Connect(credentials.Id);

            // Mostra a notificação correspondente: conectando, AnyDesk ausente ou só copiado
            if (connected)
            {
                _trayIcon?.ShowBalloonTip(2500, "AnyDesk: Conectando...", $"ID: {credentials.Id}\n(Iniciando sessão remota...)", ToolTipIcon.Info);
            }
            else if (_autoConnect)
            {
                _trayIcon?.ShowBalloonTip(2500, "ID Copiado! (AnyDesk não encontrado)", $"ID: {credentials.Id}\nAbra o AnyDesk ou instale-o para conectar automaticamente.", ToolTipIcon.Warning);
            }
            else
            {
                _trayIcon?.ShowBalloonTip(2500, "ID Copiado! (AnyDesk)", $"ID: {credentials.Id}", ToolTipIcon.Info);
            }
        }
        else
        {
            // Se não achou ID, avisa que o texto genérico foi copiado
            string preview = clipboardText.Length > 80 ? clipboardText.Substring(0, 80) + "..." : clipboardText;
            _trayIcon?.ShowBalloonTip(2500, "Texto Copiado! (AnyDesk)", preview, ToolTipIcon.Info);
        }
    }

    // Copia as credenciais encontradas e tenta abrir o TeamViewer automaticamente
    private void HandleTeamViewerResult(RemoteCredentials credentials)
    {
        string clipboardText = (_autoConnect && !string.IsNullOrEmpty(credentials.Id))
            ? credentials.Id
            : credentials.GetClipboardText();

        // Se nada foi lido na imagem, avisa o usuário e encerra
        if (string.IsNullOrWhiteSpace(clipboardText))
        {
            _trayIcon?.ShowBalloonTip(2000, "QUIK (TeamViewer)", "Nenhum texto detectado.", ToolTipIcon.Warning);
            return;
        }

        TrySetClipboardText(clipboardText);
        SystemSounds.Asterisk.Play();

        bool connected = false;

        // Se a conexão automática está ativa e há ID, inicia o TeamViewer
        if (_autoConnect && !string.IsNullOrEmpty(credentials.Id))
        {
            connected = TeamViewerService.Connect(credentials.Id, credentials.Password);
        }

        string tipTitle;
        string tipText;

        // Monta a mensagem da notificação conforme o que foi encontrado (ID+Senha, só ID ou texto)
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

    // Tenta copiar o texto para o clipboard até 5 vezes caso esteja ocupado por outro app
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

    // Limpa os recursos e fecha o QUIK
    private void ExitApplication()
    {
        _trayIcon?.Dispose();
        _hotkeyManager?.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    // Garante a limpeza do ícone e dos atalhos ao fechar a janela
    protected override void OnClosed(EventArgs e)
    {
        _trayIcon?.Dispose();
        _hotkeyManager?.Dispose();
        base.OnClosed(e);
    }
}
