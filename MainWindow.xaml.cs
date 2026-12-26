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
    private HotkeyConfigController? _hotkeyController;
    private NotifyIcon? _trayIcon;
    private ToolStripMenuItem? _teamViewerMenuItem;
    private ToolStripMenuItem? _anyDeskMenuItem;
    private ToolStripMenuItem? _lcDeskMenuItem;
    private ToolStripMenuItem? _textCopyMenuItem;
    private readonly WindowsOcrService _ocrService = new WindowsOcrService();
    private int _isCapturing;
    private bool _isSettingsOpen;
    private bool _autoConnect = true;

    // Prepara a janela e liga os eventos de inicialização
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    // Chamado quando a janela fica pronta para carregar e registrar os atalhos configurados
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
            Text = _hotkeyController?.BuildTrayTooltip() ?? "QUIK",
            Visible = true
        };

        // Monta o menu do botão direito no ícone da bandeja
        ContextMenuStrip menu = new ContextMenuStrip();
        _teamViewerMenuItem = new ToolStripMenuItem(string.Empty, null, (_, _) => TriggerCapture(RemoteAppTarget.TeamViewer));
        _anyDeskMenuItem = new ToolStripMenuItem(string.Empty, null, (_, _) => TriggerCapture(RemoteAppTarget.AnyDesk));
        _lcDeskMenuItem = new ToolStripMenuItem(string.Empty, null, (_, _) => TriggerCapture(RemoteAppTarget.LCDesk));
        _textCopyMenuItem = new ToolStripMenuItem(string.Empty, null, (_, _) => TriggerCapture(RemoteAppTarget.TextCopy));
        menu.Items.Add(_teamViewerMenuItem);
        menu.Items.Add(_anyDeskMenuItem);
        menu.Items.Add(_lcDeskMenuItem);
        menu.Items.Add(_textCopyMenuItem);
        menu.Items.Add(new ToolStripSeparator());

        // Opção para abrir a tela de personalização das teclas de atalho
        menu.Items.Add("Configurar atalhos...", null, (_, _) => OpenHotkeySettings());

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

        // Atualiza os textos do menu com os atalhos atualmente salvos
        RefreshTrayLabels();

        // Vincula o menu e faz o duplo clique no ícone iniciar uma captura do TeamViewer
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => TriggerCapture(RemoteAppTarget.TeamViewer);

        // Monta e exibe a notificação inicial mostrando os atalhos ativos
        HotkeyConfig config = _hotkeyController?.CurrentConfig ?? HotkeyConfig.CreateDefault();
        string startupMsg = $"TeamViewer: {config.TeamViewer.ToDisplayString()}\nAnyDesk: {config.AnyDesk.ToDisplayString()}\nLC Desk: {config.LCDesk.ToDisplayString()}\nCopiar Texto: {config.TextCopy.ToDisplayString()}";

        // Se não há pacote de OCR disponível, adiciona aviso na notificação
        if (!_ocrService.IsAvailable)
        {
            startupMsg += "\nAviso: nenhum pacote de idioma OCR do Windows foi encontrado.";
        }

        _trayIcon.ShowBalloonTip(3000, "QUIK Iniciado", startupMsg, _ocrService.IsAvailable ? ToolTipIcon.Info : ToolTipIcon.Warning);
    }

    // Atualiza os textos do menu da bandeja e o tooltip conforme os atalhos ativos
    private void RefreshTrayLabels()
    {
        HotkeyConfig config = _hotkeyController?.CurrentConfig ?? HotkeyConfig.CreateDefault();

        // Atualiza o rótulo do item do TeamViewer no menu
        if (_teamViewerMenuItem != null)
        {
            _teamViewerMenuItem.Text = $"Capturar → TeamViewer ({config.TeamViewer.ToDisplayString()})";
        }

        // Atualiza o rótulo do item do AnyDesk no menu
        if (_anyDeskMenuItem != null)
        {
            _anyDeskMenuItem.Text = $"Capturar → AnyDesk ({config.AnyDesk.ToDisplayString()})";
        }

        // Atualiza o rótulo do item do LC Desk no menu
        if (_lcDeskMenuItem != null)
        {
            _lcDeskMenuItem.Text = $"Capturar → LC Desk ({config.LCDesk.ToDisplayString()})";
        }

        // Atualiza o rótulo do item de cópia rápida de texto no menu
        if (_textCopyMenuItem != null)
        {
            _textCopyMenuItem.Text = $"Capturar → Copiar Texto ({config.TextCopy.ToDisplayString()})";
        }

        // Atualiza o tooltip exibido ao passar o mouse sobre o ícone na bandeja
        if (_trayIcon != null && _hotkeyController != null)
        {
            _trayIcon.Text = _hotkeyController.BuildTrayTooltip();
        }
    }

    // Inicializa o controlador de atalhos e registra a configuração atual no Windows
    private void SetupHotkeys()
    {
        try
        {
            _hotkeyController = new HotkeyConfigController(TriggerCapture);
            _hotkeyController.RegisterCurrentHotkeys();
        }
        catch (Exception ex)
        {
            App.WriteLog("quicktv_error.log", $"Erro ao configurar atalhos globais: {ex}");
        }
    }

    // Abre a janela para o usuário escolher os novos atalhos e aplica as alterações em tempo real
    private void OpenHotkeySettings()
    {
        // Evita abrir duas janelas de configuração ao mesmo tempo ou durante uma captura ativa
        if (_isSettingsOpen || _hotkeyController == null || Interlocked.CompareExchange(ref _isCapturing, 0, 0) != 0)
        {
            return;
        }

        _isSettingsOpen = true;
        bool appliedNewConfig = false;

        try
        {
            // Suspende os atalhos globais enquanto a janela estiver aberta para não disparar captura ao digitar
            _hotkeyController.SuspendHotkeys();

            HotkeySettingsWindow dialog = new HotkeySettingsWindow(_hotkeyController.CurrentConfig);
            bool? saved = dialog.ShowDialog();

            // Se o usuário clicou em Salvar, valida, persiste e registra os novos atalhos
            if (saved == true)
            {
                if (_hotkeyController.TryApplyNewConfig(
                        dialog.SelectedTeamViewer,
                        dialog.SelectedAnyDesk,
                        dialog.SelectedLCDesk,
                        dialog.SelectedTextCopy,
                        out string error,
                        out List<string> failed))
                {
                    appliedNewConfig = true;
                    RefreshTrayLabels();

                    // Avisa na bandeja se salvou tudo certo ou se algum atalho falhou no registro do Windows
                    if (failed.Count == 0)
                    {
                        HotkeyConfig cfg = _hotkeyController.CurrentConfig;
                        _trayIcon?.ShowBalloonTip(
                            2500,
                            "Atalhos atualizados!",
                            $"TeamViewer: {cfg.TeamViewer.ToDisplayString()}\nAnyDesk: {cfg.AnyDesk.ToDisplayString()}\nLC Desk: {cfg.LCDesk.ToDisplayString()}\nCopiar Texto: {cfg.TextCopy.ToDisplayString()}",
                            ToolTipIcon.Info);
                    }
                    else
                    {
                        _trayIcon?.ShowBalloonTip(
                            3000,
                            "Atalhos salvos com aviso",
                            $"Não foi possível registrar: {string.Join(", ", failed)}",
                            ToolTipIcon.Warning);
                    }
                }
                else
                {
                    _trayIcon?.ShowBalloonTip(2500, "QUIK - Atalho inválido", error, ToolTipIcon.Warning);
                }
            }
        }
        catch (Exception ex)
        {
            App.WriteLog("quicktv_error.log", $"Erro ao abrir configuração de atalhos: {ex}");
        }
        finally
        {
            // Se o usuário cancelou ou ocorreu erro, reativa os atalhos anteriores imediatamente
            if (!appliedNewConfig)
            {
                _hotkeyController.RegisterCurrentHotkeys();
            }

            _isSettingsOpen = false;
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
                    // Se o modo for cópia direta de texto, faz OCR puro sem nenhum parse e joga no Ctrl+V
                    if (target == RemoteAppTarget.TextCopy)
                    {
                        string rawText = await _ocrService.RecognizeRawTextAsync(bitmap);
                        HandleTextCopyResult(rawText);
                    }
                    else
                    {
                        // Lê o texto da imagem e extrai ID/senha para TeamViewer, AnyDesk ou LC Desk
                        string rawText = await _ocrService.RecognizeBitmapAsync(bitmap);
                        RemoteCredentials credentials = CredentialParser.Parse(rawText);

                        // Escolhe o fluxo de conexão conforme o atalho acionado
                        if (target == RemoteAppTarget.AnyDesk)
                        {
                            HandleAnyDeskResult(credentials);
                        }
                        else if (target == RemoteAppTarget.LCDesk)
                        {
                            HandleLCDeskResult(credentials);
                        }
                        else
                        {
                            HandleTeamViewerResult(credentials);
                        }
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

    // Copia todo o texto reconhecido pelo OCR diretamente para o Ctrl+V sem nenhum tipo de parse
    private void HandleTextCopyResult(string rawText)
    {
        // Se nenhum texto foi encontrado na área recortada, avisa o usuário
        if (string.IsNullOrWhiteSpace(rawText))
        {
            _trayIcon?.ShowBalloonTip(2000, "QUIK (Copiar Texto)", "Nenhum texto detectado.", ToolTipIcon.Warning);
            return;
        }

        // Copia o texto completo exatamente como foi lido pelo OCR e toca o alerta sonoro
        TrySetClipboardText(rawText);
        SystemSounds.Asterisk.Play();

        string preview = rawText.Length > 100 ? rawText.Substring(0, 100) + "..." : rawText;
        _trayIcon?.ShowBalloonTip(2500, "Texto copiado para o Ctrl+V!", preview, ToolTipIcon.Info);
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

    // Copia as credenciais encontradas e tenta abrir o LC Desk (RustDesk) automaticamente
    private void HandleLCDeskResult(RemoteCredentials credentials)
    {
        string clipboardText = (_autoConnect && !string.IsNullOrEmpty(credentials.Id))
            ? credentials.Id
            : credentials.GetClipboardText();

        // Se nada foi lido na imagem, avisa o usuário e encerra
        if (string.IsNullOrWhiteSpace(clipboardText))
        {
            _trayIcon?.ShowBalloonTip(2000, "QUIK (LC Desk)", "Nenhum texto detectado.", ToolTipIcon.Warning);
            return;
        }

        TrySetClipboardText(clipboardText);
        SystemSounds.Asterisk.Play();

        bool connected = false;

        // Se a conexão automática está ativa e há ID, inicia o LC Desk
        if (_autoConnect && !string.IsNullOrEmpty(credentials.Id))
        {
            connected = LCDeskService.Connect(credentials.Id, credentials.Password);
        }

        string tipTitle;
        string tipText;

        // Monta a notificação conforme o resultado (ID+Senha, só ID, ausente ou texto)
        if (!string.IsNullOrEmpty(credentials.Id) && !string.IsNullOrEmpty(credentials.Password))
        {
            if (connected)
            {
                tipTitle = "LC Desk: Conectando...";
                tipText = $"ID: {credentials.Id}\nSenha: {credentials.Password}\n(Iniciando sessão remota...)";
            }
            else if (_autoConnect)
            {
                tipTitle = "Copiado! (LC Desk não encontrado)";
                tipText = $"ID: {credentials.Id}\nSenha: {credentials.Password}";
            }
            else
            {
                tipTitle = "Copiado para o Clipboard! (LC Desk)";
                tipText = $"ID: {credentials.Id}\nSenha: {credentials.Password}";
            }
        }
        else if (!string.IsNullOrEmpty(credentials.Id))
        {
            if (connected)
            {
                tipTitle = "LC Desk: Conectando...";
                tipText = $"ID: {credentials.Id}\n(Aguardando conexão...)";
            }
            else if (_autoConnect)
            {
                tipTitle = "ID Copiado! (LC Desk não encontrado)";
                tipText = $"ID: {credentials.Id}";
            }
            else
            {
                tipTitle = "ID Copiado! (LC Desk)";
                tipText = $"ID: {credentials.Id}";
            }
        }
        else
        {
            tipTitle = "Texto Copiado! (LC Desk)";
            tipText = clipboardText.Length > 80
                ? clipboardText.Substring(0, 80) + "..."
                : clipboardText;
        }

        _trayIcon?.ShowBalloonTip(2500, tipTitle, tipText, connected || !_autoConnect || string.IsNullOrEmpty(credentials.Id) ? ToolTipIcon.Info : ToolTipIcon.Warning);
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
        _hotkeyController?.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    // Garante a limpeza do ícone e dos atalhos ao fechar a janela
    protected override void OnClosed(EventArgs e)
    {
        _trayIcon?.Dispose();
        _hotkeyController?.Dispose();
        base.OnClosed(e);
    }
}
