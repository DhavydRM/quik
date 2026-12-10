using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace QuickTV.Services;

public static class TeamViewerService
{
    private static string? _cachedPath;

    public static string? FindTeamViewerPath()
    {
        if (!string.IsNullOrEmpty(_cachedPath) && File.Exists(_cachedPath))
        {
            return _cachedPath;
        }

        foreach (Process process in Process.GetProcessesByName("TeamViewer"))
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

        foreach (string path in candidatePaths)
        {
            if (File.Exists(path))
            {
                _cachedPath = path;
                return _cachedPath;
            }
        }

        try
        {
            using RegistryKey? key =
                Registry.LocalMachine.OpenSubKey(@"SOFTWARE\TeamViewer") ??
                Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\TeamViewer") ??
                Registry.CurrentUser.OpenSubKey(@"SOFTWARE\TeamViewer");

            if (key != null)
            {
                string? installDir = key.GetValue("InstallationDirectory") as string;
                if (!string.IsNullOrEmpty(installDir))
                {
                    string exePath = Path.Combine(installDir, "TeamViewer.exe");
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

    public static bool Connect(string id, string? password = null)
    {
        string? teamViewerPath = FindTeamViewerPath();
        if (string.IsNullOrEmpty(teamViewerPath))
        {
            return false;
        }

        try
        {
            string cleanId = id.Replace(" ", "").Trim();
            string arguments = !string.IsNullOrWhiteSpace(password)
                ? $"-i {cleanId} -p \"{password.Trim()}\""
                : $"-i {cleanId}";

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
