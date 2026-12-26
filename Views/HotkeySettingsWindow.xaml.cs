using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using QuickTV.Models;
using QuickTV.Services;

namespace QuickTV.Views;

// Janela de configuração onde o usuário clica no campo e pressiona o novo atalho desejado
public partial class HotkeySettingsWindow : Window
{
    private static readonly SolidColorBrush DefaultBorderBrush = new(Color.FromRgb(0x3D, 0x40, 0x4C));
    private static readonly SolidColorBrush TeamViewerActiveBrush = new(Color.FromRgb(0x0E, 0x8E, 0xE9));
    private static readonly SolidColorBrush AnyDeskActiveBrush = new(Color.FromRgb(0xEF, 0x44, 0x3B));
    private static readonly SolidColorBrush LCDeskActiveBrush = new(Color.FromRgb(0xF5, 0x9E, 0x0B));
    private static readonly SolidColorBrush TextCopyActiveBrush = new(Color.FromRgb(0x10, 0xB9, 0x81));

    private RemoteAppTarget? _editingTarget;

    // Atalho final escolhido para o TeamViewer
    public HotkeyBinding SelectedTeamViewer { get; private set; }

    // Atalho final escolhido para o AnyDesk
    public HotkeyBinding SelectedAnyDesk { get; private set; }

    // Atalho final escolhido para o LC Desk
    public HotkeyBinding SelectedLCDesk { get; private set; }

    // Atalho final escolhido para copiar texto da tela via OCR
    public HotkeyBinding SelectedTextCopy { get; private set; }

    // Abre a janela preenchida com os atalhos atuais do QUIK
    public HotkeySettingsWindow(HotkeyConfig currentConfig)
    {
        InitializeComponent();

        SelectedTeamViewer = currentConfig.TeamViewer.Clone();
        SelectedAnyDesk = currentConfig.AnyDesk.Clone();
        SelectedLCDesk = currentConfig.LCDesk.Clone();
        SelectedTextCopy = currentConfig.TextCopy.Clone();
        RefreshDisplay();
    }

    // Ativa o modo de captura de tecla no campo do TeamViewer
    private void OnTeamViewerBoxClick(object sender, MouseButtonEventArgs e)
    {
        StartEditing(RemoteAppTarget.TeamViewer);
    }

    // Ativa o modo de captura de tecla no campo do AnyDesk
    private void OnAnyDeskBoxClick(object sender, MouseButtonEventArgs e)
    {
        StartEditing(RemoteAppTarget.AnyDesk);
    }

    // Ativa o modo de captura de tecla no campo do LC Desk
    private void OnLCDeskBoxClick(object sender, MouseButtonEventArgs e)
    {
        StartEditing(RemoteAppTarget.LCDesk);
    }

    // Ativa o modo de captura de tecla no campo de cópia rápida de texto
    private void OnTextCopyBoxClick(object sender, MouseButtonEventArgs e)
    {
        StartEditing(RemoteAppTarget.TextCopy);
    }

    // Marca qual modo está aguardando o usuário pressionar o novo atalho
    private void StartEditing(RemoteAppTarget target)
    {
        _editingTarget = target;
        HideValidationError();
        RefreshDisplay();
    }

    // Captura a combinação de teclas pressionada quando um dos campos está em edição
    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Se nenhum campo está sendo editado, ESC fecha a janela
        if (_editingTarget == null)
        {
            // Fecha a janela de configurações ao apertar ESC fora do modo de edição
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                DialogResult = false;
                Close();
            }
            return;
        }

        e.Handled = true;

        // No WPF, combinações com Alt chegam em SystemKey em vez de Key
        Key actualKey = e.Key == Key.System ? e.SystemKey : e.Key;

        // Se apertou ESC durante a edição, cancela a edição do campo sem alterar o valor atual
        if (actualKey == Key.Escape)
        {
            _editingTarget = null;
            RefreshDisplay();
            return;
        }

        // Ignora enquanto o usuário estiver segurando apenas Ctrl, Alt, Shift ou Win sem a tecla principal
        if (IsModifierOnlyKey(actualKey))
        {
            return;
        }

        // Converte os modificadores ativos (Ctrl, Alt, Shift) e a tecla para o formato Win32
        uint modifiers = HotkeyManager.MOD_NONE;
        ModifierKeys activeMods = Keyboard.Modifiers;
        if ((activeMods & ModifierKeys.Control) != 0) modifiers |= HotkeyManager.MOD_CONTROL;
        if ((activeMods & ModifierKeys.Alt) != 0) modifiers |= HotkeyManager.MOD_ALT;
        if ((activeMods & ModifierKeys.Shift) != 0) modifiers |= HotkeyManager.MOD_SHIFT;

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(actualKey);
        HotkeyBinding candidate = new HotkeyBinding(modifiers, vk);

        // Valida se o atalho capturado atende às regras (modificador obrigatório fora de F1–F12)
        if (!HotkeyConfigController.TryValidateBinding(candidate, out string error))
        {
            ShowValidationError(error);
            return;
        }

        // Impede que o usuário defina o mesmo atalho já usado em qualquer um dos outros modos
        if (ConflictsWithOtherTarget(_editingTarget.Value, candidate))
        {
            ShowValidationError("Esse atalho já está em uso por outra função. Escolha uma combinação diferente.");
            return;
        }

        // Aplica o novo atalho no campo que estava sendo editado
        if (_editingTarget == RemoteAppTarget.TeamViewer)
        {
            SelectedTeamViewer = candidate;
        }
        else if (_editingTarget == RemoteAppTarget.AnyDesk)
        {
            SelectedAnyDesk = candidate;
        }
        else if (_editingTarget == RemoteAppTarget.LCDesk)
        {
            SelectedLCDesk = candidate;
        }
        else
        {
            SelectedTextCopy = candidate;
        }

        _editingTarget = null;
        HideValidationError();
        RefreshDisplay();
    }

    // Verifica se o atalho candidato já está sendo usado por algum dos outros modos
    private bool ConflictsWithOtherTarget(RemoteAppTarget editingTarget, HotkeyBinding candidate)
    {
        // Compara contra os três modos que não estão sendo editados agora
        if (editingTarget != RemoteAppTarget.TeamViewer && candidate.Matches(SelectedTeamViewer))
        {
            return true;
        }
        if (editingTarget != RemoteAppTarget.AnyDesk && candidate.Matches(SelectedAnyDesk))
        {
            return true;
        }
        if (editingTarget != RemoteAppTarget.LCDesk && candidate.Matches(SelectedLCDesk))
        {
            return true;
        }
        if (editingTarget != RemoteAppTarget.TextCopy && candidate.Matches(SelectedTextCopy))
        {
            return true;
        }
        return false;
    }

    // Verifica se a tecla pressionada é apenas um modificador (Ctrl, Alt, Shift ou Windows)
    private static bool IsModifierOnlyKey(Key key)
    {
        return key == Key.LeftCtrl || key == Key.RightCtrl ||
               key == Key.LeftAlt || key == Key.RightAlt ||
               key == Key.LeftShift || key == Key.RightShift ||
               key == Key.LWin || key == Key.RWin;
    }

    // Restaura os atalhos padrão (Ctrl+Shift+Q, Ctrl+Shift+A, Ctrl+Shift+Z e Ctrl+Shift+C)
    private void OnRestoreDefaultClick(object sender, RoutedEventArgs e)
    {
        _editingTarget = null;
        SelectedTeamViewer = HotkeyConfig.CreateDefaultTeamViewer();
        SelectedAnyDesk = HotkeyConfig.CreateDefaultAnyDesk();
        SelectedLCDesk = HotkeyConfig.CreateDefaultLCDesk();
        SelectedTextCopy = HotkeyConfig.CreateDefaultTextCopy();
        HideValidationError();
        RefreshDisplay();
    }

    // Valida a configuração completa e confirma o salvamento
    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        // Valida novamente antes de salvar para garantir consistência entre os 4 atalhos
        if (!HotkeyConfigController.TryValidateConfig(SelectedTeamViewer, SelectedAnyDesk, SelectedLCDesk, SelectedTextCopy, out string error))
        {
            ShowValidationError(error);
            return;
        }

        DialogResult = true;
        Close();
    }

    // Fecha a janela descartando qualquer alteração não salva
    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    // Atualiza o texto e o destaque visual das caixas de atalho
    private void RefreshDisplay()
    {
        bool editingTv = _editingTarget == RemoteAppTarget.TeamViewer;
        bool editingAd = _editingTarget == RemoteAppTarget.AnyDesk;
        bool editingLc = _editingTarget == RemoteAppTarget.LCDesk;
        bool editingTxt = _editingTarget == RemoteAppTarget.TextCopy;

        TeamViewerKeyText.Text = editingTv ? "Pressione o novo atalho..." : SelectedTeamViewer.ToDisplayString();
        AnyDeskKeyText.Text = editingAd ? "Pressione o novo atalho..." : SelectedAnyDesk.ToDisplayString();
        LCDeskKeyText.Text = editingLc ? "Pressione o novo atalho..." : SelectedLCDesk.ToDisplayString();
        TextCopyKeyText.Text = editingTxt ? "Pressione o novo atalho..." : SelectedTextCopy.ToDisplayString();

        TeamViewerBox.BorderBrush = editingTv ? TeamViewerActiveBrush : DefaultBorderBrush;
        AnyDeskBox.BorderBrush = editingAd ? AnyDeskActiveBrush : DefaultBorderBrush;
        LCDeskBox.BorderBrush = editingLc ? LCDeskActiveBrush : DefaultBorderBrush;
        TextCopyBox.BorderBrush = editingTxt ? TextCopyActiveBrush : DefaultBorderBrush;
    }

    // Exibe uma mensagem de erro de validação abaixo dos campos
    private void ShowValidationError(string message)
    {
        ValidationMessageText.Text = message;
        ValidationMessageText.Visibility = Visibility.Visible;
    }

    // Esconde a mensagem de erro de validação
    private void HideValidationError()
    {
        ValidationMessageText.Text = string.Empty;
        ValidationMessageText.Visibility = Visibility.Collapsed;
    }
}
