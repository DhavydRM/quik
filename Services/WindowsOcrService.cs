using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using QuickTV.Models;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace QuickTV.Services;

public class WindowsOcrService
{
    private readonly OcrEngine? _engine;

    public bool IsAvailable => _engine != null;

    public WindowsOcrService()
    {
        try
        {
            _engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (_engine == null)
            {
                string[] fallbackLangs = { "pt-BR", "en-US" };
                foreach (string tag in fallbackLangs)
                {
                    Language language = new Language(tag);
                    if (OcrEngine.IsLanguageSupported(language))
                    {
                        _engine = OcrEngine.TryCreateFromLanguage(language);
                        if (_engine != null)
                        {
                            break;
                        }
                    }
                }
            }

            if (_engine == null)
            {
                Language? firstAvailable = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault();
                if (firstAvailable != null)
                {
                    _engine = OcrEngine.TryCreateFromLanguage(firstAvailable);
                }
            }
        }
        catch (Exception ex)
        {
            App.WriteLog("quicktv_error.log", $"Erro ao inicializar OcrEngine: {ex}");
        }
    }

    public async Task<string> RecognizeBitmapAsync(Bitmap originalBitmap)
    {
        if (_engine == null)
        {
            return string.Empty;
        }

        bool isDarkBackground = EstimateIsDarkBackground(originalBitmap);

        // Passagem 1: reescala adaptativa + padding (e inversão automática se fundo escuro / Dark Mode do Windows 11)
        string pass1Text;
        using (Bitmap pass1Bitmap = PrepareBitmap(originalBitmap, grayscaleHighContrast: false, invert: isDarkBackground))
        {
            pass1Text = await RunOcrAsync(pass1Bitmap);
        }

        RemoteCredentials pass1Creds = CredentialParser.Parse(pass1Text);
        if (!string.IsNullOrEmpty(pass1Creds.Id) && !string.IsNullOrEmpty(pass1Creds.Password))
        {
            return pass1Text;
        }

        // Passagem 2: escala de cinza + aumento de contraste (e inversão se necessário)
        string pass2Text;
        using (Bitmap pass2Bitmap = PrepareBitmap(originalBitmap, grayscaleHighContrast: true, invert: isDarkBackground))
        {
            pass2Text = await RunOcrAsync(pass2Bitmap);
        }

        string bestText = PickBetterOcrText(pass1Text, pass2Text);
        RemoteCredentials bestCreds = CredentialParser.Parse(bestText);
        if (!string.IsNullOrEmpty(bestCreds.Id) && !string.IsNullOrEmpty(bestCreds.Password))
        {
            return bestText;
        }

        // Passagem 3: caso a heurística de fundo escuro/claro tenha falhado (ex: captura mista), tenta a polaridade oposta
        string pass3Text;
        using (Bitmap pass3Bitmap = PrepareBitmap(originalBitmap, grayscaleHighContrast: true, invert: !isDarkBackground))
        {
            pass3Text = await RunOcrAsync(pass3Bitmap);
        }

        return PickBetterOcrText(bestText, pass3Text);
    }

    private static string PickBetterOcrText(string candidateA, string candidateB)
    {
        int scoreA = ScoreText(candidateA);
        int scoreB = ScoreText(candidateB);
        return scoreB > scoreA ? candidateB : candidateA;
    }

    private static int ScoreText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        RemoteCredentials creds = CredentialParser.Parse(text);
        int score = Math.Min(text.Trim().Length, 50);
        if (!string.IsNullOrEmpty(creds.Id))
        {
            score += 1000;
        }
        if (!string.IsNullOrEmpty(creds.Password))
        {
            score += 500;
        }
        return score;
    }

    private static bool EstimateIsDarkBackground(Bitmap bitmap)
    {
        int stepX = Math.Max(1, bitmap.Width / 24);
        int stepY = Math.Max(1, bitmap.Height / 24);
        long totalLuma = 0;
        int samples = 0;

        for (int y = 0; y < bitmap.Height; y += stepY)
        {
            for (int x = 0; x < bitmap.Width; x += stepX)
            {
                Color c = bitmap.GetPixel(x, y);
                totalLuma += (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
                samples++;
            }
        }

        if (samples == 0)
        {
            return false;
        }

        double avgLuma = (double)totalLuma / samples;
        return avgLuma < 115.0;
    }

    private static Bitmap PrepareBitmap(Bitmap source, bool grayscaleHighContrast, bool invert)
    {
        int maxDim = (int)OcrEngine.MaxImageDimension;
        const int padding = 28;

        double scale = 1.0;
        if (source.Width < 450 || source.Height < 140)
        {
            scale = 3.0;
        }
        else if (source.Width < 1200 && source.Height < 1200)
        {
            scale = 2.0;
        }

        int scaledWidth = Math.Max(1, (int)Math.Round(source.Width * scale));
        int scaledHeight = Math.Max(1, (int)Math.Round(source.Height * scale));

        int maxAllowed = Math.Max(64, maxDim - padding * 2);
        if (scaledWidth > maxAllowed || scaledHeight > maxAllowed)
        {
            double fitScale = Math.Min((double)maxAllowed / scaledWidth, (double)maxAllowed / scaledHeight);
            scaledWidth = Math.Max(1, (int)Math.Round(scaledWidth * fitScale));
            scaledHeight = Math.Max(1, (int)Math.Round(scaledHeight * fitScale));
        }

        int finalWidth = scaledWidth + padding * 2;
        int finalHeight = scaledHeight + padding * 2;

        Bitmap result = new Bitmap(finalWidth, finalHeight, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(result);
        g.Clear(Color.White);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;

        Rectangle destRect = new Rectangle(padding, padding, scaledWidth, scaledHeight);

        if (!grayscaleHighContrast && !invert)
        {
            g.DrawImage(source, destRect);
            return result;
        }

        using ImageAttributes attrs = new ImageAttributes();
        attrs.SetColorMatrix(BuildColorMatrix(grayscaleHighContrast, invert));
        g.DrawImage(source, destRect, 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attrs);
        return result;
    }

    private static ColorMatrix BuildColorMatrix(bool grayscaleHighContrast, bool invert)
    {
        if (grayscaleHighContrast)
        {
            float c = invert ? -1.45f : 1.45f;
            float t = invert ? 1.22f : -0.22f;
            float r = 0.299f * c;
            float g = 0.587f * c;
            float b = 0.114f * c;

            return new ColorMatrix(new[]
            {
                new[] { r, r, r, 0f, 0f },
                new[] { g, g, g, 0f, 0f },
                new[] { b, b, b, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { t, t, t, 0f, 1f }
            });
        }

        // Apenas inversão suave para texto claro em fundo escuro
        return new ColorMatrix(new[]
        {
            new[] { -1f, 0f, 0f, 0f, 0f },
            new[] { 0f, -1f, 0f, 0f, 0f },
            new[] { 0f, 0f, -1f, 0f, 0f },
            new[] { 0f, 0f, 0f, 1f, 0f },
            new[] { 1f, 1f, 1f, 0f, 1f }
        });
    }

    private async Task<string> RunOcrAsync(Bitmap bitmap)
    {
        using MemoryStream memoryStream = new MemoryStream();
        bitmap.Save(memoryStream, ImageFormat.Bmp);
        byte[] bytes = memoryStream.ToArray();

        using InMemoryRandomAccessStream ras = new InMemoryRandomAccessStream();
        using (DataWriter writer = new DataWriter(ras.GetOutputStreamAt(0uL)))
        {
            writer.WriteBytes(bytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
        }

        ras.Seek(0);
        BitmapDecoder decoder = await BitmapDecoder.CreateAsync(ras);
        using SoftwareBitmap softwareBitmap = await decoder.GetSoftwareBitmapAsync();
        OcrResult result = await _engine!.RecognizeAsync(softwareBitmap);

        if (result.Lines != null && result.Lines.Count > 0)
        {
            return string.Join(Environment.NewLine, result.Lines.Select(l => l.Text));
        }

        return result.Text ?? string.Empty;
    }
}
