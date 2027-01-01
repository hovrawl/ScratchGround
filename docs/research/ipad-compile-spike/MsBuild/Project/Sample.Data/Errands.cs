using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sample;

public sealed record Errand(string Name, string Place, bool Done);

/// <summary>A source generator writes the reading and writing of this list when the project is compiled.</summary>
[JsonSerializable(typeof(List<Errand>))]
internal sealed partial class ErrandJson : JsonSerializerContext;

public static class Errands
{
    public static List<Errand> First() =>
    [
        new("Collect the parcel", "Post office", false),
        new("Lemons and bread", "Market", true),
        new("Book the ferry", "Online", false),
    ];

    public static string Write(List<Errand> errands) => JsonSerializer.Serialize(errands, ErrandJson.Default.ListErrand);
    public static List<Errand> Read(string json) => JsonSerializer.Deserialize(json, ErrandJson.Default.ListErrand) ?? [];
}
