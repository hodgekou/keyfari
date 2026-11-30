// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

/// <summary>One of the author's open-source projects.</summary>
/// <param name="Name">The name of the project.</param>
/// <param name="Repository">The address of the project's repository.</param>
/// <param name="Tagline">What the project does, in English. It is also the key of its translations in <see cref="Localizer"/>.</param>
public sealed record Product(string Name, string Repository, string Tagline);

/// <summary>
/// Keyfari and the projects it is published next to. The one place their names and addresses are
/// written down: the About window, the notification area menu and the settings all read them from
/// here. The links are only ever opened in the browser; the app itself requests nothing from them.
/// </summary>
public static class ProductCatalog
{
    public const string Author = "hodgekou";

    /// <summary>The author's profile, which lists every project.</summary>
    public const string AuthorProfile = "https://github.com/hodgekou";

    /// <summary>This application.</summary>
    public static Product Own { get; } = new(
        "Keyfari", "https://github.com/hodgekou/keyfari", "Keyboard-driven navigation: click anything by typing a label.");

    public static IReadOnlyList<Product> All { get; } =
    [
        new("Doorman", "https://github.com/hodgekou/doorman", "Walk away, and your Mac locks itself."),
        Own,
        new("GitDiff", "https://github.com/hodgekou/gitdiff", "Lightweight desktop Git client for macOS and Windows."),
        new("weread2notion-AI", "https://github.com/hodgekou/weread2notion-AI", "Sync WeRead bookshelf, highlights and notes to Notion."),
    ];

    /// <summary>Every project except this one, in the order they are listed.</summary>
    public static IReadOnlyList<Product> Siblings { get; } = All.Where(product => product != Own).ToList();

    /// <summary>An address as people read it, without the scheme: "github.com/hodgekou/keyfari".</summary>
    public static string ShortAddress(string address) => address.Replace("https://", "", StringComparison.Ordinal);
}
