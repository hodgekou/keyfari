// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class ProductCatalogTests
{
    [Fact]
    public void TheSiblingsAreEveryProjectButThisOne()
    {
        Assert.Equal("Keyfari", ProductCatalog.Own.Name);
        Assert.Contains(ProductCatalog.Own, ProductCatalog.All);
        Assert.Equal(["Doorman", "GitDiff", "weread2notion-AI"], ProductCatalog.Siblings.Select(product => product.Name));
    }

    [Fact]
    public void EveryAddressIsAGitHubPageOfTheAuthor()
    {
        Assert.Equal(ProductCatalog.All.Count, ProductCatalog.All.Select(product => product.Repository).Distinct().Count());
        foreach (var product in ProductCatalog.All)
        {
            Assert.StartsWith(ProductCatalog.AuthorProfile + "/", product.Repository, StringComparison.Ordinal);
            Assert.True(Uri.TryCreate(product.Repository, UriKind.Absolute, out var address), $"{product.Name} has no valid address");
            Assert.Equal(Uri.UriSchemeHttps, address!.Scheme);
            Assert.Equal("github.com", address.Host);
        }
        // The exact pairs, so a mistyped address cannot pass for a valid one.
        var expected = new Dictionary<string, string>
        {
            ["Doorman"] = "https://github.com/hodgekou/doorman",
            ["Keyfari"] = "https://github.com/hodgekou/keyfari",
            ["GitDiff"] = "https://github.com/hodgekou/gitdiff",
            ["weread2notion-AI"] = "https://github.com/hodgekou/weread2notion-AI",
        };
        Assert.Equal(expected, ProductCatalog.All.ToDictionary(product => product.Name, product => product.Repository));
        Assert.Equal("https://github.com/hodgekou/keyfari", ProductCatalog.Own.Repository);
        Assert.Equal("https://github.com/hodgekou", ProductCatalog.AuthorProfile);
        Assert.EndsWith("/" + ProductCatalog.Author, ProductCatalog.AuthorProfile, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryTaglineIsTranslated()
    {
        foreach (var product in ProductCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(product.Tagline), $"{product.Name} has no tagline");
            Assert.True(Localizer.Table.ContainsKey(product.Tagline), $"{product.Name} has no translated tagline");
        }
    }

    [Fact]
    public void AShortAddressLeavesTheSchemeOut()
    {
        Assert.Equal("github.com/hodgekou/keyfari", ProductCatalog.ShortAddress(ProductCatalog.Own.Repository));
    }
}
