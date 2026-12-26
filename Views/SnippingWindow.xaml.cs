using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickTV.Models;

namespace QuickTV.Views;

// Tela cheia congelada onde o usuário desenha o retângulo para recortar a área do OCR
public partial class SnippingWindow : Window
{
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;

    private static readonly nint HWND_TOPMOST = new(-1);
    private const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint hObject);

    private readonly int _virtualX;
    private readonly int _virtualY;
    private readonly int _virtualWidth;
    private readonly int _virtualHeight;
    private Bitmap? _screenBitmap;

    private System.Windows.Point _startPoint;
    private bool _isSelecting;

    // Imagem recortada que será enviada para o OCR (ou null se o usuário cancelar)
    public Bitmap? CapturedBitmap { get; private set; }

    // Captura a tela inteira antes de abrir o overlay e aplica a cor do aplicativo escolhido
    public SnippingWindow(RemoteAppTarget target = RemoteAppTarget.TeamViewer)
    {
        // Lê a posição e o tamanho total de todos os monitores juntos em pixels reais
        _virtualX = GetSystemMetrics(SM_XVIRTUALSCREEN);
        _virtualY = GetSystemMetrics(SM_YVIRTUALSCREEN);
        _virtualWidth = Math.Max(1, GetSystemMetrics(SM_CXVIRTUALSCREEN));
        _virtualHeight = Math.Max(1, GetSystemMetrics(SM_CYVIRTUALSCREEN));

        // Tira o print da tela antes de mostrar o overlay (mantém a imagem congelada e limpa)
        _screenBitmap = CaptureVirtualScreen(_virtualX, _virtualY, _virtualWidth, _virtualHeight);

        InitializeComponent();
        ApplyTargetColors(target);

        // Se a captura da tela deu certo, exibe a imagem congelada no fundo
        if (_screenBitmap != null)
        {
            FrozenScreenImage.Source = CreateBitmapSource(_screenBitmap);
        }

        // Ao carregar a janela, força ela a cobrir todos os monitores e ficar em foco (para o ESC funcionar)
        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) =>
        {
            nint hwnd = new WindowInteropHelper(this).Handle;

            // Se a janela já tem handle válido, posiciona em cima de todos os monitores e puxa o foco
            if (hwnd != IntPtr.Zero)
            {
                SetWindowPos(hwnd, HWND_TOPMOST, _virtualX, _virtualY, _virtualWidth, _virtualHeight, SWP_SHOWWINDOW);
                SetForegroundWindow(hwnd);
            }
            Activate();
            Focus();
        };
    }

    // Muda a cor do retângulo de seleção conforme o modo (vermelho AnyDesk, laranja LC Desk, verde Copiar Texto, azul TeamViewer)
    private void ApplyTargetColors(RemoteAppTarget target)
    {
        if (target == RemoteAppTarget.AnyDesk)
        {
            SelectionBox.Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xEF, 0x44, 0x3B));
            SelectionBox.Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x2A, 0xEF, 0x44, 0x3B));
        }
        else if (target == RemoteAppTarget.LCDesk)
        {
            SelectionBox.Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B));
            SelectionBox.Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x2A, 0xF5, 0x9E, 0x0B));
        }
        else if (target == RemoteAppTarget.TextCopy)
        {
            SelectionBox.Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x10, 0xB9, 0x81));
            SelectionBox.Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x2A, 0x10, 0xB9, 0x81));
        }
        else
        {
            SelectionBox.Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0E, 0x8E, 0xE9));
            SelectionBox.Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x2A, 0x0E, 0x8E, 0xE9));
        }
    }

    // Ajusta o tamanho e a posição da janela para cobrir toda a área de monitores
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        nint hwnd = new WindowInteropHelper(this).Handle;

        // Só aplica a posição se o handle da janela já estiver criado
        if (hwnd != IntPtr.Zero)
        {
            SetWindowPos(hwnd, HWND_TOPMOST, _virtualX, _virtualY, _virtualWidth, _virtualHeight, SWP_SHOWWINDOW);
        }
    }

    // Tira um print completo de todos os monitores juntos
    private static Bitmap? CaptureVirtualScreen(int x, int y, int width, int height)
    {
        try
        {
            Bitmap bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using Graphics g = Graphics.FromImage(bmp);
            g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(width, height), CopyPixelOperation.SourceCopy);
            return bmp;
        }
        catch (Exception ex)
        {
            App.WriteLog("quicktv_error.log", $"Erro ao capturar tela virtual: {ex}");
            return null;
        }
    }

    // Converte a imagem capturada para um formato que o WPF consegue mostrar na tela
    private static BitmapSource CreateBitmapSource(Bitmap bitmap)
    {
        nint hBitmap = bitmap.GetHbitmap();
        try
        {
            BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            DeleteObject(hBitmap);
        }
    }

    // Inicia o desenho da seleção com o botão esquerdo ou cancela com o botão direito
    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Se clicou com o botão direito, cancela a captura
        if (e.RightButton == MouseButtonState.Pressed)
        {
            CancelCapture();
            return;
        }

        // Se clicou com o botão esquerdo, marca o ponto inicial do retângulo
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            _isSelecting = true;
            _startPoint = e.GetPosition(this);
            Mouse.Capture(this);
            Canvas.SetLeft(SelectionBox, _startPoint.X);
            Canvas.SetTop(SelectionBox, _startPoint.Y);
            SelectionBox.Width = 0.0;
            SelectionBox.Height = 0.0;
            SelectionBox.Visibility = Visibility.Visible;
        }
    }

    // Atualiza o tamanho do retângulo enquanto o usuário arrasta o mouse
    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        // Ignora o movimento do mouse se o usuário não estiver selecionando
        if (!_isSelecting)
        {
            return;
        }

        // Calcula o retângulo entre o ponto inicial e a posição atual do mouse e redesenha na tela
        System.Windows.Point position = e.GetPosition(this);
        double left = Math.Min(_startPoint.X, position.X);
        double top = Math.Min(_startPoint.Y, position.Y);
        double width = Math.Abs(position.X - _startPoint.X);
        double height = Math.Abs(position.Y - _startPoint.Y);
        Canvas.SetLeft(SelectionBox, left);
        Canvas.SetTop(SelectionBox, top);
        SelectionBox.Width = width;
        SelectionBox.Height = height;
    }

    // Finaliza a seleção ao soltar o mouse e recorta a imagem escolhida
    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        // Ignora se não havia seleção em andamento
        if (!_isSelecting)
        {
            return;
        }

        _isSelecting = false;
        Mouse.Capture(null);

        System.Windows.Point position = e.GetPosition(this);
        double left = Math.Min(_startPoint.X, position.X);
        double top = Math.Min(_startPoint.Y, position.Y);
        double width = Math.Abs(position.X - _startPoint.X);
        double height = Math.Abs(position.Y - _startPoint.Y);

        // Só tenta recortar se existe print da tela e a seleção não foi um clique minúsculo
        if (_screenBitmap != null && width > 6 && height > 6)
        {
            try
            {
                // Converte os cantos selecionados para pixels físicos reais (respeitando escala DPI do Windows 11)
                System.Windows.Point topLeftPhys = PointToScreen(new System.Windows.Point(left, top));
                System.Windows.Point bottomRightPhys = PointToScreen(new System.Windows.Point(left + width, top + height));

                // Ajusta as coordenadas para ficarem dentro dos limites do print da tela
                int cropX = Math.Clamp((int)Math.Round(topLeftPhys.X) - _virtualX, 0, _screenBitmap.Width);
                int cropY = Math.Clamp((int)Math.Round(topLeftPhys.Y) - _virtualY, 0, _screenBitmap.Height);
                int cropRight = Math.Clamp((int)Math.Round(bottomRightPhys.X) - _virtualX, 0, _screenBitmap.Width);
                int cropBottom = Math.Clamp((int)Math.Round(bottomRightPhys.Y) - _virtualY, 0, _screenBitmap.Height);

                int cropWidth = cropRight - cropX;
                int cropHeight = cropBottom - cropY;

                // Valida tamanho mínimo final em pixels antes de criar o recorte
                if (cropWidth > 10 && cropHeight > 10)
                {
                    Rectangle cropRect = new Rectangle(cropX, cropY, cropWidth, cropHeight);
                    CapturedBitmap = _screenBitmap.Clone(cropRect, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                }
            }
            catch (Exception ex)
            {
                App.WriteLog("quicktv_error.log", $"Erro ao recortar região capturada: {ex}");
            }
        }

        Close();
    }

    // Cancela a captura quando o usuário aperta ESC
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Se a tecla pressionada for ESC, aborta a seleção
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelCapture();
        }
    }

    // Descarta a seleção atual e fecha a janela de captura
    private void CancelCapture()
    {
        _isSelecting = false;
        Mouse.Capture(null);
        CapturedBitmap = null;
        Close();
    }

    // Libera a imagem da tela inteira da memória ao fechar a janela
    protected override void OnClosed(EventArgs e)
    {
        FrozenScreenImage.Source = null;
        _screenBitmap?.Dispose();
        _screenBitmap = null;
        base.OnClosed(e);
    }
}
