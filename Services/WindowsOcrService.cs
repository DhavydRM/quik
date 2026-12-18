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

// Serviço que transforma a imagem recortada da tela em texto usando o OCR do próprio Windows
public class WindowsOcrService
{
    private readonly OcrEngine? _engine;

    // Indica se o motor de OCR do Windows conseguiu iniciar
    public bool IsAvailable => _engine != null;

    // Inicializa o OCR tentando o idioma do usuário, pt-BR, en-US ou qualquer idioma disponível
    public WindowsOcrService()
    {
        try
        {
            _engine = OcrEngine.TryCreateFromUserProfileLanguages();

            // Se não achou pelo perfil do usuário, tenta pt-BR e en-US
            if (_engine == null)
            {
                string[] fallbackLangs = { "pt-BR", "en-US" };

                // Percorre os idiomas de fallback até encontrar um suportado
                foreach (string tag in fallbackLangs)
                {
                    Language language = new Language(tag);

                    // Verifica se o idioma está instalado no Windows
                    if (OcrEngine.IsLanguageSupported(language))
                    {
                        _engine = OcrEngine.TryCreateFromLanguage(language);

                        // Se conseguiu criar o motor OCR, para a busca
                        if (_engine != null)
                        {
                            break;
                        }
                    }
                }
            }

            // Se ainda não iniciou, pega o primeiro idioma de OCR disponível no PC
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

    // Lê o texto da imagem fazendo até 3 tentativas (normal, alto contraste e cores invertidas)
    public async Task<string> RecognizeBitmapAsync(Bitmap originalBitmap)
    {
        // Se o OCR não está disponível, retorna texto vazio
        if (_engine == null)
        {
            return string.Empty;
        }

        bool isDarkBackground = EstimateIsDarkBackground(originalBitmap);

        // Tentativa 1: amplia a imagem, coloca borda branca e inverte se for fundo escuro
        string pass1Text;
        using (Bitmap pass1Bitmap = PrepareBitmap(originalBitmap, grayscaleHighContrast: false, invert: isDarkBackground))
        {
            pass1Text = await RunOcrAsync(pass1Bitmap);
        }

        // Se já encontrou ID e senha na primeira tentativa, retorna direto
        RemoteCredentials pass1Creds = CredentialParser.Parse(pass1Text);
        if (!string.IsNullOrEmpty(pass1Creds.Id) && !string.IsNullOrEmpty(pass1Creds.Password))
        {
            return pass1Text;
        }

        // Tentativa 2: converte para cinza com alto contraste
        string pass2Text;
        using (Bitmap pass2Bitmap = PrepareBitmap(originalBitmap, grayscaleHighContrast: true, invert: isDarkBackground))
        {
            pass2Text = await RunOcrAsync(pass2Bitmap);
        }

        string bestText = PickBetterOcrText(pass1Text, pass2Text);

        // Se já encontrou ID e senha entre as duas tentativas, retorna o melhor
        RemoteCredentials bestCreds = CredentialParser.Parse(bestText);
        if (!string.IsNullOrEmpty(bestCreds.Id) && !string.IsNullOrEmpty(bestCreds.Password))
        {
            return bestText;
        }

        // Tentativa 3: testa com a polaridade oposta (caso o fundo seja misto claro/escuro)
        string pass3Text;
        using (Bitmap pass3Bitmap = PrepareBitmap(originalBitmap, grayscaleHighContrast: true, invert: !isDarkBackground))
        {
            pass3Text = await RunOcrAsync(pass3Bitmap);
        }

        return PickBetterOcrText(bestText, pass3Text);
    }

    // Lê todo o texto da imagem sem fazer nenhum parse de credenciais (usado na cópia rápida Ctrl+Shift+C)
    public async Task<string> RecognizeRawTextAsync(Bitmap originalBitmap)
    {
        // Se o OCR não está disponível, retorna texto vazio
        if (_engine == null)
        {
            return string.Empty;
        }

        bool isDarkBackground = EstimateIsDarkBackground(originalBitmap);

        // Tentativa 1: amplia a imagem, coloca borda branca e inverte se for fundo escuro
        string pass1Text;
        using (Bitmap pass1Bitmap = PrepareBitmap(originalBitmap, grayscaleHighContrast: false, invert: isDarkBackground))
        {
            pass1Text = await RunOcrAsync(pass1Bitmap);
        }

        // Tentativa 2: testa em escala de cinza com alto contraste para melhorar textos apagados
        string pass2Text;
        using (Bitmap pass2Bitmap = PrepareBitmap(originalBitmap, grayscaleHighContrast: true, invert: isDarkBackground))
        {
            pass2Text = await RunOcrAsync(pass2Bitmap);
        }

        // Escolhe entre as duas primeiras passagens a que leu mais caracteres legíveis
        string bestText = CountReadableChars(pass2Text) > CountReadableChars(pass1Text)
            ? pass2Text
            : pass1Text;

        // Se nenhuma das duas primeiras leituras capturou texto, tenta com a polaridade oposta
        if (string.IsNullOrWhiteSpace(bestText))
        {
            string pass3Text;
            using (Bitmap pass3Bitmap = PrepareBitmap(originalBitmap, grayscaleHighContrast: true, invert: !isDarkBackground))
            {
                pass3Text = await RunOcrAsync(pass3Bitmap);
            }

            if (CountReadableChars(pass3Text) > CountReadableChars(bestText))
            {
                bestText = pass3Text;
            }
        }

        return bestText;
    }

    // Conta quantas letras e números existem no texto lido para escolher a melhor passagem de OCR puro
    private static int CountReadableChars(string text)
    {
        // Se o texto estiver vazio, retorna zero
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        int count = 0;

        // Percorre cada caractere somando apenas letras e dígitos
        foreach (char ch in text)
        {
            if (char.IsLetterOrDigit(ch))
            {
                count++;
            }
        }

        return count;
    }

    // Compara dois textos lidos e devolve o que teve maior pontuação
    private static string PickBetterOcrText(string candidateA, string candidateB)
    {
        int scoreA = ScoreText(candidateA);
        int scoreB = ScoreText(candidateB);
        return scoreB > scoreA ? candidateB : candidateA;
    }

    // Dá uma nota ao texto lido (vale mais se achou ID e senha)
    private static int ScoreText(string text)
    {
        // Se o texto veio vazio, nota zero
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        RemoteCredentials creds = CredentialParser.Parse(text);
        int score = Math.Min(text.Trim().Length, 50);

        // Soma +1000 pontos se encontrou um ID
        if (!string.IsNullOrEmpty(creds.Id))
        {
            score += 1000;
        }

        // Soma +500 pontos se encontrou uma senha
        if (!string.IsNullOrEmpty(creds.Password))
        {
            score += 500;
        }

        return score;
    }

    // Verifica se a imagem tem fundo escuro (Dark Mode) medindo o brilho médio de vários pontos
    private static bool EstimateIsDarkBackground(Bitmap bitmap)
    {
        int stepX = Math.Max(1, bitmap.Width / 24);
        int stepY = Math.Max(1, bitmap.Height / 24);
        long totalLuma = 0;
        int samples = 0;

        // Percorre a imagem em grade somando o brilho dos pixels
        for (int y = 0; y < bitmap.Height; y += stepY)
        {
            for (int x = 0; x < bitmap.Width; x += stepX)
            {
                Color c = bitmap.GetPixel(x, y);
                totalLuma += (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
                samples++;
            }
        }

        // Se não conseguiu amostrar nenhum pixel, assume fundo claro
        if (samples == 0)
        {
            return false;
        }

        double avgLuma = (double)totalLuma / samples;
        return avgLuma < 115.0;
    }

    // Amplia a imagem, adiciona margem branca nas bordas e aplica filtros de cor/contraste
    private static Bitmap PrepareBitmap(Bitmap source, bool grayscaleHighContrast, bool invert)
    {
        int maxDim = (int)OcrEngine.MaxImageDimension;
        const int padding = 28;

        double scale = 1.0;

        // Imagens pequenas são ampliadas em 3x; médias em 2x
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

        // Se passou do tamanho máximo aceito pelo OCR do Windows, reduz proporcionalmente
        if (scaledWidth > maxAllowed || scaledHeight > maxAllowed)
        {
            double fitScale = Math.Min((double)maxAllowed / scaledWidth, (double)maxAllowed / scaledHeight);
            scaledWidth = Math.Max(1, (int)Math.Round(scaledWidth * fitScale));
            scaledHeight = Math.Max(1, (int)Math.Round(scaledHeight * fitScale));
        }

        // Cria o novo bitmap com fundo branco e desenha a imagem ampliada com qualidade alta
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

        // Se não precisa de filtro de contraste nem inversão, desenha direto e retorna
        if (!grayscaleHighContrast && !invert)
        {
            g.DrawImage(source, destRect);
            return result;
        }

        // Aplica o filtro de cor (contraste e/ou inversão) ao desenhar a imagem
        using ImageAttributes attrs = new ImageAttributes();
        attrs.SetColorMatrix(BuildColorMatrix(grayscaleHighContrast, invert));
        g.DrawImage(source, destRect, 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attrs);
        return result;
    }

    // Monta o filtro de cor (cinza + alto contraste ou apenas inversão de cores)
    private static ColorMatrix BuildColorMatrix(bool grayscaleHighContrast, bool invert)
    {
        // Se pediu alto contraste em escala de cinza, aplica a matriz de contraste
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

        // Caso contrário, faz apenas a inversão simples de cores (escuro <-> claro)
        return new ColorMatrix(new[]
        {
            new[] { -1f, 0f, 0f, 0f, 0f },
            new[] { 0f, -1f, 0f, 0f, 0f },
            new[] { 0f, 0f, -1f, 0f, 0f },
            new[] { 0f, 0f, 0f, 1f, 0f },
            new[] { 1f, 1f, 1f, 0f, 1f }
        });
    }

    // Envia a imagem preparada para o OCR do Windows e devolve o texto mantendo as quebras de linha
    private async Task<string> RunOcrAsync(Bitmap bitmap)
    {
        // Converte o bitmap em bytes BMP na memória
        using MemoryStream memoryStream = new MemoryStream();
        bitmap.Save(memoryStream, ImageFormat.Bmp);
        byte[] bytes = memoryStream.ToArray();

        // Carrega os bytes no stream do Windows Runtime para o decodificador ler
        using InMemoryRandomAccessStream ras = new InMemoryRandomAccessStream();
        using (DataWriter writer = new DataWriter(ras.GetOutputStreamAt(0uL)))
        {
            writer.WriteBytes(bytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
        }

        // Decodifica a imagem e executa o reconhecimento de texto pelo motor OCR do Windows
        ras.Seek(0);
        BitmapDecoder decoder = await BitmapDecoder.CreateAsync(ras);
        using SoftwareBitmap softwareBitmap = await decoder.GetSoftwareBitmapAsync();
        OcrResult result = await _engine!.RecognizeAsync(softwareBitmap);

        // Se o OCR retornou linhas separadas, junta mantendo uma linha por vez
        if (result.Lines != null && result.Lines.Count > 0)
        {
            return string.Join(Environment.NewLine, result.Lines.Select(l => l.Text));
        }

        return result.Text ?? string.Empty;
    }
}
