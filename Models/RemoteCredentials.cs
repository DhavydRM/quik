namespace QuickTV.Models;

public class RemoteCredentials
{
    public string? Id { get; set; }

    public string? Password { get; set; }

    public string RawText { get; set; } = string.Empty;

    public bool HasCredentials => !string.IsNullOrEmpty(Id) || !string.IsNullOrEmpty(Password);

    public string GetClipboardText()
    {
        if (!string.IsNullOrEmpty(Id) && !string.IsNullOrEmpty(Password))
        {
            return Id + "  " + Password;
        }
        if (!string.IsNullOrEmpty(Id))
        {
            return Id;
        }
        if (!string.IsNullOrEmpty(Password))
        {
            return Password;
        }
        return RawText.Trim();
    }
}
