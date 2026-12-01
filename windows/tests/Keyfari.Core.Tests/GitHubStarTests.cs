// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class GitHubStarTests
{
    [Fact]
    public void TargetAndCommandFollowTheBuiltInRepository()
    {
        Assert.Equal("hodgekou/keyfari", GitHubStar.RepositorySlug);
        Assert.Equal($"https://github.com/{GitHubStar.RepositorySlug}", ProductCatalog.Own.Repository);
        Assert.Equal("user/starred/hodgekou/keyfari", GitHubStar.ApiPath);
        Assert.Equal(["api", "-X", "PUT", "user/starred/hodgekou/keyfari", "--silent"], GitHubStar.CommandArguments);
        Assert.Equal(TimeSpan.FromSeconds(5), GitHubStar.Timeout);
    }

    [Fact]
    public void SearchesPathAndExtraInstallFoldersWithoutDuplicates()
    {
        var paths = GitHubStar.CandidateExecutablePaths(
            @"C:\Tools\bin;""C:\Program Files\GitHub CLI\"";;C:\Tools\bin\",
            [@"C:\Program Files\GitHub CLI", @"C:\Users\me\scoop\shims"]);

        Assert.Equal(
        [
            @"C:\Tools\bin\gh.exe",
            @"C:\Program Files\GitHub CLI\gh.exe",
            @"C:\Users\me\scoop\shims\gh.exe",
        ],
        paths);
    }

    [Fact]
    public void ResolvesFirstExistingExecutableOrNull()
    {
        var found = GitHubStar.ResolveExecutable(
            @"C:\Missing;C:\Tools",
            path => string.Equals(path, @"C:\Tools\gh.exe", StringComparison.OrdinalIgnoreCase),
            [@"C:\Program Files\GitHub CLI"]);
        Assert.Equal(@"C:\Tools\gh.exe", found);

        var fromExtra = GitHubStar.ResolveExecutable(
            @"C:\Missing",
            path => string.Equals(path, @"C:\Program Files\GitHub CLI\gh.exe", StringComparison.OrdinalIgnoreCase),
            [@"C:\Program Files\GitHub CLI"]);
        Assert.Equal(@"C:\Program Files\GitHub CLI\gh.exe", fromExtra);

        var missing = GitHubStar.ResolveExecutable(@"C:\Missing", _ => false, [@"C:\Program Files\GitHub CLI"]);
        Assert.Null(missing);
    }

    [Fact]
    public void StateMachineRunsCliOnceAndRemembersSuccess()
    {
        var state = new GitHubStarState(starredSelf: false);
        Assert.False(state.StarredSelf);
        Assert.False(state.IsStarring);

        Assert.Equal(GitHubStarStartAction.RunCli, state.BeginAction());
        Assert.True(state.IsStarring);
        Assert.False(state.StarredSelf);

        // Prevent duplicate concurrent clicks while `gh` is running.
        Assert.Equal(GitHubStarStartAction.Ignore, state.BeginAction());

        Assert.Equal(GitHubStarCompletion.Starred, state.CompleteCli(succeeded: true));
        Assert.False(state.IsStarring);
        Assert.True(state.StarredSelf);

        // Once starred, further clicks always open the repository in the browser (never unstar).
        Assert.Equal(GitHubStarStartAction.OpenInBrowser, state.BeginAction());
        Assert.False(state.IsStarring);
        Assert.True(state.StarredSelf);
    }

    [Fact]
    public void StateMachineFallsBackSilentlyOnFailureAndAllowsRetry()
    {
        var state = new GitHubStarState(starredSelf: false);
        Assert.Equal(GitHubStarStartAction.RunCli, state.BeginAction());
        Assert.Equal(GitHubStarCompletion.FallbackToBrowser, state.CompleteCli(succeeded: false));
        Assert.False(state.IsStarring);
        Assert.False(state.StarredSelf);

        Assert.Equal(GitHubStarStartAction.RunCli, state.BeginAction());
        Assert.True(state.IsStarring);
    }

    [Fact]
    public void PersistedStarredStateOpensBrowserDirectly()
    {
        var state = new GitHubStarState(starredSelf: true);
        Assert.Equal(GitHubStarStartAction.OpenInBrowser, state.BeginAction());
        Assert.False(state.IsStarring);
        Assert.True(state.StarredSelf);
    }

    [Fact]
    public void StarCopyMatchesBilingualSpecAndHasJapaneseTranslations()
    {
        (string English, string Chinese)[] expected =
        [
            ("Star Keyfari on GitHub", "给 Keyfari 点个 Star"),
            ("Support Keyfari", "支持 Keyfari"),
            ("Enjoying Keyfari? A GitHub star helps others discover it.", "觉得好用？在 GitHub 点个 Star，帮助更多人发现它"),
            ("Star on GitHub", "点个 Star"),
            ("Starring…", "正在点 Star…"),
            ("Starred", "已点 Star"),
            ("Open repository in browser", "在浏览器中打开 GitHub 仓库"),
            ("Thanks! Starred Keyfari on GitHub.", "感谢支持！已为 Keyfari 点亮 Star"),
        ];
        foreach (var (english, chinese) in expected)
        {
            Assert.Equal(english, Localizer.Text(english, Language.English));
            Assert.Equal(chinese, Localizer.Text(english, Language.Chinese));
            Assert.True(Localizer.Table.TryGetValue(english, out var entry));
            Assert.False(string.IsNullOrWhiteSpace(entry.Japanese));
        }
    }
}
