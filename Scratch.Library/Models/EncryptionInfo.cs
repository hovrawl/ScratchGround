using System.Text.Json.Serialization;

namespace Scratch.Library.Models;

public class EncryptionInfo
{
    public string Profile { get; set; } = "";
    [JsonPropertyName("content_key")]
    public ContentKeyInfo? ContentKey { get; set; }
    [JsonPropertyName("user_key")]
    public UserKeyInfo? UserKey { get; set; }
}