using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScratchGround.Designer.Sync;

namespace ScratchGround.Designer.Web.GitHub;

/// <summary>
/// Opens a project from a GitHub branch into the engine's in-memory folder, keeps what changed in browser storage,
/// and commits on request. Saving never commits: the person commits from the Commit button after reviewing the
/// changed files.
/// </summary>
internal sealed class GitHubSource
{
    private const string TokenKey = "github-token";
    private const string SessionKey = "github-session";
    private const string LastRepositoryKey = "github-last-repository";
    private const string LocalRoot = "/work/github";

    private GitHubApi? api;
    private GitHubSession? session;
    private WorkingCopy? workingCopy;

    /// <summary>The open repository, branch and project, for the status bar; null when none is open.</summary>
    internal string? Describe() => session is { } open ? $"{open.Repository}@{open.Branch}" : null;

    internal bool IsOpen => session is not null && workingCopy is not null;

    /// <summary>How many files differ from GitHub as last remembered.</summary>
    internal int PendingChanges => session?.Changes.Length ?? 0;

    /// <summary>Asks for a repository, branch and project, copies the project's files in and returns the local path
    /// of its .csproj to open; null when the person cancels.</summary>
    internal async Task<string?> PickAndOpenAsync(Action<string> progress)
    {
        GitHubApi? client = await ConnectAsync(progress);
        if (client is null)
        {
            return null;
        }

        progress("Listing your repositories…");
        IReadOnlyList<GitHubRepository> repositories = await client.RepositoriesAsync();
        if (repositories.Count == 0)
        {
            throw new InvalidOperationException("The token can't see any repositories. Give it access to the ones you want to design.");
        }

        string last = await WebFiles.StoreGetAsync(LastRepositoryKey);
        string repositoryName = await WebDialogs.ChooseAsync("Open a repository", "Pick the repository that holds your app.",
            Items(repositories.Select(repository => new PickItem(repository.FullName, repository.FullName,
                (repository.Private ? "Private" : "Public") +
                (string.IsNullOrWhiteSpace(repository.Description) ? "" : " · " + repository.Description)))),
            last);
        if (repositoryName.Length == 0)
        {
            return null;
        }

        await WebFiles.StorePutAsync(LastRepositoryKey, repositoryName);
        GitHubRepository repository = repositories.First(candidate => candidate.FullName == repositoryName);

        progress("Listing branches…");
        IReadOnlyList<GitHubBranch> branches = await client.BranchesAsync(repository.FullName);
        string branch = repository.DefaultBranch;
        if (branches.Count > 1)
        {
            branch = await WebDialogs.ChooseAsync("Pick a branch", $"{repository.FullName} has {branches.Count} branches.",
                Items(branches.Select(candidate => new PickItem(candidate.Name, candidate.Name,
                    candidate.Name == repository.DefaultBranch ? "Default branch" : null))),
                repository.DefaultBranch);
            if (branch.Length == 0)
            {
                return null;
            }
        }

        progress($"Reading {repository.FullName}@{branch}…");
        string head = await client.BranchHeadAsync(repository.FullName, branch);
        GitHubTree tree = await TreeAtAsync(client, repository.FullName, head);
        string[] projects = tree.Entries
            .Where(entry => entry.Type == "blob" && entry.Path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            .Select(entry => entry.Path)
            .Where(path => WorkingCopy.IsCopied(path, ""))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (projects.Length == 0)
        {
            throw new InvalidOperationException($"{repository.FullName}@{branch} has no .csproj files.");
        }

        string project = projects.Length == 1
            ? projects[0]
            : await WebDialogs.ChooseAsync("Pick a project", "The Designer opens one project's folder at a time.",
                Items(projects.Select(path => new PickItem(path, Path.GetFileNameWithoutExtension(path), path))), "");
        if (project.Length == 0)
        {
            return null;
        }

        var opened = new GitHubSession(repository.FullName, branch, head, project, []);
        return await LoadAsync(client, opened, tree, progress);
    }

    /// <summary>Reopens the project from the last visit, with its uncommitted changes, when there is one and the token
    /// is remembered. Returns the local .csproj path, or null.</summary>
    internal async Task<string?> RestoreAsync(Action<string> progress)
    {
        string stored = await WebFiles.StoreGetAsync(SessionKey);
        string token = await WebFiles.StoreGetAsync(TokenKey);
        if (stored.Length == 0 || token.Length == 0 ||
            JsonSerializer.Deserialize(stored, GitHubSessionJson.Default.GitHubSession) is not { } saved)
        {
            return null;
        }

        api?.Dispose();
        api = new GitHubApi(token);
        progress($"Reopening {saved.Repository}@{saved.Branch}…");
        GitHubTree tree = await TreeAtAsync(api, saved.Repository, saved.BaseCommit);
        return await LoadAsync(api, saved, tree, progress);
    }

    /// <summary>Saves the uncommitted changes to browser storage, so a reload brings them back.</summary>
    internal async Task RememberChangesAsync()
    {
        if (session is null || workingCopy is null)
        {
            return;
        }

        session = session with
        {
            Changes = workingCopy.Changes().Select(change => new StoredChange(change.Path, change.Kind, change.Text)).ToArray()
        };
        await WebFiles.StorePutAsync(SessionKey, JsonSerializer.Serialize(session, GitHubSessionJson.Default.GitHubSession));
    }

    /// <summary>Shows what changed and, once the person confirms a message and branch, commits it. Returns a status
    /// message.</summary>
    internal async Task<string> CommitAsync(Action<string> progress)
    {
        if (api is null || session is null || workingCopy is null)
        {
            return "Open a project from GitHub first.";
        }

        IReadOnlyList<WorkingCopyChange> changes = workingCopy.Changes();
        if (changes.Count == 0)
        {
            return "Nothing to commit: the project matches GitHub. Save first if you've changed a scene.";
        }

        var baseTexts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (WorkingCopyChange change in changes.Where(change => change.Kind != WorkingCopyChangeKind.Added))
        {
            baseTexts[change.Path] = Encoding.UTF8.GetString(
                await api.BlobAsync(session.Repository, workingCopy.BaseIds[change.Path]));
        }

        var review = new CommitReview(
            $"{changes.Count} changed file(s) in {session.Repository}. Nothing is sent until you commit.",
            session.Branch,
            "Update designs",
            changes.Select(change => new CommitReviewFile(change.Path, change.Kind.ToString(),
                LineDiff.Unified(baseTexts.GetValueOrDefault(change.Path), change.Text))).ToArray());
        string answer = await WebDialogs.ReviewCommitAsync(JsonSerializer.Serialize(review, GitHubSessionJson.Default.CommitReview));
        if (answer.Length == 0 || JsonSerializer.Deserialize(answer, GitHubSessionJson.Default.CommitAnswer) is not { } commit)
        {
            return "Commit cancelled. Your changes are still here.";
        }

        string target = commit.Branch;
        bool newBranch = !string.Equals(target, session.Branch, StringComparison.Ordinal);
        string parent = session.BaseCommit;
        if (!newBranch)
        {
            progress("Checking GitHub for newer commits…");
            string head = await api.BranchHeadAsync(session.Repository, session.Branch);
            if (head != session.BaseCommit)
            {
                IReadOnlyList<string> changedThere = await api.ChangedPathsAsync(session.Repository, session.BaseCommit, head);
                string[] clashes = changes.Select(change => change.Path).Intersect(changedThere, StringComparer.Ordinal).ToArray();
                if (clashes.Length > 0)
                {
                    return $"Not committed: {string.Join(", ", clashes.Select(Path.GetFileName))} also changed on " +
                           $"{session.Branch} since you opened it. Commit to a new branch instead.";
                }

                parent = head;
            }
        }

        progress($"Committing {changes.Count} file(s)…");
        GitHubCommit parentCommit = await api.CommitAsync(session.Repository, parent);
        GitHubTree parentTree = await TreeAtAsync(api, session.Repository, parent);
        var modes = parentTree.Entries.ToDictionary(entry => entry.Path, entry => entry.Mode, StringComparer.Ordinal);
        var entries = new List<GitHubNewTreeEntry>();
        foreach (WorkingCopyChange change in changes)
        {
            string? blob = change.Kind == WorkingCopyChangeKind.Deleted
                ? null
                : await api.CreateBlobAsync(session.Repository, change.Text ?? string.Empty);
            if (blob is null && !modes.ContainsKey(change.Path))
            {
                continue;
            }

            entries.Add(new GitHubNewTreeEntry(change.Path, modes.GetValueOrDefault(change.Path, "100644"), "blob", blob));
        }

        string treeSha = await api.CreateTreeAsync(session.Repository, parentCommit.Tree.Sha, entries);
        string commitSha = await api.CreateCommitAsync(session.Repository, commit.Message, treeSha, parent);
        if (newBranch)
        {
            await api.CreateBranchAsync(session.Repository, target, commitSha);
        }
        else
        {
            await api.MoveBranchAsync(session.Repository, target, commitSha);
        }

        workingCopy.Accept(changes);
        session = session with { Branch = target, BaseCommit = commitSha, Changes = [] };
        await WebFiles.StorePutAsync(SessionKey, JsonSerializer.Serialize(session, GitHubSessionJson.Default.GitHubSession));
        return $"Committed {changes.Count} file(s) to {session.Repository}@{target} ({commitSha[..7]}).";
    }

    /// <summary>Forgets the stored token and the open project's session on this device.</summary>
    internal async Task ForgetAsync()
    {
        await WebFiles.StoreDeleteAsync(TokenKey);
        await WebFiles.StoreDeleteAsync(SessionKey);
        api?.Dispose();
        api = null;
        session = null;
        workingCopy = null;
    }

    private async Task<GitHubApi?> ConnectAsync(Action<string> progress)
    {
        if (api is not null)
        {
            return api;
        }

        string token = await WebFiles.StoreGetAsync(TokenKey);
        string message = "Paste a fine-grained personal access token so the Designer can read your repositories and commit when you ask it to.";
        while (true)
        {
            bool remember = true;
            if (token.Length == 0)
            {
                string answer = await WebDialogs.AskTokenAsync(message, true);
                if (answer.Length == 0 || JsonSerializer.Deserialize(answer, GitHubSessionJson.Default.TokenAnswer) is not { } typed)
                {
                    return null;
                }

                token = typed.Token;
                remember = typed.Remember;
            }

            var client = new GitHubApi(token);
            try
            {
                progress("Connecting to GitHub…");
                GitHubUser user = await client.UserAsync();
                if (remember)
                {
                    await WebFiles.StorePutAsync(TokenKey, token);
                }

                progress($"Connected as {user.Login}.");
                api = client;
                return client;
            }
            catch (GitHubException ex) when (ex.Status == System.Net.HttpStatusCode.Unauthorized)
            {
                client.Dispose();
                await WebFiles.StoreDeleteAsync(TokenKey);
                token = string.Empty;
                message = "GitHub didn't accept that token. Paste a new one.";
            }
        }
    }

    /// <summary>The local folder the open repository was copied to, or null when none is open.</summary>
    internal string? RepositoryRoot => session is null ? null : $"{LocalRoot}/{session.Repository}";

    private async Task<string> LoadAsync(GitHubApi client, GitHubSession opened, GitHubTree tree, Action<string> progress)
    {
        string scope = Path.GetDirectoryName(opened.Project)?.Replace('\\', '/') ?? string.Empty;
        string localRoot = $"{LocalRoot}/{opened.Repository}";
        if (Directory.Exists(localRoot))
        {
            Directory.Delete(localRoot, recursive: true);
        }

        // The project's folder, plus any style files kept outside it (a game's content folder) with their fonts and
        // pictures, which the Style Studio reads. Only the project's files and the style files are compared later.
        IReadOnlyList<string> styleFolders = WorkingCopy.StyleFolders(
            tree.Entries.Where(entry => entry.Type == "blob").Select(entry => entry.Path), scope);
        var compared = new HashSet<string>(StringComparer.Ordinal);
        GitHubTreeEntry[] files = tree.Entries
            .Where(entry => entry.Type == "blob" && (entry.Size ?? 0) <= 1_000_000)
            .Where(entry =>
            {
                if (WorkingCopy.IsCopied(entry.Path, scope))
                {
                    compared.Add(entry.Path);
                    return true;
                }

                if (WorkingCopy.IsStyleFile(entry.Path, styleFolders, out bool isCompared))
                {
                    if (isCompared)
                    {
                        compared.Add(entry.Path);
                    }

                    return true;
                }

                return false;
            })
            .ToArray();
        var copy = new WorkingCopy(localRoot, scope,
            files.Where(entry => compared.Contains(entry.Path)).ToDictionary(entry => entry.Path, entry => entry.Sha, StringComparer.Ordinal),
            styleFolders);
        int done = 0;
        foreach (GitHubTreeEntry[] batch in files.Chunk(6))
        {
            byte[][] contents = await Task.WhenAll(batch.Select(entry => client.BlobAsync(opened.Repository, entry.Sha)));
            for (int index = 0; index < batch.Length; index++)
            {
                string local = copy.LocalPath(batch[index].Path);
                Directory.CreateDirectory(Path.GetDirectoryName(local)!);
                await File.WriteAllBytesAsync(local, contents[index]);
            }

            done += batch.Length;
            progress($"Copied {done} of {files.Length} files from {opened.Repository}…");
        }

        // Uncommitted changes from an earlier visit go back on top.
        foreach (StoredChange change in opened.Changes)
        {
            string local = copy.LocalPath(change.Path);
            if (change.Kind == WorkingCopyChangeKind.Deleted)
            {
                File.Delete(local);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(local)!);
                await File.WriteAllTextAsync(local, change.Text ?? string.Empty);
            }
        }

        if (tree.Truncated)
        {
            progress("GitHub sent only part of this repository's file list; some files may be missing.");
        }

        session = opened;
        workingCopy = copy;
        await RememberChangesAsync();
        return copy.LocalPath(opened.Project);
    }

    private static async Task<GitHubTree> TreeAtAsync(GitHubApi client, string repository, string commitSha)
    {
        GitHubCommit commit = await client.CommitAsync(repository, commitSha);
        return await client.TreeAsync(repository, commit.Tree.Sha);
    }

    private static string Items(IEnumerable<PickItem> items) =>
        JsonSerializer.Serialize(items.ToArray(), GitHubSessionJson.Default.PickItemArray);
}

internal sealed record GitHubSession(string Repository, string Branch, string BaseCommit, string Project, StoredChange[] Changes);

internal sealed record StoredChange(string Path, WorkingCopyChangeKind Kind, string? Text);

internal sealed record PickItem(string Id, string Label, string? Detail);

internal sealed record TokenAnswer(string Token, bool Remember);

internal sealed record CommitReview(string Intro, string Branch, string Message, CommitReviewFile[] Files);

internal sealed record CommitReviewFile(string Path, string Kind, string Diff);

internal sealed record CommitAnswer(string Message, string Branch);

[JsonSerializable(typeof(GitHubSession))]
[JsonSerializable(typeof(PickItem[]))]
[JsonSerializable(typeof(TokenAnswer))]
[JsonSerializable(typeof(CommitReview))]
[JsonSerializable(typeof(CommitAnswer))]
[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
internal sealed partial class GitHubSessionJson : JsonSerializerContext;
