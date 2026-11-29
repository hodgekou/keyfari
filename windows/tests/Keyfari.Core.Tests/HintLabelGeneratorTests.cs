// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class HintLabelGeneratorTests
{
    [Fact]
    public void ReturnsNothingForNonPositiveCount()
    {
        Assert.Empty(HintLabelGenerator.Labels(0));
        Assert.Empty(HintLabelGenerator.Labels(-3));
    }

    [Fact]
    public void ReturnsNothingWhenAlphabetCannotBranch()
    {
        Assert.Empty(HintLabelGenerator.Labels(5, ""));
        Assert.Empty(HintLabelGenerator.Labels(5, "aaa"));
    }

    [Fact]
    public void UsesSingleCharactersWhileTheyLast() =>
        Assert.Equal(["A", "B", "C"], HintLabelGenerator.Labels(3, "abc"));

    [Fact]
    public void GrowsOnlyAsManyLabelsAsNeeded() =>
        Assert.Equal(["AA", "B", "AB"], HintLabelGenerator.Labels(3, "ab"));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(13)]
    [InlineData(14)]
    [InlineData(15)]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(2000)]
    public void LabelsAreUniqueAndPrefixFree(int count)
    {
        var labels = HintLabelGenerator.Labels(count);
        Assert.Equal(count, labels.Count);
        Assert.Equal(count, labels.Distinct().Count());

        var sorted = labels.Order(StringComparer.Ordinal).ToList();
        foreach (var (previous, next) in sorted.Zip(sorted.Skip(1)))
        {
            Assert.False(next.StartsWith(previous, StringComparison.Ordinal), $"{previous} is a prefix of {next}");
        }
    }

    [Fact]
    public void ValidatesAlphabets()
    {
        Assert.True(HintLabelGenerator.IsValid(HintLabelGenerator.DefaultAlphabet));
        Assert.False(HintLabelGenerator.IsValid("abcde"));
        Assert.False(HintLabelGenerator.IsValid("aabcdef"));
    }
}
