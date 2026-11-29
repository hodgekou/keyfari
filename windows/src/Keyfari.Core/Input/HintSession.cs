// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

/// <summary>What a completed hint does to its element.</summary>
public enum ClickAction
{
    Left,
    Right,
    Double,
    /// <summary>A left click with Ctrl held, which opens links in a new tab.</summary>
    ControlLeft,
    MoveOnly,
}

public static class ClickActions
{
    /// <summary>Number of click events this action sends; moving the pointer alone is not a click.</summary>
    public static int ClickCount(this ClickAction action) => action switch
    {
        ClickAction.Double => 2,
        ClickAction.MoveOnly => 0,
        _ => 1,
    };

    /// <summary>
    /// The action selected by the modifiers held on the final label key. Shift right-clicks, as on macOS.
    /// Ctrl clicks with Ctrl held, the Windows way of opening a link in a new tab. Alt, next to the
    /// space bar where macOS has Command, double-clicks. The Windows key only moves the pointer.
    /// </summary>
    public static ClickAction FromModifiers(Modifiers modifiers)
    {
        if (modifiers.HasFlag(Modifiers.Shift)) return ClickAction.Right;
        if (modifiers.HasFlag(Modifiers.Alt)) return ClickAction.Double;
        if (modifiers.HasFlag(Modifiers.Control)) return ClickAction.ControlLeft;
        if (modifiers.HasFlag(Modifiers.Win)) return ClickAction.MoveOnly;
        return ClickAction.Left;
    }
}

public abstract record HintEvent
{
    /// <summary>The typed prefix changed. <paramref name="Visible"/> holds the indices of labels that still match.</summary>
    public sealed record Updated(string Prefix, IReadOnlyList<int> Visible) : HintEvent
    {
        public bool Equals(Updated? other) => other is not null && Prefix == other.Prefix && Visible.SequenceEqual(other.Visible);
        public override int GetHashCode() => Prefix.GetHashCode(StringComparison.Ordinal);
    }

    /// <summary>The key would leave no matching label. The prefix is unchanged.</summary>
    public sealed record Rejected : HintEvent;

    /// <summary>Cycle the stacking order of overlapping labels.</summary>
    public sealed record Rotate : HintEvent;

    /// <summary>The element is the start of a drag: nothing is clicked, and the next label names where it ends.</summary>
    public sealed record PickedUp(int Index) : HintEvent;

    public sealed record Matched(int Index, ClickAction Action) : HintEvent;

    public sealed record Exit : HintEvent;

    public sealed record Ignored : HintEvent;
}

/// <summary>The input state machine of label click mode.</summary>
public sealed class HintSession
{
    /// <summary>Held on the last letter of a label to start a drag there.</summary>
    public const Modifiers PickUpModifiers = Modifiers.Control | Modifiers.Shift;

    private readonly List<string> labels;

    /// <param name="labels">Uppercase and prefix-free, as produced by <see cref="HintLabelGenerator"/>.</param>
    public HintSession(IEnumerable<string> labels)
    {
        this.labels = labels.ToList();
    }

    public IReadOnlyList<string> Labels => labels;
    public string Prefix { get; private set; } = "";

    /// <summary>
    /// Adds labels for elements found after the first ones were shown. Together with the
    /// existing labels they must still be prefix-free.
    /// </summary>
    public void Append(IEnumerable<string> more) => labels.AddRange(more);

    /// <summary>Forgets what was typed, so a second label can follow the first.</summary>
    public void ClearPrefix() => Prefix = "";

    public IReadOnlyList<int> Visible => Matching(Prefix);

    public HintEvent Handle(KeyStroke stroke)
    {
        if (stroke.KeyCode == KeyCode.Escape
            || (stroke.KeyCode == KeyCode.LeftBracket && stroke.Modifiers.HasFlag(Modifiers.Control)))
        {
            return new HintEvent.Exit();
        }
        // Auto-repeat would otherwise type a label character many times.
        if (stroke.IsRepeat) return new HintEvent.Ignored();

        switch (stroke.KeyCode)
        {
            case KeyCode.Backspace:
                if (Prefix.Length == 0) return new HintEvent.Ignored();
                Prefix = Prefix[..^1];
                return new HintEvent.Updated(Prefix, Visible);
            case KeyCode.Space:
                return new HintEvent.Rotate();
        }

        if (stroke.Character is not { } character || !char.IsLetter(character)) return new HintEvent.Ignored();
        var candidate = Prefix + char.ToUpperInvariant(character);
        var matching = Matching(candidate);
        if (matching.Count == 0) return new HintEvent.Rejected();

        var exact = matching.Where(index => labels[index] == candidate).Cast<int?>().FirstOrDefault();
        if (exact is { } index)
        {
            if (stroke.Modifiers == PickUpModifiers) return new HintEvent.PickedUp(index);
            return new HintEvent.Matched(index, ClickActions.FromModifiers(stroke.Modifiers));
        }
        Prefix = candidate;
        return new HintEvent.Updated(Prefix, matching);
    }

    private List<int> Matching(string prefix) =>
        Enumerable.Range(0, labels.Count).Where(index => labels[index].StartsWith(prefix, StringComparison.Ordinal)).ToList();
}
