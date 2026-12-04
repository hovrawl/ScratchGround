using System.Text.Json.Serialization;

namespace Scratch.Library.Models;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(LcpLicense))]
internal partial class LcpJsonContext : JsonSerializerContext
{
}