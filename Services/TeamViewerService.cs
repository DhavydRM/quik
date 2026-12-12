using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace QuickTV.Services;

// Serviço responsável por localizar o TeamViewer.exe e abrir a conexão automática
public static class TeamViewerService
{
    private static string? _cachedPath;

    // Procura o executável do TeamViewer no cache, processos abertos, pastas padrão e Registro
    public static string? FindTeamViewerPath()
    {
        // Se já encontrou antes e o arquivo ainda existe, reutiliza o caminho salvo
        if (!string.IsNullOrEmpty(_cachedPath) && File.Exists(_cachedPath))
        {
            return _cachedPath;
        }

        // Percorre os processos do TeamViewer abertos para pegar o caminho direto
        foreach (Process process in Process.GetProcessesByName("TeamViewer"))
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

        // Lista de caminhos padrão onde o TeamViewer costuma ficar instalado
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] candidatePaths =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "TeamViewer", "TeamViewer.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "TeamViewer", "TeamViewer.exe"),
            Path.Combine(localAppData, "TeamViewer", "TeamViewer.exe"),
            Path.Combine(localAppData, "Programs", "TeamViewer", "TeamViewer.exe"),
            @"C:\Program Files\TeamViewer\TeamViewer.exe",
            @"C:\Program Files (x86)\TeamViewer\TeamViewer.exe"
        };

        // Percorre a lista de pastas padrão de instalação verificando se o arquivo existe
        foreach (string path in candidatePaths)
        {
            if (File.Exists(path))
            {
                _cachedPath = path;
                return _cachedPath;
            }
        }

        // Por último, tenta descobrir a pasta de instalação pelo Registro do Windows
        try
        {
            using RegistryKey? key =
                Registry.LocalMachine.OpenSubKey(@"SOFTWARE\TeamViewer") ??
                Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\TeamViewer") ??
                Registry.CurrentUser.OpenSubKey(@"SOFTWARE\TeamViewer");

            // Se encontrou a chave no Registro, lê o diretório de instalação
            if (key != null)
            {
                string? installDir = key.GetValue("InstallationDirectory") as string;
                if (!string.IsNullOrEmpty(installDir))
                {
                    string exePath = Path.Combine(installDir, "TeamViewer.exe");

                    // Se o TeamViewer.exe existe nessa pasta, salva no cache e retorna
                    if (File.Exists(exePath))
                    {
                        _cachedPath = exePath;
                        return _cachedPath;
                    }
                }
            }
        }
        catch
        {
        }

        return null;
    }

    // Abre o TeamViewer passando o ID e a senha (se houver) para conectar automaticamente
    public static bool Connect(string id, string? password = null)
    {
        string? teamViewerPath = FindTeamViewerPath();

        // Se não encontrou o TeamViewer instalado, retorna false
        if (string.IsNullOrEmpty(teamViewerPath))
        {
            return false;
        }

        try
        {
            // Limpa espaços do ID e monta os argumentos (-i ID e opcionalmente -p "SENHA")
            string cleanId = id.Replace(" ", "").Trim();
            string arguments = !string.IsNullOrWhiteSpace(password)
                ? $"-i {cleanId} -p \"{password.Trim()}\""
                : $"-i {cleanId}";

            // Inicia o processo do TeamViewer passando os parâmetros de conexão
            Process.Start(new ProcessStartInfo
            {
                FileName = teamViewerPath,
                Arguments = arguments,
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Normal
            });
            return true;
        }
        catch (Exception ex)
        {
            App.WriteLog("quicktv_error.log", $"Erro ao iniciar TeamViewer: {ex}");
            return false;
        }
    }
}
