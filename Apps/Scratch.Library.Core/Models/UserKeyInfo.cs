using System.Text.Json.Serialization;

namespace Scratch.Library.Models;

public class UserKeyInfo
{
    public string Algorithm { get; set; } = "";
    [JsonPropertyName("key_check")]
    public string KeyCheck { get; set; } = "";
    public string? Value { get; set; }
    [JsonPropertyName("hex_value")]
    public string? HexValue { get; set; }
    [JsonPropertyName("text_hint")]
    public string TextHint { get; set; } = "";
}