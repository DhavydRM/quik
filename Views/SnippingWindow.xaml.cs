using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QuickTV.Views;

public partial class SnippingWindow : Window
{
    private System.Windows.Point _startPoint;
    private bool _isSelecting;

    public Bitmap? CapturedBitmap { get; private set; }

    public SnippingWindow()
    {
        InitializeComponent();
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        Loaded += (s, e) =>
        {
            Activate();
            Focus();
        };
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            _isSelecting = true;
            _startPoint = e.GetPosition(this);
            Canvas.SetLeft(SelectionBox, _startPoint.X);
            Canvas.SetTop(SelectionBox, _startPoint.Y);
            SelectionBox.Width = 0.0;
            SelectionBox.Height = 0.0;
            SelectionBox.Visibility = Visibility.Visible;
        }
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_isSelecting)
        {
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
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSelecting)
        {
            return;
        }

        _isSelecting = false;
        System.Windows.Point position = e.GetPosition(this);
        double left = Math.Min(_startPoint.X, position.X);
        double top = Math.Min(_startPoint.Y, position.Y);
        double width = Math.Abs(position.X - _startPoint.X);
        double height = Math.Abs(position.Y - _startPoint.Y);

        int sourceX = (int)(Left + left);
        int sourceY = (int)(Top + top);
        int captureWidth = (int)width;
        int captureHeight = (int)height;

        Hide();
        if (captureWidth > 10 && captureHeight > 10)
        {
            try
            {
                Bitmap bitmap = new Bitmap(captureWidth, captureHeight, PixelFormat.Format32bppArgb);
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(sourceX, sourceY, 0, 0, new System.Drawing.Size(captureWidth, captureHeight), CopyPixelOperation.SourceCopy);
                }
                CapturedBitmap = bitmap;
            }
            catch (Exception)
            {
            }
        }
        Close();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _isSelecting = false;
            CapturedBitmap = null;
            Close();
        }
    }
}
