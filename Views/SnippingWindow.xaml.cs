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

    public Bitmap? CapturedBitmap { get; private set; }

    public SnippingWindow(RemoteAppTarget target = RemoteAppTarget.TeamViewer)
    {
        _virtualX = GetSystemMetrics(SM_XVIRTUALSCREEN);
        _virtualY = GetSystemMetrics(SM_YVIRTUALSCREEN);
        _virtualWidth = Math.Max(1, GetSystemMetrics(SM_CXVIRTUALSCREEN));
        _virtualHeight = Math.Max(1, GetSystemMetrics(SM_CYVIRTUALSCREEN));

        // Captura a tela inteira em pixels físicos ANTES de exibir a janela overlay.
        // Evita qualquer race condition do DWM no Windows 11 e garante coordenadas 100% precisas em qualquer escala DPI.
        _screenBitmap = CaptureVirtualScreen(_virtualX, _virtualY, _virtualWidth, _virtualHeight);

        InitializeComponent();
        ApplyTargetColors(target);

        if (_screenBitmap != null)
        {
            FrozenScreenImage.Source = CreateBitmapSource(_screenBitmap);
        }

        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) =>
        {
            nint hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetWindowPos(hwnd, HWND_TOPMOST, _virtualX, _virtualY, _virtualWidth, _virtualHeight, SWP_SHOWWINDOW);
                SetForegroundWindow(hwnd);
            }
            Activate();
            Focus();
        };
    }

    private void ApplyTargetColors(RemoteAppTarget target)
    {
        if (target == RemoteAppTarget.AnyDesk)
        {
            // Vermelho oficial do AnyDesk (#EF443B)
            SelectionBox.Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xEF, 0x44, 0x3B));
            SelectionBox.Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x2A, 0xEF, 0x44, 0x3B));
        }
        else
        {
            // Azul oficial do TeamViewer (#0E8EE9)
            SelectionBox.Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0E, 0x8E, 0xE9));
            SelectionBox.Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x2A, 0x0E, 0x8E, 0xE9));
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            SetWindowPos(hwnd, HWND_TOPMOST, _virtualX, _virtualY, _virtualWidth, _virtualHeight, SWP_SHOWWINDOW);
        }
    }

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

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.RightButton == MouseButtonState.Pressed)
        {
            CancelCapture();
            return;
        }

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

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isSelecting)
        {
            return;
        }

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

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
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

        if (_screenBitmap != null && width > 6 && height > 6)
        {
            try
            {
                // Converte coordenadas WPF (DIPs) para pixels físicos reais da tela (PerMonitorV2 safe)
                System.Windows.Point topLeftPhys = PointToScreen(new System.Windows.Point(left, top));
                System.Windows.Point bottomRightPhys = PointToScreen(new System.Windows.Point(left + width, top + height));

                int cropX = Math.Clamp((int)Math.Round(topLeftPhys.X) - _virtualX, 0, _screenBitmap.Width);
                int cropY = Math.Clamp((int)Math.Round(topLeftPhys.Y) - _virtualY, 0, _screenBitmap.Height);
                int cropRight = Math.Clamp((int)Math.Round(bottomRightPhys.X) - _virtualX, 0, _screenBitmap.Width);
                int cropBottom = Math.Clamp((int)Math.Round(bottomRightPhys.Y) - _virtualY, 0, _screenBitmap.Height);

                int cropWidth = cropRight - cropX;
                int cropHeight = cropBottom - cropY;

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

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelCapture();
        }
    }

    private void CancelCapture()
    {
        _isSelecting = false;
        Mouse.Capture(null);
        CapturedBitmap = null;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        FrozenScreenImage.Source = null;
        _screenBitmap?.Dispose();
        _screenBitmap = null;
        base.OnClosed(e);
    }
}
