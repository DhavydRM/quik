using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using QuickTV.Models;

namespace QuickTV.Services;

// Controla toda a feature de atalhos personalizáveis: padrão, validação, persistência em JSON e registro no Windows
public sealed class HotkeyConfigController : IDisposable
{
    private const uint VK_F1 = 0x70;
    private const uint VK_F12 = 0x7B;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    // Teclas reservadas ou modificadoras que não podem ser usadas como tecla principal do atalho
    private static readonly HashSet<uint> BlockedKeys = new()
    {
        0x00, // Nenhuma
        0x08, // Backspace
        0x09, // Tab
        0x0D, // Enter
        0x10, 0xA0, 0xA1, // Shift
        0x11, 0xA2, 0xA3, // Ctrl
        0x12, 0xA4, 0xA5, // Alt
        0x14, // CapsLock
        0x1B, // Escape
        0x20, // Espaço
        0x5B, 0x5C, // Teclas Windows
        0x90, 0x91 // NumLock / ScrollLock
    };

    private readonly Action<RemoteAppTarget> _onTriggerCapture;
    private HotkeyManager? _hotkeyManager;
    private bool _disposed;

    // Caminho do arquivo JSON onde os atalhos escolhidos pelo usuário ficam salvos
    public static string ConfigFilePath => Path.Combine(App.LogDirectory, "hotkeys.json");

    // Configuração de atalhos atualmente ativa
    public HotkeyConfig CurrentConfig { get; private set; }

    // Inicializa o controlador carregando a configuração salva (ou os padrões Ctrl+Shift+Q / A / Z / C)
    public HotkeyConfigController(Action<RemoteAppTarget> onTriggerCapture)
    {
        _onTriggerCapture = onTriggerCapture ?? throw new ArgumentNullException(nameof(onTriggerCapture));
        CurrentConfig = LoadConfig();
    }

    // Carrega os atalhos salvos em %LocalAppData%\QUIK\hotkeys.json; se inválido ou ausente, usa o padrão
    public HotkeyConfig LoadConfig()
    {
        try
        {
            // Se o arquivo de configuração ainda não existe, usa o padrão
            if (!File.Exists(ConfigFilePath))
            {
                return HotkeyConfig.CreateDefault();
            }

            // Lê o JSON do disco e tenta desserializar para HotkeyConfig
            string json = File.ReadAllText(ConfigFilePath);
            HotkeyConfig? loaded = JsonSerializer.Deserialize<HotkeyConfig>(json);

            // Se o JSON existir, preenche LCDesk e TextCopy com os padrões caso seja um arquivo antigo
            if (loaded != null)
            {
                HotkeyBinding lcDesk = loaded.LCDesk ?? HotkeyConfig.CreateDefaultLCDesk();
                HotkeyBinding textCopy = loaded.TextCopy ?? HotkeyConfig.CreateDefaultTextCopy();

                // Se os quatro atalhos carregados passarem na validação, usa eles
                if (TryValidateConfig(loaded.TeamViewer, loaded.AnyDesk, lcDesk, textCopy, out _))
                {
                    return new HotkeyConfig
                    {
                        TeamViewer = loaded.TeamViewer.Clone(),
                        AnyDesk = loaded.AnyDesk.Clone(),
                        LCDesk = lcDesk.Clone(),
                        TextCopy = textCopy.Clone()
                    };
                }
            }
        }
        catch (Exception ex)
        {
            App.WriteLog("quicktv_error.log", $"Erro ao carregar configuração de atalhos: {ex}");
        }

        return HotkeyConfig.CreateDefault();
    }

    // Salva a configuração de atalhos em %LocalAppData%\QUIK\hotkeys.json
    public bool SaveConfig(HotkeyConfig config)
    {
        try
        {
            // Garante que a pasta %LocalAppData%\QUIK exista antes de gravar o arquivo
            Directory.CreateDirectory(App.LogDirectory);
            string json = JsonSerializer.Serialize(config, JsonOptions);
            File.WriteAllText(ConfigFilePath, json);
            return true;
        }
        catch (Exception ex)
        {
            App.WriteLog("quicktv_error.log", $"Erro ao salvar configuração de atalhos: {ex}");
            return false;
        }
    }

    // Valida um atalho individual (bloqueia teclas reservadas e exige modificador fora de F1–F12)
    public static bool TryValidateBinding(HotkeyBinding? binding, out string errorMessage)
    {
        // Valida se o objeto de atalho foi informado
        if (binding == null)
        {
            errorMessage = "Nenhum atalho informado.";
            return false;
        }

        // Bloqueia teclas reservadas ou apenas modificadores isolados
        if (BlockedKeys.Contains(binding.VirtualKey))
        {
            errorMessage = "Escolha uma tecla principal válida (ex.: Q, A, Z, C ou F1–F12).";
            return false;
        }

        uint cleanMods = binding.Modifiers & (HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_ALT | HotkeyManager.MOD_SHIFT);
        bool isFunctionKey = binding.VirtualKey >= VK_F1 && binding.VirtualKey <= VK_F12;

        // Exige pelo menos Ctrl, Alt ou Shift para teclas comuns (F1–F12 podem ser usadas sozinhas)
        if (!isFunctionKey && cleanMods == HotkeyManager.MOD_NONE)
        {
            errorMessage = "Use Ctrl, Alt ou Shift junto com a tecla (apenas F1–F12 podem ser usadas sozinhas).";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    // Valida os quatro atalhos juntos, garantindo que todos são válidos e sem duplicidade entre si
    public static bool TryValidateConfig(
        HotkeyBinding? teamViewer,
        HotkeyBinding? anyDesk,
        HotkeyBinding? lcDesk,
        HotkeyBinding? textCopy,
        out string errorMessage)
    {
        // Valida o atalho do TeamViewer
        if (!TryValidateBinding(teamViewer, out string tvError))
        {
            errorMessage = $"TeamViewer: {tvError}";
            return false;
        }

        // Valida o atalho do AnyDesk
        if (!TryValidateBinding(anyDesk, out string adError))
        {
            errorMessage = $"AnyDesk: {adError}";
            return false;
        }

        // Valida o atalho do LC Desk
        if (!TryValidateBinding(lcDesk, out string lcError))
        {
            errorMessage = $"LC Desk: {lcError}";
            return false;
        }

        // Valida o atalho de cópia rápida de texto
        if (!TryValidateBinding(textCopy, out string txtError))
        {
            errorMessage = $"Copiar Texto: {txtError}";
            return false;
        }

        // Agrupa os atalhos validados para verificar se existe alguma combinação duplicada
        HotkeyBinding[] allBindings = { teamViewer!, anyDesk!, lcDesk!, textCopy! };
        for (int i = 0; i < allBindings.Length; i++)
        {
            for (int j = i + 1; j < allBindings.Length; j++)
            {
                // Se dois modos diferentes estiverem usando o mesmo atalho, rejeita a configuração
                if (allBindings[i].Matches(allBindings[j]))
                {
                    errorMessage = "TeamViewer, AnyDesk, LC Desk e Copiar Texto não podem usar o mesmo atalho.";
                    return false;
                }
            }
        }

        errorMessage = string.Empty;
        return true;
    }

    // Remove temporariamente os atalhos ativos (evita disparar captura enquanto o usuário edita na tela de configurações)
    public void SuspendHotkeys()
    {
        _hotkeyManager?.Dispose();
        _hotkeyManager = null;
    }

    // Registra no Windows os atalhos da configuração atual e retorna os rótulos que falharam (se houver)
    public List<string> RegisterCurrentHotkeys()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Limpa qualquer registro anterior antes de aplicar os novos
        SuspendHotkeys();

        List<string> failed = new();
        try
        {
            _hotkeyManager = new HotkeyManager();

            // Registra o atalho configurado do TeamViewer
            HotkeyBinding tv = CurrentConfig.TeamViewer;
            if (_hotkeyManager.Register(tv.Modifiers, tv.VirtualKey, () => _onTriggerCapture(RemoteAppTarget.TeamViewer)) == HotkeyRegistrationMode.Failed)
            {
                failed.Add($"TeamViewer ({tv.ToDisplayString()})");
            }

            // Registra o atalho configurado do AnyDesk
            HotkeyBinding ad = CurrentConfig.AnyDesk;
            if (_hotkeyManager.Register(ad.Modifiers, ad.VirtualKey, () => _onTriggerCapture(RemoteAppTarget.AnyDesk)) == HotkeyRegistrationMode.Failed)
            {
                failed.Add($"AnyDesk ({ad.ToDisplayString()})");
            }

            // Registra o atalho configurado do LC Desk
            HotkeyBinding lc = CurrentConfig.LCDesk;
            if (_hotkeyManager.Register(lc.Modifiers, lc.VirtualKey, () => _onTriggerCapture(RemoteAppTarget.LCDesk)) == HotkeyRegistrationMode.Failed)
            {
                failed.Add($"LC Desk ({lc.ToDisplayString()})");
            }

            // Registra o atalho configurado de cópia rápida de texto (OCR puro)
            HotkeyBinding txt = CurrentConfig.TextCopy;
            if (_hotkeyManager.Register(txt.Modifiers, txt.VirtualKey, () => _onTriggerCapture(RemoteAppTarget.TextCopy)) == HotkeyRegistrationMode.Failed)
            {
                failed.Add($"Copiar Texto ({txt.ToDisplayString()})");
            }

            // Se algum atalho não pôde ser registrado, grava no log
            if (failed.Count > 0)
            {
                App.WriteLog("quicktv_error.log", $"Atalhos não registrados: {string.Join(", ", failed)}");
            }
        }
        catch (Exception ex)
        {
            App.WriteLog("quicktv_error.log", $"Erro ao registrar atalhos globais: {ex}");
        }

        return failed;
    }

    // Valida, salva no disco e aplica imediatamente os novos atalhos escolhidos pelo usuário
    public bool TryApplyNewConfig(
        HotkeyBinding teamViewer,
        HotkeyBinding anyDesk,
        HotkeyBinding lcDesk,
        HotkeyBinding textCopy,
        out string errorMessage,
        out List<string> failedRegistrations)
    {
        failedRegistrations = new List<string>();

        // Valida os quatro atalhos antes de salvar ou alterar o estado atual
        if (!TryValidateConfig(teamViewer, anyDesk, lcDesk, textCopy, out errorMessage))
        {
            return false;
        }

        HotkeyConfig updated = new HotkeyConfig
        {
            TeamViewer = teamViewer.Clone(),
            AnyDesk = anyDesk.Clone(),
            LCDesk = lcDesk.Clone(),
            TextCopy = textCopy.Clone()
        };

        CurrentConfig = updated;
        SaveConfig(updated);
        failedRegistrations = RegisterCurrentHotkeys();
        return true;
    }

    // Monta o texto curto exibido ao passar o mouse sobre o ícone na bandeja (respeitando o limite de 63 chars do WinForms)
    public string BuildTrayTooltip()
    {
        string text = $"QUIK (TV:{CurrentConfig.TeamViewer.ToDisplayString()}|AD:{CurrentConfig.AnyDesk.ToDisplayString()}|LC:{CurrentConfig.LCDesk.ToDisplayString()}|T:{CurrentConfig.TextCopy.ToDisplayString()})";

        // Trunca com reticências se ultrapassar o limite máximo do NotifyIcon
        if (text.Length > 63)
        {
            return text.Substring(0, 60) + "...";
        }

        return text;
    }

    // Libera os atalhos registrados no Windows ao encerrar o aplicativo
    public void Dispose()
    {
        // Evita liberar duas vezes
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        SuspendHotkeys();
    }
}
