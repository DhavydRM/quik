using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace QuickTV;

// Classe principal que controla a inicialização e o encerramento do QUIK
public partial class App : Application
{
    private const string SingleInstanceMutexName = "Local\\QUIK_QuickTV_SingleInstance_Mutex";

    private Mutex? _instanceMutex;
    private MainWindow? _mainWindow;

    // Pasta onde os arquivos de log do usuário são salvos
    public static string LogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QUIK");

    // Grava uma mensagem com data e hora em um arquivo de log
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

    // Inicia o app, evita abrir duas cópias ao mesmo tempo e registra logs de erro
    protected override void OnStartup(StartupEventArgs e)
    {
        _instanceMutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);

        // Se já existir outra instância do QUIK aberta, fecha esta nova
        if (!createdNew)
        {
            _instanceMutex.Dispose();
            _instanceMutex = null;
            Shutdown();
            return;
        }

        // Captura erros graves não tratados em qualquer thread e grava no log de crash
        AppDomain.CurrentDomain.UnhandledException += (object s, UnhandledExceptionEventArgs args) =>
        {
            WriteLog("quicktv_crash.log", args.ExceptionObject?.ToString() ?? "Unknown unhandled exception");
        };

        // Captura erros na interface (WPF), grava no log e evita que o app feche sozinho
        DispatcherUnhandledException += (object s, DispatcherUnhandledExceptionEventArgs args) =>
        {
            WriteLog("quicktv_crash.log", args.Exception.ToString());
            args.Handled = true;
        };

        // Inicia o ciclo padrão do WPF e abre a janela oculta principal do QUIK
        base.OnStartup(e);
        _mainWindow = new MainWindow();
        _mainWindow.Show();
    }

    // Libera o controle de instância única ao fechar o aplicativo
    protected override void OnExit(ExitEventArgs e)
    {
        // Só libera o mutex se ele tiver sido criado por esta instância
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
