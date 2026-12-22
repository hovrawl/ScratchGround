using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace ScratchGround.Designer.Web.GitHub;

/// <summary>
/// The few GitHub REST calls the browser Designer needs: the signed-in user, their repositories and branches, a
/// branch's tree and file contents, and the Git data calls that make a commit (blobs, a tree, a commit, a branch
/// update). Calls go straight from the browser to api.github.com with the person's own token.
/// </summary>
internal sealed class GitHubApi(string token) : IDisposable
{
    private readonly HttpClient http = CreateClient(token);

    internal Task<GitHubUser> UserAsync() => Get("user", GitHubJson.Default.GitHubUser);

    /// <summary>Repositories the token can reach, most recently pushed first (up to 300).</summary>
    internal async Task<IReadOnlyList<GitHubRepository>> RepositoriesAsync()
    {
        var all = new List<GitHubRepository>();
        for (int page = 1; page <= 3; page++)
        {
            GitHubRepository[] batch = await Get(
                $"user/repos?per_page=100&page={page}&sort=pushed&affiliation=owner,collaborator,organization_member",
                GitHubJson.Default.GitHubRepositoryArray);
            all.AddRange(batch);
            if (batch.Length < 100)
            {
                break;
            }
        }

        return all;
    }

    internal async Task<IReadOnlyList<GitHubBranch>> BranchesAsync(string fullName) =>
        await Get($"repos/{fullName}/branches?per_page=100", GitHubJson.Default.GitHubBranchArray);

    /// <summary>The commit a branch points at now.</summary>
    internal async Task<string> BranchHeadAsync(string fullName, string branch) =>
        (await Get($"repos/{fullName}/git/ref/heads/{Uri.EscapeDataString(branch)}", GitHubJson.Default.GitHubRef))
        .Object.Sha;

    internal Task<GitHubCommit> CommitAsync(string fullName, string sha) =>
        Get($"repos/{fullName}/git/commits/{sha}", GitHubJson.Default.GitHubCommit);

    internal Task<GitHubTree> TreeAsync(string fullName, string treeSha) =>
        Get($"repos/{fullName}/git/trees/{treeSha}?recursive=1", GitHubJson.Default.GitHubTree);

    /// <summary>A file's raw bytes, by blob SHA.</summary>
    internal async Task<byte[]> BlobAsync(string fullName, string sha)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"repos/{fullName}/git/blobs/{sha}");
        request.Headers.Accept.Clear();
        request.Headers.Accept.ParseAdd("application/vnd.github.raw+json");
        using HttpResponseMessage response = await http.SendAsync(request);
        await EnsureSuccess(response);
        return await response.Content.ReadAsByteArrayAsync();
    }

    /// <summary>Paths changed between two commits (for spotting changes made on GitHub since a project was
    /// opened).</summary>
    internal async Task<IReadOnlyList<string>> ChangedPathsAsync(string fullName, string fromSha, string toSha)
    {
        GitHubComparison comparison = await Get($"repos/{fullName}/compare/{fromSha}...{toSha}",
            GitHubJson.Default.GitHubComparison);
        return comparison.Files?.Select(file => file.Filename).ToArray() ?? [];
    }

    internal async Task<string> CreateBlobAsync(string fullName, string content) =>
        (await Post($"repos/{fullName}/git/blobs", new GitHubNewBlob(content, "utf-8"),
            GitHubJson.Default.GitHubNewBlob, GitHubJson.Default.GitHubSha)).Sha;

    internal async Task<string> CreateTreeAsync(string fullName, string baseTree, IReadOnlyList<GitHubNewTreeEntry> entries) =>
        (await Post($"repos/{fullName}/git/trees", new GitHubNewTree(baseTree, entries),
            GitHubJson.Default.GitHubNewTree, GitHubJson.Default.GitHubSha)).Sha;

    internal async Task<string> CreateCommitAsync(string fullName, string message, string tree, string parent) =>
        (await Post($"repos/{fullName}/git/commits", new GitHubNewCommit(message, tree, [parent]),
            GitHubJson.Default.GitHubNewCommit, GitHubJson.Default.GitHubSha)).Sha;

    /// <summary>Moves a branch forward to a commit. Fails if that isn't a fast-forward.</summary>
    internal async Task MoveBranchAsync(string fullName, string branch, string sha)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch,
            $"repos/{fullName}/git/refs/heads/{Uri.EscapeDataString(branch)}")
        {
            Content = JsonContent.Create(new GitHubRefUpdate(sha, false), GitHubJson.Default.GitHubRefUpdate)
        };
        using HttpResponseMessage response = await http.SendAsync(request);
        await EnsureSuccess(response);
    }

    internal async Task CreateBranchAsync(string fullName, string branch, string sha)
    {
        using HttpResponseMessage response = await http.PostAsJsonAsync($"repos/{fullName}/git/refs",
            new GitHubNewRef("refs/heads/" + branch, sha), GitHubJson.Default.GitHubNewRef);
        await EnsureSuccess(response);
    }

    public void Dispose() => http.Dispose();

    private async Task<T> Get<T>(string path, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
    {
        using HttpResponseMessage response = await http.GetAsync(path);
        await EnsureSuccess(response);
        return (await response.Content.ReadFromJsonAsync(type))!;
    }

    private async Task<TResult> Post<TBody, TResult>(string path, TBody body,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<TBody> bodyType,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<TResult> resultType)
    {
        using HttpResponseMessage response = await http.PostAsJsonAsync(path, body, bodyType);
        await EnsureSuccess(response);
        return (await response.Content.ReadFromJsonAsync(resultType))!;
    }

    private static async Task EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string detail = await response.Content.ReadAsStringAsync();
        string reason = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "GitHub didn't accept the token. It may have expired or been revoked.",
            HttpStatusCode.Forbidden or HttpStatusCode.NotFound =>
                "The token can't reach that. Check it has Contents read and write on this repository.",
            HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity =>
                "GitHub refused the change (the branch may have moved, or the name is taken).",
            _ => $"GitHub answered {(int)response.StatusCode}."
        };
        throw new GitHubException(reason, response.StatusCode, detail);
    }

    private static HttpClient CreateClient(string token)
    {
        var client = new HttpClient { BaseAddress = new Uri("https://api.github.com/") };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        return client;
    }
}

internal sealed class GitHubException(string message, HttpStatusCode status, string detail) : Exception(message)
{
    internal HttpStatusCode Status { get; } = status;

    internal string Detail { get; } = detail;
}

internal sealed record GitHubUser([property: JsonPropertyName("login")] string Login);

internal sealed record GitHubRepository(
    [property: JsonPropertyName("full_name")] string FullName,
    [property: JsonPropertyName("default_branch")] string DefaultBranch,
    [property: JsonPropertyName("private")] bool Private,
    [property: JsonPropertyName("description")] string? Description);

internal sealed record GitHubBranch([property: JsonPropertyName("name")] string Name);

internal sealed record GitHubRef([property: JsonPropertyName("object")] GitHubSha Object);

internal sealed record GitHubSha([property: JsonPropertyName("sha")] string Sha);

internal sealed record GitHubCommit([property: JsonPropertyName("sha")] string Sha,
    [property: JsonPropertyName("tree")] GitHubSha Tree);

internal sealed record GitHubTree(
    [property: JsonPropertyName("sha")] string Sha,
    [property: JsonPropertyName("tree")] GitHubTreeEntry[] Entries,
    [property: JsonPropertyName("truncated")] bool Truncated);

internal sealed record GitHubTreeEntry(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("sha")] string Sha,
    [property: JsonPropertyName("size")] long? Size);

internal sealed record GitHubComparison([property: JsonPropertyName("files")] GitHubComparedFile[]? Files);

internal sealed record GitHubComparedFile([property: JsonPropertyName("filename")] string Filename);

internal sealed record GitHubNewBlob(
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("encoding")] string Encoding);

internal sealed record GitHubNewTreeEntry(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("sha"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Sha);

internal sealed record GitHubNewTree(
    [property: JsonPropertyName("base_tree")] string BaseTree,
    [property: JsonPropertyName("tree")] IReadOnlyList<GitHubNewTreeEntry> Tree);

internal sealed record GitHubNewCommit(
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("tree")] string Tree,
    [property: JsonPropertyName("parents")] string[] Parents);

internal sealed record GitHubRefUpdate(
    [property: JsonPropertyName("sha")] string Sha,
    [property: JsonPropertyName("force")] bool Force);

internal sealed record GitHubNewRef(
    [property: JsonPropertyName("ref")] string Ref,
    [property: JsonPropertyName("sha")] string Sha);

[JsonSerializable(typeof(GitHubUser))]
[JsonSerializable(typeof(GitHubRepository[]))]
[JsonSerializable(typeof(GitHubBranch[]))]
[JsonSerializable(typeof(GitHubRef))]
[JsonSerializable(typeof(GitHubSha))]
[JsonSerializable(typeof(GitHubCommit))]
[JsonSerializable(typeof(GitHubTree))]
[JsonSerializable(typeof(GitHubComparison))]
[JsonSerializable(typeof(GitHubNewBlob))]
[JsonSerializable(typeof(GitHubNewTree))]
[JsonSerializable(typeof(GitHubNewCommit))]
[JsonSerializable(typeof(GitHubRefUpdate))]
[JsonSerializable(typeof(GitHubNewRef))]
internal sealed partial class GitHubJson : JsonSerializerContext;
