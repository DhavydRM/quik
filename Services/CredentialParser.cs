using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using QuickTV.Models;

namespace QuickTV.Services;

// Analisa o texto lido pelo OCR para encontrar o ID e a senha do TeamViewer ou AnyDesk
public static class CredentialParser
{
    // Palavras comuns da tela dos programas que devem ser ignoradas ao procurar uma senha
    private static readonly HashSet<string> IgnoredFallbackWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "teamviewer", "anydesk", "conexao", "computador", "ajuda", "suporte", "acesso", "remoto",
        "permitir", "cancelar", "parceiro", "sessao", "controle", "pronto", "conectar",
        "status", "offline", "online", "atualizar", "copiar", "fechar", "senha",
        "password", "temporaria", "pessoal", "atual", "reuniao", "meeting", "partner",
        "session", "control", "ready", "connect", "your", "file", "transfer", "arquivos",
        "posto", "trabalho", "endereco", "address", "desk", "this", "este"
    };

    // Extrai ID e senha do texto bruto (primeiro procurando por rótulos e depois por fallback)
    public static RemoteCredentials Parse(string rawText)
    {
        RemoteCredentials credentials = new RemoteCredentials
        {
            RawText = rawText
        };

        // Se o texto veio vazio, retorna vazio sem processar
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return credentials;
        }

        // Quebra o texto em linhas e remove espaços extras das pontas de cada linha
        string[] lines = rawText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = lines[i].Trim();
        }

        // Percorre cada linha procurando rótulos conhecidos de ID e senha
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];

            // Se ainda não achou o ID, tenta localizar por rótulo nesta linha ou na próxima
            if (string.IsNullOrEmpty(credentials.Id))
            {
                Match idMatch = Regex.Match(
                    line,
                    @"(?:Sua\s+ID|Seu\s+ID|Your\s+ID|ID\s+do\s+parceiro|Partner\s+ID|Este\s+posto\s+de\s+trabalho|This\s+Desk|Seu\s+endere[cç]o|Endere[cç]o|Your\s+Address|Address|\bID\b)[\s:=]*([0-9OoIl|\s\.\-]{9,18})",
                    RegexOptions.IgnoreCase);

                // Se encontrou rótulo + número na mesma linha, valida o tamanho (9 a 11 dígitos)
                if (idMatch.Success && !string.IsNullOrWhiteSpace(idMatch.Groups[1].Value))
                {
                    string digits = NormalizeIdDigits(idMatch.Groups[1].Value);
                    if (digits.Length >= 9 && digits.Length <= 11)
                    {
                        credentials.Id = digits;
                    }
                }
                // Se a linha contém apenas o rótulo, tenta ler o número na linha de baixo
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

            // Se ainda não achou a senha, tenta localizar por rótulo nesta linha ou na próxima
            if (string.IsNullOrEmpty(credentials.Password))
            {
                Match passMatch = Regex.Match(
                    line,
                    @"\b(?:Senha|Password|Pass)(?:\s+(?:tempor[aá]ria|pessoal|atual|aleat[oó]ria|temporary|personal))?[\s:=]*([a-zA-Z0-9\-_@#!|/\\\[\]]{4,14})",
                    RegexOptions.IgnoreCase);

                // Se encontrou rótulo + senha na mesma linha, ignora palavras proibidas e sanitiza
                if (passMatch.Success && !string.IsNullOrWhiteSpace(passMatch.Groups[1].Value))
                {
                    string candidate = passMatch.Groups[1].Value.Trim();
                    if (!IgnoredFallbackWords.Contains(candidate))
                    {
                        credentials.Password = SanitizePassword(candidate);
                    }
                }
                // Se a linha contém apenas o rótulo de senha, tenta ler a senha na linha de baixo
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

        // Fallback: se não achou ID por rótulo, procura qualquer sequência de 9 ou 10 dígitos
        if (string.IsNullOrEmpty(credentials.Id))
        {
            // Percorre todos os blocos numéricos encontrados no texto
            foreach (Match match in Regex.Matches(rawText, @"\b(?:\d[\s\.\-]*){9,11}\b"))
            {
                string digits = Regex.Replace(match.Value, @"\D", "");

                // Se tiver 9 ou 10 dígitos, assume que é o ID e para a busca
                if (digits.Length >= 9 && digits.Length <= 10)
                {
                    credentials.Id = digits;
                    break;
                }
            }
        }

        // Fallback: se não achou senha por rótulo, procura uma palavra curta que não seja o ID nem texto da tela
        if (string.IsNullOrEmpty(credentials.Password))
        {
            // Percorre cada linha do texto
            foreach (string line in lines)
            {
                // Percorre cada palavra de 4 a 10 caracteres na linha
                foreach (Match match in Regex.Matches(line, @"\b[a-zA-Z0-9|!]{4,10}\b"))
                {
                    string value = match.Value;

                    // Valida que não é igual ao ID e não é um número gigante
                    if (value != credentials.Id && !Regex.IsMatch(value, @"^\d{9,}$"))
                    {
                        // Se não estiver na lista de palavras ignoradas, usa como senha
                        if (!IgnoredFallbackWords.Contains(value))
                        {
                            credentials.Password = SanitizePassword(value);
                            break;
                        }
                    }
                }

                // Se já encontrou a senha, para de procurar nas próximas linhas
                if (!string.IsNullOrEmpty(credentials.Password))
                {
                    break;
                }
            }
        }

        return credentials;
    }

    // Troca letras que o OCR confunde com números (O->0, I/l/|->1) e remove tudo que não for dígito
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

    // Limpa pontuações nas pontas e corrige símbolos/letras que o OCR confunde com o número 1
    public static string SanitizePassword(string password)
    {
        // Se a senha veio vazia, retorna string vazia
        if (string.IsNullOrWhiteSpace(password))
        {
            return string.Empty;
        }

        // Remove pontuação solta nas pontas e troca símbolos parecidos com '1'
        password = password.Trim(' ', ':', '-', '.', ';', ',');
        password = password.Replace('|', '1')
            .Replace('!', '1')
            .Replace('/', '1')
            .Replace('\\', '1')
            .Replace(']', '1')
            .Replace('[', '1');

        char[] chars = password.ToCharArray();

        // Percorre cada caractere da senha corrigindo I, l e i quando parecem ser o número 1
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

                    // Se o 'l' está perto de um número ou a senha é curta, troca por 1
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

                    // Se o 'i' está entre dois números, troca por 1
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
