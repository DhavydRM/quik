using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace QuickTV;

public partial class App : Application
{
    private const string SingleInstanceMutexName = "Local\\QUIK_QuickTV_SingleInstance_Mutex";

    private Mutex? _instanceMutex;
    private MainWindow? _mainWindow;

    public static string LogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QUIK");

    public static void WriteLog(string fileName, string content)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            string path = Path.Combine(LogDirectory, fileName);
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {content}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        _instanceMutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            _instanceMutex.Dispose();
            _instanceMutex = null;
            Shutdown();
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (object s, UnhandledExceptionEventArgs args) =>
        {
            WriteLog("quicktv_crash.log", args.ExceptionObject?.ToString() ?? "Unknown unhandled exception");
        };

        DispatcherUnhandledException += (object s, DispatcherUnhandledExceptionEventArgs args) =>
        {
            WriteLog("quicktv_crash.log", args.Exception.ToString());
            args.Handled = true;
        };

        base.OnStartup(e);
        _mainWindow = new MainWindow();
        _mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_instanceMutex != null)
        {
            try
            {
                _instanceMutex.ReleaseMutex();
            }
            catch
            {
            }
            _instanceMutex.Dispose();
            _instanceMutex = null;
        }
        base.OnExit(e);
    }
}
