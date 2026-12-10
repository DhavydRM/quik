using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using QuickTV.Models;

namespace QuickTV.Services;

public static class CredentialParser
{
    private static readonly HashSet<string> IgnoredFallbackWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "teamviewer", "anydesk", "conexao", "computador", "ajuda", "suporte", "acesso", "remoto",
        "permitir", "cancelar", "parceiro", "sessao", "controle", "pronto", "conectar",
        "status", "offline", "online", "atualizar", "copiar", "fechar", "senha",
        "password", "temporaria", "pessoal", "atual", "reuniao", "meeting", "partner",
        "session", "control", "ready", "connect", "your", "file", "transfer", "arquivos",
        "posto", "trabalho", "endereco", "address", "desk", "this", "este"
    };

    public static RemoteCredentials Parse(string rawText)
    {
        RemoteCredentials credentials = new RemoteCredentials
        {
            RawText = rawText
        };

        if (string.IsNullOrWhiteSpace(rawText))
        {
            return credentials;
        }

        string[] lines = rawText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = lines[i].Trim();
        }

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];

            if (string.IsNullOrEmpty(credentials.Id))
            {
                Match idMatch = Regex.Match(
                    line,
                    @"(?:Sua\s+ID|Seu\s+ID|Your\s+ID|ID\s+do\s+parceiro|Partner\s+ID|Este\s+posto\s+de\s+trabalho|This\s+Desk|Seu\s+endere[cç]o|Endere[cç]o|Your\s+Address|Address|\bID\b)[\s:=]*([0-9OoIl|\s\.\-]{9,18})",
                    RegexOptions.IgnoreCase);

                if (idMatch.Success && !string.IsNullOrWhiteSpace(idMatch.Groups[1].Value))
                {
                    string digits = NormalizeIdDigits(idMatch.Groups[1].Value);
                    if (digits.Length >= 9 && digits.Length <= 11)
                    {
                        credentials.Id = digits;
                    }
                }
                else if (Regex.IsMatch(
                             line,
                             @"^(?:Sua\s+ID|Seu\s+ID|Your\s+ID|ID\s+do\s+parceiro|Partner\s+ID|Este\s+posto\s+de\s+trabalho|This\s+Desk|Seu\s+endere[cç]o|Endere[cç]o|Your\s+Address|Address|ID)[\s:=]*$",
                             RegexOptions.IgnoreCase) &&
                         i + 1 < lines.Length)
                {
                    string digits = NormalizeIdDigits(lines[i + 1]);
                    if (digits.Length >= 9 && digits.Length <= 11)
                    {
                        credentials.Id = digits;
                    }
                }
            }

            if (string.IsNullOrEmpty(credentials.Password))
            {
                Match passMatch = Regex.Match(
                    line,
                    @"\b(?:Senha|Password|Pass)(?:\s+(?:tempor[aá]ria|pessoal|atual|aleat[oó]ria|temporary|personal))?[\s:=]*([a-zA-Z0-9\-_@#!|/\\\[\]]{4,14})",
                    RegexOptions.IgnoreCase);

                if (passMatch.Success && !string.IsNullOrWhiteSpace(passMatch.Groups[1].Value))
                {
                    string candidate = passMatch.Groups[1].Value.Trim();
                    if (!IgnoredFallbackWords.Contains(candidate))
                    {
                        credentials.Password = SanitizePassword(candidate);
                    }
                }
                else if (Regex.IsMatch(
                             line,
                             @"^(?:Senha|Password|Pass)(?:\s+(?:tempor[aá]ria|pessoal|atual|aleat[oó]ria|temporary|personal))?[\s:=]*$",
                             RegexOptions.IgnoreCase) &&
                         i + 1 < lines.Length)
                {
                    string candidate = Regex.Replace(lines[i + 1].Trim(), @"[^a-zA-Z0-9\-_@#!|/\\\[\]]", "");
                    if (candidate.Length >= 4 && candidate.Length <= 14 && !IgnoredFallbackWords.Contains(candidate))
                    {
                        credentials.Password = SanitizePassword(candidate);
                    }
                }
            }
        }

        // Fallback para ID (9 a 10 dígitos com espaços, pontos ou hífens)
        if (string.IsNullOrEmpty(credentials.Id))
        {
            foreach (Match match in Regex.Matches(rawText, @"\b(?:\d[\s\.\-]*){9,11}\b"))
            {
                string digits = Regex.Replace(match.Value, @"\D", "");
                if (digits.Length >= 9 && digits.Length <= 10)
                {
                    credentials.Id = digits;
                    break;
                }
            }
        }

        // Fallback para senha
        if (string.IsNullOrEmpty(credentials.Password))
        {
            foreach (string line in lines)
            {
                foreach (Match match in Regex.Matches(line, @"\b[a-zA-Z0-9|!]{4,10}\b"))
                {
                    string value = match.Value;
                    if (value != credentials.Id && !Regex.IsMatch(value, @"^\d{9,}$"))
                    {
                        if (!IgnoredFallbackWords.Contains(value))
                        {
                            credentials.Password = SanitizePassword(value);
                            break;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(credentials.Password))
                {
                    break;
                }
            }
        }

        return credentials;
    }

    private static string NormalizeIdDigits(string text)
    {
        string normalized = text
            .Replace('O', '0')
            .Replace('o', '0')
            .Replace('I', '1')
            .Replace('l', '1')
            .Replace('|', '1');
        return Regex.Replace(normalized, @"\D", "");
    }

    public static string SanitizePassword(string password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            return string.Empty;
        }

        password = password.Trim(' ', ':', '-', '.', ';', ',');
        password = password.Replace('|', '1')
            .Replace('!', '1')
            .Replace('/', '1')
            .Replace('\\', '1')
            .Replace(']', '1')
            .Replace('[', '1');

        char[] chars = password.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            switch (chars[i])
            {
                case 'I':
                    chars[i] = '1';
                    break;
                case 'l':
                {
                    bool hasPrevDigit = i > 0 && char.IsDigit(chars[i - 1]);
                    bool hasNextDigit = i + 1 < chars.Length && char.IsDigit(chars[i + 1]);
                    if (hasPrevDigit || hasNextDigit || password.Length <= 8)
                    {
                        chars[i] = '1';
                    }
                    break;
                }
                case 'i':
                {
                    bool hasPrevDigit = i > 0 && char.IsDigit(chars[i - 1]);
                    bool hasNextDigit = i + 1 < chars.Length && char.IsDigit(chars[i + 1]);
                    if (hasPrevDigit && hasNextDigit)
                    {
                        chars[i] = '1';
                    }
                    break;
                }
            }
        }

        return new string(chars);
    }
}
