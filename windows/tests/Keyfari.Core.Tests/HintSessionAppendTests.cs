// SPDX-License-Identifier: GPL-3.0-only

using static Keyfari.Core.Tests.Keys;

namespace Keyfari.Core.Tests;

public class HintSessionAppendTests
{
    [Fact]
    public void AppendedLabelsCanBeTyped()
    {
        var session = new HintSession(["A", "S"]);
        session.Append(["DA", "DS"]);
        Assert.Equal(["A", "S", "DA", "DS"], session.Labels);
        Assert.Equal(new HintEvent.Updated("D", [2, 3]), session.Handle(Press('d')));
        Assert.Equal(new HintEvent.Matched(3, ClickAction.Left), session.Handle(Press('s')));
    }

    [Fact]
    public void ReservedLabelsStayPrefixFree()
    {
        // Labels for the visible elements and for a reserve are generated together,
        // so the ones handed out later cannot clash with the ones already shown.
        var all = HintLabelGenerator.Labels(30, "sadfjkl");
        var shown = all.Take(12).ToList();
        foreach (var label in all.Skip(12))
        {
            Assert.DoesNotContain(shown, other =>
                label.StartsWith(other, StringComparison.Ordinal) || other.StartsWith(label, StringComparison.Ordinal));
        }
    }
}
