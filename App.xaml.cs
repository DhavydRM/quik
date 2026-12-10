using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace QuickTV;

public partial class App : Application
{
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (object s, UnhandledExceptionEventArgs args) =>
        {
            File.WriteAllText("quicktv_crash.log", args.ExceptionObject.ToString());
        };
        DispatcherUnhandledException += (object s, DispatcherUnhandledExceptionEventArgs args) =>
        {
            File.WriteAllText("quicktv_crash.log", args.Exception.ToString());
            args.Handled = true;
        };

        base.OnStartup(e);
        _mainWindow = new MainWindow();
        _mainWindow.Show();
    }
}
