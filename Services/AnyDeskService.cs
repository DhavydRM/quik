using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace QuickTV.Services;

// Serviço responsável por localizar o AnyDesk.exe e abrir a conexão automática por ID
public static class AnyDeskService
{
    private const string LcSistemasDirectory = @"C:\LC sistemas - Softhouse";

    private static string? _cachedPath;

    // Procura o executável do AnyDesk no cache, processos abertos, pastas padrão/portáteis, Registro e LC Sistemas
    public static string? FindAnyDeskPath()
    {
        // Se já encontrou antes e o arquivo ainda existe, reutiliza o caminho salvo
        if (!string.IsNullOrEmpty(_cachedPath) && File.Exists(_cachedPath))
        {
            return _cachedPath;
        }

        // Percorre os processos do AnyDesk abertos para pegar o caminho direto
        foreach (Process process in Process.GetProcessesByName("AnyDesk"))
        {
            try
            {
                string? fileName = process.MainModule?.FileName;

                // Se conseguiu ler o caminho do processo e o arquivo existe, salva e retorna
                if (!string.IsNullOrEmpty(fileName) && File.Exists(fileName))
                {
                    _cachedPath = fileName;
                    return _cachedPath;
                }
            }
            catch
            {
            }
        }

        // Monta a lista de pastas padrão, portáteis (Downloads/Desktop) e diretório da LC Sistemas
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string downloads = Path.Combine(userProfile, "Downloads");

        string[] candidatePaths =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "AnyDesk", "AnyDesk.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "AnyDesk", "AnyDesk.exe"),
            @"C:\Program Files (x86)\AnyDesk\AnyDesk.exe",
            @"C:\Program Files\AnyDesk\AnyDesk.exe",
            Path.Combine(localAppData, "Programs", "AnyDesk", "AnyDesk.exe"),
            Path.Combine(localAppData, "AnyDesk", "AnyDesk.exe"),
            Path.Combine(appData, "AnyDesk", "AnyDesk.exe"),
            Path.Combine(downloads, "AnyDesk.exe"),
            Path.Combine(desktop, "AnyDesk.exe"),
            Path.Combine(LcSistemasDirectory, "AnyDesk.exe")
        };

        // Percorre todos os caminhos candidatos verificando se o AnyDesk.exe existe
        foreach (string path in candidatePaths)
        {
            if (File.Exists(path))
            {
                _cachedPath = path;
                return _cachedPath;
            }
        }

        // Tenta localizar o caminho da instalação pelo Registro do Windows
        string? regPath = TryFindFromRegistry();
        if (!string.IsNullOrEmpty(regPath) && File.Exists(regPath))
        {
            _cachedPath = regPath;
            return _cachedPath;
        }

        // Percorre Downloads, Desktop e LC Sistemas procurando executáveis renomeados (ex.: AnyDesk (1).exe)
        foreach (string folder in new[] { downloads, desktop, LcSistemasDirectory })
        {
            try
            {
                // Se a pasta não existir na máquina, pula para a próxima
                if (!Directory.Exists(folder))
                {
                    continue;
                }

                string? match = Directory
                    .EnumerateFiles(folder, "AnyDesk*.exe", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();

                // Se encontrou algum arquivo AnyDesk*.exe mais recente, salva e retorna
                if (!string.IsNullOrEmpty(match) && File.Exists(match))
                {
                    _cachedPath = match;
                    return _cachedPath;
                }
            }
            catch
            {
            }
        }

        return null;
    }

    // Procura o caminho do AnyDesk nas chaves de desinstalação do Registro do Windows
    private static string? TryFindFromRegistry()
    {
        try
        {
            string[] uninstallRoots =
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\AnyDesk",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\AnyDesk"
            };

            // Percorre as chaves de 64 e 32 bits no Registro
            foreach (string subKey in uninstallRoots)
            {
                using RegistryKey? key = Registry.LocalMachine.OpenSubKey(subKey)
                    ?? Registry.CurrentUser.OpenSubKey(subKey);

                // Se a chave não existir, tenta a próxima
                if (key == null)
                {
                    continue;
                }

                // Tenta pegar o executável pela propriedade InstallLocation
                string? installLocation = key.GetValue("InstallLocation") as string;
                if (!string.IsNullOrEmpty(installLocation))
                {
                    string exePath = Path.Combine(installLocation.Trim('"'), "AnyDesk.exe");
                    if (File.Exists(exePath))
                    {
                        return exePath;
                    }
                }

                // Se não achou, tenta extrair o caminho pela propriedade DisplayIcon
                string? displayIcon = key.GetValue("DisplayIcon") as string;
                if (!string.IsNullOrEmpty(displayIcon))
                {
                    string cleaned = displayIcon.Split(',')[0].Trim().Trim('"');
                    if (cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(cleaned))
                    {
                        return cleaned;
                    }
                }
            }
        }
        catch
        {
        }

        return null;
    }

    // Abre o AnyDesk passando o ID numérico limpo para iniciar a conexão
    public static bool Connect(string id)
    {
        string? anyDeskPath = FindAnyDeskPath();

        // Se não encontrou o executável do AnyDesk, retorna false
        if (string.IsNullOrEmpty(anyDeskPath))
        {
            return false;
        }

        try
        {
            string cleanId = id.Replace(" ", "").Replace("-", "").Replace(".", "").Trim();

            // Se o ID ficar vazio após a limpeza, não tenta abrir o programa
            if (string.IsNullOrEmpty(cleanId))
            {
                return false;
            }

            // Inicia o processo do AnyDesk passando o ID como argumento direto
            Process.Start(new ProcessStartInfo
            {
                FileName = anyDeskPath,
                Arguments = cleanId,
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Normal
            });
            return true;
        }
        catch (Exception ex)
        {
            App.WriteLog("quicktv_error.log", $"Erro ao iniciar AnyDesk: {ex}");
            return false;
        }
    }
}
