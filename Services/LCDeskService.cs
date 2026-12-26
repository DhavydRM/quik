using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace QuickTV.Services;

// Serviço responsável por localizar o LCDesk.exe (baseado em RustDesk) e iniciar conexões remotas via CLI
public static class LCDeskService
{
    private const string LcSistemasDirectory = @"C:\LC sistemas - Softhouse";

    private static string? _cachedPath;

    // Procura o caminho do LCDesk.exe usando cache em memória e delegando para a rotina de busca completa
    public static string? FindLCDeskPath()
    {
        // Se já encontrou antes e o arquivo ainda existe, reutiliza o caminho salvo
        if (!string.IsNullOrEmpty(_cachedPath) && File.Exists(_cachedPath))
        {
            return _cachedPath;
        }

        // Executa a busca real na ordem: processo ativo, pastas padrão, Registro MSI e portáteis
        string? foundPath = FindLCDeskPath(
            GetRunningProcessPath,
            File.Exists,
            TryFindFromRegistry,
            FindPortableInFolder);

        // Salva o caminho encontrado em cache para evitar buscas repetidas no disco
        if (!string.IsNullOrEmpty(foundPath))
        {
            _cachedPath = foundPath;
        }

        return foundPath;
    }

    // Sobrecarga interna que permite testar a ordem de prioridade e os fallbacks com delegates mockados
    internal static string? FindLCDeskPath(
        Func<string?> getRunningProcessPath,
        Func<string, bool> fileExists,
        Func<string?> findFromRegistry,
        Func<string, string?> findPortableInFolder)
    {
        // 1. Processo do LC Desk já em execução
        string? runningPath = getRunningProcessPath();
        if (!string.IsNullOrWhiteSpace(runningPath) && fileExists(runningPath))
        {
            return runningPath;
        }

        // 2. Pastas padrão de instalação do LC Desk
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] candidatePaths =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LCDesk", "LCDesk.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "LCDesk", "LCDesk.exe"),
            @"C:\Program Files\LCDesk\LCDesk.exe",
            @"C:\Program Files (x86)\LCDesk\LCDesk.exe",
            Path.Combine(localAppData, "Programs", "LCDesk", "LCDesk.exe"),
            Path.Combine(localAppData, "LCDesk", "LCDesk.exe")
        };

        // Percorre os caminhos padrão e retorna o primeiro executável existente
        foreach (string path in candidatePaths)
        {
            if (fileExists(path))
            {
                return path;
            }
        }

        // 3. Registro do Windows (instalações MSI com chave por GUID)
        string? regPath = findFromRegistry();
        if (!string.IsNullOrWhiteSpace(regPath) && fileExists(regPath))
        {
            return regPath;
        }

        // 4. Versões portáteis em Downloads, Desktop e pasta padrão da LC Sistemas
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string downloads = Path.Combine(userProfile, "Downloads");

        // Percorre cada pasta portátil procurando o executável LCDesk*.exe
        foreach (string folder in new[] { downloads, desktop, LcSistemasDirectory })
        {
            string? portablePath = findPortableInFolder(folder);

            // Se encontrou um executável portátil válido na pasta, retorna imediatamente
            if (!string.IsNullOrWhiteSpace(portablePath) && fileExists(portablePath))
            {
                return portablePath;
            }
        }

        return null;
    }

    // Obtém o caminho do executável caso o processo LCDesk já esteja rodando
    private static string? GetRunningProcessPath()
    {
        // Percorre os processos ativos com nome LCDesk
        foreach (Process process in Process.GetProcessesByName("LCDesk"))
        {
            try
            {
                string? fileName = process.MainModule?.FileName;

                // Se conseguiu ler o caminho do módulo principal, devolve imediatamente
                if (!string.IsNullOrEmpty(fileName))
                {
                    return fileName;
                }
            }
            catch
            {
            }
        }

        return null;
    }

    // Procura o LCDesk.exe nas chaves de desinstalação MSI do Registro comparando pelo DisplayName "LC Desk"
    private static string? TryFindFromRegistry()
    {
        string[] uninstallPaths =
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        };

        // Percorre as raízes de desinstalação de 64 e 32 bits em HKLM e HKCU
        foreach (RegistryKey root in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (string uninstallPath in uninstallPaths)
            {
                try
                {
                    using RegistryKey? uninstallKey = root.OpenSubKey(uninstallPath);

                    // Pula se a chave raiz não existir neste escopo
                    if (uninstallKey == null)
                    {
                        continue;
                    }

                    // Percorre cada subchave (GUID do MSI) procurando o programa "LC Desk"
                    foreach (string subKeyName in uninstallKey.GetSubKeyNames())
                    {
                        using RegistryKey? appKey = uninstallKey.OpenSubKey(subKeyName);
                        string? displayName = appKey?.GetValue("DisplayName") as string;

                        // Ignora entradas que não sejam exatamente o aplicativo "LC Desk" (evita pegar "LC Desk Cliente")
                        if (!string.Equals(displayName?.Trim(), "LC Desk", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        // Tenta montar o caminho pelo campo InstallLocation
                        string? installLocation = appKey?.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(installLocation))
                        {
                            string exePath = Path.Combine(installLocation.Trim().Trim('"'), "LCDesk.exe");
                            if (File.Exists(exePath))
                            {
                                return exePath;
                            }
                        }

                        // Se não achou via InstallLocation, tenta extrair do DisplayIcon
                        string? displayIcon = appKey?.GetValue("DisplayIcon") as string;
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
            }
        }

        return null;
    }

    // Procura o executável LCDesk*.exe mais recente diretamente dentro de uma pasta
    private static string? FindPortableInFolder(string folder)
    {
        try
        {
            // Se a pasta não existir na máquina, retorna nulo sem erro
            if (!Directory.Exists(folder))
            {
                return null;
            }

            return Directory
                .EnumerateFiles(folder, "LCDesk*.exe", SearchOption.TopDirectoryOnly)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    // Monta os argumentos CLI do RustDesk/LCDesk (--connect <id> e opcionalmente --password "<senha>")
    public static string BuildConnectionArguments(string? id, string? password = null)
    {
        // Se o ID for nulo ou vazio, não monta argumentos
        if (string.IsNullOrWhiteSpace(id))
        {
            return string.Empty;
        }

        // Remove espaços, hífens e pontos do ID capturado pelo OCR
        string cleanId = id
            .Replace(" ", "")
            .Replace("-", "")
            .Replace(".", "")
            .Trim();

        // Se não sobrou nenhum conteúdo útil após limpar o ID, retorna vazio
        if (string.IsNullOrEmpty(cleanId))
        {
            return string.Empty;
        }

        // Se não houver senha, conecta apenas pelo ID
        if (string.IsNullOrWhiteSpace(password))
        {
            return $"--connect {cleanId}";
        }

        // Remove espaços nas pontas e escapa aspas duplas para não quebrar a linha de comando
        string escapedPassword = password.Trim().Replace("\"", "\\\"");
        return $"--connect {cleanId} --password \"{escapedPassword}\"";
    }

    // Abre o LCDesk.exe passando os parâmetros de conexão automática para o ID e senha informados
    public static bool Connect(string id, string? password = null)
    {
        string? lcDeskPath = FindLCDeskPath();

        // Se não encontrou o executável do LC Desk, retorna false
        if (string.IsNullOrEmpty(lcDeskPath))
        {
            return false;
        }

        string arguments = BuildConnectionArguments(id, password);

        // Se não conseguiu montar um comando válido (ID vazio), não tenta abrir o programa
        if (string.IsNullOrEmpty(arguments))
        {
            return false;
        }

        try
        {
            // Inicia o processo do LC Desk com os argumentos de conexão
            Process.Start(new ProcessStartInfo
            {
                FileName = lcDeskPath,
                Arguments = arguments,
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Normal
            });
            return true;
        }
        catch (Exception ex)
        {
            App.WriteLog("quicktv_error.log", $"Erro ao iniciar LC Desk: {ex}");
            return false;
        }
    }
}
