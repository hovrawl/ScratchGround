namespace Scratch.Library.Models;

public class LcpLicense
{
    public string Id { get; set; } = "";
    public string Issued { get; set; } = "";
    public string Provider { get; set; } = "";
    public EncryptionInfo? Encryption { get; set; }
    public List<LinkItem>? Links { get; set; }
}