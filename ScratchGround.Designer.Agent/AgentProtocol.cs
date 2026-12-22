using System.Text.Json.Serialization;

namespace ScratchGround.Designer.Agent;

/// <summary>
/// One JSON message on the agent's socket, either way. <see cref="Type"/> says which:
/// <list type="bullet">
/// <item><c>hello</c> (client): <see cref="Token"/>. The agent answers <c>welcome</c> with <see cref="Project"/>,
/// <see cref="ProjectFile"/> and every file's path and ID in <see cref="Files"/>, or <c>error</c> and closes.</item>
/// <item><c>read</c> (client): <see cref="Paths"/>. Answer <c>files</c> with each file's text.</item>
/// <item><c>write</c> (client): <see cref="Path"/>, <see cref="Text"/> and <see cref="BaseId"/>, the ID the client
/// last saw (null for a new file). Answer <c>written</c> with the new ID, or <c>error</c> with code
/// <c>conflict</c> when the file on disk isn't that version.</item>
/// <item><c>delete</c> (client): <see cref="Path"/> and <see cref="BaseId"/>. Answer <c>deleted</c> or
/// <c>error</c>.</item>
/// <item><c>changed</c> (agent): files changed on disk, with their new IDs (null when deleted).</item>
/// <item><c>ping</c> / <c>pong</c>: keeps the socket open through proxies and tunnels.</item>
/// </list>
/// A request's <see cref="Id"/> comes back on its answer. File IDs are Git blob IDs.
/// </summary>
internal sealed record AgentMessage
{
    public required string Type { get; init; }

    public int? Id { get; init; }

    public string? Token { get; init; }

    public string? Project { get; init; }

    public string? ProjectFile { get; init; }

    public string[]? Paths { get; init; }

    public string? Path { get; init; }

    public string? Text { get; init; }

    public string? BaseId { get; init; }

    public AgentFile[]? Files { get; init; }

    public string? Code { get; init; }

    public string? Message { get; init; }
}

/// <summary>A file in a message: its project-relative path (forward slashes), its ID (null when deleted) and, in
/// <c>files</c> answers, its text.</summary>
internal sealed record AgentFile(string Path, string? FileId, string? Text = null);

[JsonSerializable(typeof(AgentMessage))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
internal sealed partial class AgentJson : JsonSerializerContext;
