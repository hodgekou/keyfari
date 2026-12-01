// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

/// <summary>Decision returned when the user clicks the primary Star button or tray Star item.</summary>
public enum GitHubStarStartAction
{
    /// <summary>A CLI star attempt is already running; ignore the duplicate click.</summary>
    Ignore,

    /// <summary>Already marked as starred locally; open the repository page in the browser.</summary>
    OpenInBrowser,

    /// <summary>Transitioned into the starring state; invoke the <c>gh</c> CLI.</summary>
    RunCli,
}

/// <summary>Outcome returned after a <c>gh</c> CLI star attempt completes.</summary>
public enum GitHubStarCompletion
{
    /// <summary><c>gh</c> succeeded; persist the local flag and show a brief thank-you message.</summary>
    Starred,

    /// <summary><c>gh</c> was unavailable, timed out or failed; open the repository page silently.</summary>
    FallbackToBrowser,
}

/// <summary>
/// Pure state and command rules for starring Keyfari on GitHub via the GitHub CLI (<c>gh</c>)
/// with a silent fallback to the default browser.
/// The target repository is fixed to <see cref="ProductCatalog.Own"/> and never accepts arbitrary external names.
/// </summary>
public static class GitHubStar
{
    /// <summary>Fixed <c>owner/repo</c> slug derived from <see cref="ProductCatalog.Own"/>.</summary>
    public const string RepositorySlug = ProductCatalog.Author + "/keyfari";

    /// <summary>GitHub REST endpoint used by <c>gh api</c> to star the repository.</summary>
    public const string ApiPath = "user/starred/" + RepositorySlug;

    /// <summary>Pure argv array passed directly to <c>gh</c> without invoking a shell.</summary>
    public static IReadOnlyList<string> CommandArguments { get; } = ["api", "-X", "PUT", ApiPath, "--silent"];

    /// <summary>Maximum time to wait for <c>gh</c> before falling back to opening the browser.</summary>
    public static TimeSpan Timeout { get; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Ordered, deduplicated candidate paths for <c>gh.exe</c> across <c>PATH</c> and common Windows install folders.
    /// </summary>
    public static IReadOnlyList<string> CandidateExecutablePaths(
        string? environmentPath,
        IEnumerable<string?>? extraDirectories = null,
        char pathSeparator = ';')
    {
        var directories = new List<string>();
        if (!string.IsNullOrWhiteSpace(environmentPath))
        {
            foreach (var raw in environmentPath.Split(pathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmed = raw.Trim().Trim('"');
                if (!string.IsNullOrEmpty(trimmed)) directories.Add(trimmed);
            }
        }
        if (extraDirectories is not null)
        {
            foreach (var raw in extraDirectories)
            {
                var trimmed = raw?.Trim().Trim('"');
                if (!string.IsNullOrEmpty(trimmed)) directories.Add(trimmed);
            }
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = new List<string>();
        foreach (var directory in directories)
        {
            var cleaned = directory.TrimEnd('\\', '/');
            if (string.IsNullOrEmpty(cleaned)) continue;
            var separator = cleaned.Contains('\\') ? '\\' : '/';
            var candidate = $"{cleaned}{separator}gh.exe";
            if (seen.Add(candidate)) paths.Add(candidate);
        }
        return paths;
    }

    /// <summary>Returns the first existing <c>gh.exe</c> path across <c>PATH</c> and standard install folders.</summary>
    public static string? ResolveExecutable(
        string? environmentPath,
        Func<string, bool> exists,
        IEnumerable<string?>? extraDirectories = null,
        char pathSeparator = ';')
    {
        foreach (var candidate in CandidateExecutablePaths(environmentPath, extraDirectories, pathSeparator))
        {
            if (exists(candidate)) return candidate;
        }
        return null;
    }
}

/// <summary>
/// Pure state machine for the Star button and tray action.
/// Holds only the locally persisted <see cref="StarredSelf"/> flag and in-flight state; makes no network calls.
/// </summary>
public sealed class GitHubStarState(bool starredSelf = false)
{
    public bool StarredSelf { get; private set; } = starredSelf;
    public bool IsStarring { get; private set; }

    public GitHubStarStartAction BeginAction()
    {
        if (IsStarring) return GitHubStarStartAction.Ignore;
        if (StarredSelf) return GitHubStarStartAction.OpenInBrowser;
        IsStarring = true;
        return GitHubStarStartAction.RunCli;
    }

    public GitHubStarCompletion CompleteCli(bool succeeded)
    {
        IsStarring = false;
        if (succeeded)
        {
            StarredSelf = true;
            return GitHubStarCompletion.Starred;
        }
        return GitHubStarCompletion.FallbackToBrowser;
    }
}
