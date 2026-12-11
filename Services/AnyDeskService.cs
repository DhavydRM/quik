using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace QuickTV.Services;

public static class AnyDeskService
{
    private const string LcSistemasDirectory = @"C:\LC sistemas - Softhouse";

    private static string? _cachedPath;

    public static string? FindAnyDeskPath()
    {
        if (!string.IsNullOrEmpty(_cachedPath) && File.Exists(_cachedPath))
        {
            return _cachedPath;
        }

        // 1. Processo em execução (cobre também AnyDesk portátil aberto de qualquer pasta)
        foreach (Process process in Process.GetProcessesByName("AnyDesk"))
        {
            try
            {
                string? fileName = process.MainModule?.FileName;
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

        // 2. Pastas padrão de instalação + pastas comuns de uso portátil (Downloads / Desktop)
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

        foreach (string path in candidatePaths)
        {
            if (File.Exists(path))
            {
                _cachedPath = path;
                return _cachedPath;
            }
        }

        // 3. Registro do Windows (instalações padrão / desinstalador)
        string? regPath = TryFindFromRegistry();
        if (!string.IsNullOrEmpty(regPath) && File.Exists(regPath))
        {
            _cachedPath = regPath;
            return _cachedPath;
        }

        // 4. Versões portáteis renomeadas em Downloads, Desktop ou LC sistemas (ex: AnyDesk (1).exe)
        foreach (string folder in new[] { downloads, desktop, LcSistemasDirectory })
        {
            try
            {
                if (!Directory.Exists(folder))
                {
                    continue;
                }

                string? match = Directory
                    .EnumerateFiles(folder, "AnyDesk*.exe", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();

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

    private static string? TryFindFromRegistry()
    {
        try
        {
            string[] uninstallRoots =
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\AnyDesk",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\AnyDesk"
            };

            foreach (string subKey in uninstallRoots)
            {
                using RegistryKey? key = Registry.LocalMachine.OpenSubKey(subKey)
                    ?? Registry.CurrentUser.OpenSubKey(subKey);
                if (key == null)
                {
                    continue;
                }

                string? installLocation = key.GetValue("InstallLocation") as string;
                if (!string.IsNullOrEmpty(installLocation))
                {
                    string exePath = Path.Combine(installLocation.Trim('"'), "AnyDesk.exe");
                    if (File.Exists(exePath))
                    {
                        return exePath;
                    }
                }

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

    public static bool Connect(string id)
    {
        string? anyDeskPath = FindAnyDeskPath();
        if (string.IsNullOrEmpty(anyDeskPath))
        {
            return false;
        }

        try
        {
            string cleanId = id.Replace(" ", "").Replace("-", "").Replace(".", "").Trim();
            if (string.IsNullOrEmpty(cleanId))
            {
                return false;
            }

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
