// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>
/// Coordinates starring Keyfari on GitHub via the local <c>gh</c> CLI, falling back silently to
/// the default browser when <c>gh</c> is unavailable or fails. Lives on the UI thread.
/// </summary>
internal sealed class GitHubStarController
{
    private readonly GitHubStarState state;
    private readonly string markerPath;
    private readonly Action onStarred;

    public GitHubStarController(Action onStarred)
    {
        this.onStarred = onStarred;
        markerPath = DataFolder.PathOf(DataFolder.StarredSelfMarkerFile);
        // Reads only the local marker file; opening the About pane never triggers a network request.
        state = new GitHubStarState(starredSelf: File.Exists(markerPath));
    }

    public bool HasStarred => state.StarredSelf;
    public bool IsStarring => state.IsStarring;
    public bool JustStarred { get; private set; }

    /// <summary>Raised on the UI thread when starring starts or finishes.</summary>
    public event Action? StateChanged;

    public void OpenRepositoryInBrowser() => Links.Open(ProductCatalog.Own.Repository);

    public void StarOrOpen()
    {
        switch (state.BeginAction())
        {
            case GitHubStarStartAction.Ignore:
                return;
            case GitHubStarStartAction.OpenInBrowser:
                OpenRepositoryInBrowser();
                return;
            case GitHubStarStartAction.RunCli:
                StateChanged?.Invoke();
                _ = StarWithCliAsync();
                break;
        }
    }

    private async Task StarWithCliAsync()
    {
        var succeeded = false;
        try
        {
            succeeded = await Task.Run(RunGitHubCliAsync);
        }
        catch (Exception)
        {
            // Any unexpected failure silently falls back to the browser.
        }

        switch (state.CompleteCli(succeeded))
        {
            case GitHubStarCompletion.Starred:
                AtomicFile.Write(markerPath, DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture));
                JustStarred = true;
                StateChanged?.Invoke();
                onStarred();
                break;
            case GitHubStarCompletion.FallbackToBrowser:
                StateChanged?.Invoke();
                OpenRepositoryInBrowser();
                break;
        }
    }

    /// <summary>
    /// Invokes <c>gh</c> directly via <see cref="ProcessStartInfo.ArgumentList"/> (no shell) with a short
    /// timeout and discards all stdio so prompts cannot hang and no credentials or output are logged.
    /// </summary>
    private static async Task<bool> RunGitHubCliAsync()
    {
        var executable = GitHubStar.ResolveExecutable(
            Environment.GetEnvironmentVariable("PATH"),
            File.Exists,
            StandardInstallDirectories());
        if (executable is null) return false;

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in GitHubStar.CommandArguments) startInfo.ArgumentList.Add(argument);
        startInfo.Environment["GH_PROMPT_DISABLED"] = "1";
        startInfo.Environment["NO_COLOR"] = "1";

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start()) return false;
            process.StandardInput.Close();
            // Drain both streams without retaining or logging any output so pipes cannot block.
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var timeout = new CancellationTokenSource(GitHubStar.Timeout);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return process.ExitCode == 0;
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            return false;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            TryKill(process);
            return false;
        }
    }

    private static IEnumerable<string?> StandardInstallDirectories()
    {
        yield return CombineIfPresent(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI");
        yield return CombineIfPresent(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "GitHub CLI");
        yield return CombineIfPresent(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "GitHub CLI");
        yield return CombineIfPresent(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "scoop", "shims");
    }

    private static string? CombineIfPresent(string root, params string[] parts) =>
        string.IsNullOrWhiteSpace(root) ? null : Path.Combine([root, .. parts]);

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            // Already exited or could not be terminated.
        }
    }
}
