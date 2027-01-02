using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace IpadCompile;

/// <summary>
/// Follows one branch: asks GitHub whether it moved, and fetches only the files whose content changed. This is how an
/// agent's work gets to the iPad: the agent pushes, nothing else has to be running.
/// </summary>
/// <param name="api">https://api.github.com, or something that answers like it.</param>
/// <param name="wants">Which files to hold.</param>
public sealed class GitHubSource(HttpClient http, string api, string repository, string branch, Func<string, bool> wants, string? token = null)
{
    private readonly Dictionary<string, string> blobs = new(StringComparer.Ordinal);
    private EntityTagHeaderValue? tag;

    /// <summary>The commit the workspace holds.</summary>
    public string Commit { get; private set; } = "";

    /// <returns>How many files changed; null when the branch hasn't moved. Throws when the network does; ask again.</returns>
    public async Task<int?> PullAsync(Workspace workspace)
    {
        using HttpResponseMessage head = await GetAsync($"{api}/repos/{repository}/commits/{branch}", "application/vnd.github.sha", tag);
        if (head.StatusCode == HttpStatusCode.NotModified)
        {
            return null;
        }

        string commit = (await Checked(head).Content.ReadAsStringAsync()).Trim();
        if (commit == Commit)
        {
            tag = head.Headers.ETag;
            return null;
        }

        using HttpResponseMessage listing = await GetAsync($"{api}/repos/{repository}/git/trees/{commit}?recursive=1", "application/vnd.github+json");
        using JsonDocument tree = JsonDocument.Parse(await Checked(listing).Content.ReadAsStringAsync());
        if (tree.RootElement.GetProperty("truncated").GetBoolean())
        {
            throw new InvalidOperationException("The repository has more files than GitHub lists in one answer.");
        }

        var now = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonElement entry in tree.RootElement.GetProperty("tree").EnumerateArray())
        {
            string path = entry.GetProperty("path").GetString()!;
            if (entry.GetProperty("type").GetString() == "blob" && wants(path))
            {
                now[path] = entry.GetProperty("sha").GetString()!;
            }
        }

        string[] changed = now.Where(file => blobs.GetValueOrDefault(file.Key) != file.Value).Select(file => file.Key).ToArray();
        string[] gone = blobs.Keys.Where(path => !now.ContainsKey(path)).ToArray();
        foreach (string[] some in changed.Chunk(16))
        {
            string[] texts = await Task.WhenAll(some.Select(async path =>
            {
                using HttpResponseMessage blob = await GetAsync($"{api}/repos/{repository}/git/blobs/{now[path]}", "application/vnd.github.raw+json");
                return await Checked(blob).Content.ReadAsStringAsync();
            }));
            for (int i = 0; i < some.Length; i++)
            {
                workspace.Set(some[i], texts[i].TrimStart('\uFEFF'));
                blobs[some[i]] = now[some[i]];
            }
        }

        foreach (string path in gone)
        {
            workspace.Set(path, null);
            blobs.Remove(path);
        }

        Commit = commit;
        tag = head.Headers.ETag; // only now: a pull that failed half way has to be asked for again
        return changed.Length + gone.Length;
    }

    private async Task<HttpResponseMessage> GetAsync(string address, string accept, EntityTagHeaderValue? unless = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Accept.ParseAdd(accept);
        request.Headers.TryAddWithoutValidation("User-Agent", "ipad-compile-spike");
        if (token is not null)
        {
            request.Headers.Authorization = new("Bearer", token);
        }

        if (unless is not null)
        {
            request.Headers.IfNoneMatch.Add(unless);
        }

        return await http.SendAsync(request);
    }

    private static HttpResponseMessage Checked(HttpResponseMessage answer) => answer.IsSuccessStatusCode
        ? answer
        : throw new HttpRequestException($"GitHub answered {(int)answer.StatusCode} to {answer.RequestMessage?.RequestUri?.AbsolutePath}");
}

/// <summary>What goes back to the agent after each of its commits: enough to fix a mistake without a machine.</summary>
public sealed record BuildReport(
    string Commit, string Device, bool Succeeded, double PullMilliseconds, double BuildMilliseconds, int FilesChanged,
    Problem[] Problems, string? Threw);

[System.Text.Json.Serialization.JsonSerializable(typeof(BuildReport))]
public sealed partial class ReportJson : System.Text.Json.Serialization.JsonSerializerContext;
