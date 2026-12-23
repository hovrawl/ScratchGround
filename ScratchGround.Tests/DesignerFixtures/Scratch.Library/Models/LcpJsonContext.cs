using System.Text.Json.Serialization;

namespace Scratch.Library.Models;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(LcpLicense))]
[JsonSerializable(typeof(List<Book>))]
[JsonSerializable(typeof(List<Services.StoredBook>))]
internal partial class LcpJsonContext : JsonSerializerContext
{
}