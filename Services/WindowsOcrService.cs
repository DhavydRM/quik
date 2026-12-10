using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace QuickTV.Services;

public class WindowsOcrService
{
    private OcrEngine? _engine;

    public WindowsOcrService()
    {
        try
        {
            _engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (_engine == null)
            {
                Language language = new Language("pt-BR");
                if (OcrEngine.IsLanguageSupported(language))
                {
                    _engine = OcrEngine.TryCreateFromLanguage(language);
                }
            }
        }
        catch (Exception)
        {
        }
    }

    public async Task<string> RecognizeBitmapAsync(Bitmap originalBitmap)
    {
        if (_engine == null)
        {
            return string.Empty;
        }

        Bitmap processedBitmap = originalBitmap;
        bool wasRescaled = false;

        if (originalBitmap.Width < 1200 && originalBitmap.Height < 1200)
        {
            int width = originalBitmap.Width * 2;
            int height = originalBitmap.Height * 2;
            Bitmap scaled = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(scaled))
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.SmoothingMode = SmoothingMode.HighQuality;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(originalBitmap, 0, 0, width, height);
            }
            processedBitmap = scaled;
            wasRescaled = true;
        }

        try
        {
            using MemoryStream memoryStream = new MemoryStream();
            processedBitmap.Save(memoryStream, ImageFormat.Bmp);
            byte[] bytes = memoryStream.ToArray();

            using InMemoryRandomAccessStream ras = new InMemoryRandomAccessStream();
            using DataWriter writer = new DataWriter(ras.GetOutputStreamAt(0uL));
            writer.WriteBytes(bytes);
            await writer.StoreAsync();
            await writer.FlushAsync();

            BitmapDecoder decoder = await BitmapDecoder.CreateAsync(ras);
            SoftwareBitmap softwareBitmap = await decoder.GetSoftwareBitmapAsync();
            OcrResult result = await _engine.RecognizeAsync(softwareBitmap);
            return result.Text;
        }
        finally
        {
            if (wasRescaled)
            {
                processedBitmap.Dispose();
            }
        }
    }
}
