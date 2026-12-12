namespace QuickTV.Models;

// Guarda o ID, a senha e o texto bruto encontrados pelo OCR
public class RemoteCredentials
{
    public string? Id { get; set; }

    public string? Password { get; set; }

    public string RawText { get; set; } = string.Empty;

    // Retorna true se encontrou pelo menos um ID ou uma senha
    public bool HasCredentials => !string.IsNullOrEmpty(Id) || !string.IsNullOrEmpty(Password);

    // Monta o texto que será copiado para a área de transferência
    public string GetClipboardText()
    {
        // Se tem ID e senha, copia os dois juntos
        if (!string.IsNullOrEmpty(Id) && !string.IsNullOrEmpty(Password))
        {
            return Id + "  " + Password;
        }

        // Se tem só o ID, copia o ID
        if (!string.IsNullOrEmpty(Id))
        {
            return Id;
        }

        // Se tem só a senha, copia a senha
        if (!string.IsNullOrEmpty(Password))
        {
            return Password;
        }

        // Se não achou credenciais, copia o texto bruto limpo
        return RawText.Trim();
    }
}
