using System.Text.Json.Serialization;

namespace Scratch.Library.Models;

public class ContentKeyInfo
{
    public string Algorithm { get; set; } = "";
    [JsonPropertyName("encrypted_value")]
    public string EncryptedValue { get; set; } = "";
}