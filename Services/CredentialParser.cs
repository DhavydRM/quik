using System;
using System.Text.RegularExpressions;
using QuickTV.Models;

namespace QuickTV.Services;

public static class CredentialParser
{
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

            Match idMatch = Regex.Match(line, "(?:Sua\\s+ID|Your\\s+ID|\\bID\\b)[\\s:=]*([0-9\\s]{9,13})", RegexOptions.IgnoreCase);
            if (idMatch.Success && !string.IsNullOrWhiteSpace(idMatch.Groups[1].Value))
            {
                string digits = Regex.Replace(idMatch.Groups[1].Value, "\\D", "");
                if (digits.Length >= 9 && digits.Length <= 11)
                {
                    credentials.Id = digits;
                }
            }
            else if (Regex.IsMatch(line, "^(?:Sua\\s+ID|Your\\s+ID|ID)[\\s:=]*$", RegexOptions.IgnoreCase) && i + 1 < lines.Length)
            {
                string digits = Regex.Replace(lines[i + 1], "\\D", "");
                if (digits.Length >= 9 && digits.Length <= 11)
                {
                    credentials.Id = digits;
                }
            }

            Match passMatch = Regex.Match(line, "\\b(?:Senha|Password|Pass)[\\s:=]*([a-zA-Z0-9\\-_@#!|/\\\\\\[\\]]{4,14})", RegexOptions.IgnoreCase);
            if (passMatch.Success && !string.IsNullOrWhiteSpace(passMatch.Groups[1].Value))
            {
                string candidate = passMatch.Groups[1].Value.Trim();
                if (!candidate.Equals("senha", StringComparison.OrdinalIgnoreCase) &&
                    !candidate.Equals("password", StringComparison.OrdinalIgnoreCase))
                {
                    credentials.Password = SanitizePassword(candidate);
                }
            }
            else if (Regex.IsMatch(line, "^(?:Senha|Password|Pass)[\\s:=]*$", RegexOptions.IgnoreCase) && i + 1 < lines.Length)
            {
                string candidate = Regex.Replace(lines[i + 1].Trim(), "[^a-zA-Z0-9|!/\\\\\\[\\]]", "");
                if (candidate.Length >= 4 && candidate.Length <= 14 &&
                    !candidate.Equals("cancelar", StringComparison.OrdinalIgnoreCase) &&
                    !candidate.Equals("senha", StringComparison.OrdinalIgnoreCase))
                {
                    credentials.Password = SanitizePassword(candidate);
                }
            }
        }

        if (string.IsNullOrEmpty(credentials.Id))
        {
            foreach (Match match in Regex.Matches(rawText, "\\b(?:\\d[\\s\\.]*){9,11}\\b"))
            {
                string digits = Regex.Replace(match.Value, "\\D", "");
                if (digits.Length >= 9 && digits.Length <= 10)
                {
                    credentials.Id = digits;
                    break;
                }
            }
        }

        if (string.IsNullOrEmpty(credentials.Password))
        {
            foreach (string line in lines)
            {
                foreach (Match match in Regex.Matches(line, "\\b[a-zA-Z0-9|!]{4,10}\\b"))
                {
                    string value = match.Value;
                    if (value != credentials.Id && !Regex.IsMatch(value, "^\\d{9,}$"))
                    {
                        string lower = value.ToLowerInvariant();
                        if (lower != "teamviewer" &&
                            lower != "conexao" &&
                            lower != "computador" &&
                            lower != "ajuda" &&
                            lower != "suporte" &&
                            lower != "acesso" &&
                            lower != "remoto" &&
                            lower != "permitir" &&
                            lower != "cancelar")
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
