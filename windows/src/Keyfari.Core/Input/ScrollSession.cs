// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

public enum ScrollDirection
{
    Left,
    Down,
    Up,
    Right,
}

public abstract record ScrollEvent
{
    /// <summary>Scroll continuously until <see cref="Stop"/>. <paramref name="Dash"/> asks for the faster speed.</summary>
    public sealed record Start(ScrollDirection Direction, bool Dash) : ScrollEvent;

    public sealed record Stop : ScrollEvent;

    /// <summary>Scroll by half the height of the scroll area.</summary>
    public sealed record HalfPage(ScrollDirection Direction) : ScrollEvent;

    public sealed record Top : ScrollEvent;

    public sealed record Bottom : ScrollEvent;

    public sealed record SelectArea(int Index) : ScrollEvent;

    public sealed record Exit : ScrollEvent;

    public sealed record Ignored : ScrollEvent;
}

/// <summary>The letters that scroll. The other keys of scroll mode are fixed.</summary>
public sealed record ScrollKeys(char Left, char Down, char Up, char Right, char HalfPageDown, char HalfPageUp)
{
    public const string StandardScroll = "hjkl";
    public const string StandardHalfPage = "du";
    public static readonly ScrollKeys Standard = new('h', 'j', 'k', 'l', 'd', 'u');

    /// <summary>
    /// Reads the keys from the two settings, or returns null when they cannot be used.
    /// All six must be different letters, and none may be <c>g</c>, which goes to the top and the bottom.
    /// </summary>
    /// <param name="scroll">Four letters for left, down, up and right.</param>
    /// <param name="halfPage">Two letters for half a page down and up.</param>
    public static ScrollKeys? Parse(string scroll, string halfPage)
    {
        var scrollKeys = scroll.ToLowerInvariant();
        var halfPageKeys = halfPage.ToLowerInvariant();
        var all = scrollKeys + halfPageKeys;
        if (scrollKeys.Length != 4 || halfPageKeys.Length != 2 || all.Distinct().Count() != all.Length
            || !all.All(character => char.IsAsciiLetter(character) && character != 'g'))
        {
            return null;
        }
        return new ScrollKeys(scrollKeys[0], scrollKeys[1], scrollKeys[2], scrollKeys[3], halfPageKeys[0], halfPageKeys[1]);
    }
}

/// <summary>The input state machine of scroll mode.</summary>
public sealed class ScrollSession
{
    /// <summary>How long the second <c>g</c> of <c>gg</c> may take, in seconds.</summary>
    public const double SequenceTimeout = 0.5;

    private double? firstGTime;
    private ushort? scrollingKey;

    public ScrollSession(int areaCount, ScrollKeys? keys = null, bool arrowsScroll = false)
    {
        AreaCount = Math.Max(areaCount, 1);
        Keys = keys ?? ScrollKeys.Standard;
        ArrowsScroll = arrowsScroll;
    }

    public int AreaCount { get; }
    public ScrollKeys Keys { get; }
    /// <summary>Whether the arrow keys scroll, instead of going from one scroll area to the next.</summary>
    public bool ArrowsScroll { get; }
    public int AreaIndex { get; private set; }

    /// <param name="stroke">The key that went down.</param>
    /// <param name="time">A monotonic timestamp in seconds.</param>
    public ScrollEvent KeyDown(KeyStroke stroke, double time)
    {
        if (stroke.KeyCode == KeyCode.Escape
            || (stroke.KeyCode == KeyCode.LeftBracket && stroke.Modifiers.HasFlag(Modifiers.Control)))
        {
            return new ScrollEvent.Exit();
        }
        // Continuous scrolling is driven by a timer, not by key repeat.
        if (stroke.IsRepeat) return new ScrollEvent.Ignored();

        var pendingG = firstGTime;
        firstGTime = null;
        var shift = stroke.Modifiers.HasFlag(Modifiers.Shift);
        var control = stroke.Modifiers.HasFlag(Modifiers.Control);

        switch (stroke.KeyCode)
        {
            case KeyCode.Tab:
                return Select(AreaIndex + (shift ? -1 : 1));
            case KeyCode.Down:
                return ArrowsScroll ? StartScrolling(ScrollDirection.Down, stroke, shift) : Select(AreaIndex + 1);
            case KeyCode.Up:
                return ArrowsScroll ? StartScrolling(ScrollDirection.Up, stroke, shift) : Select(AreaIndex - 1);
            case KeyCode.Left when ArrowsScroll:
                return StartScrolling(ScrollDirection.Left, stroke, shift);
            case KeyCode.Right when ArrowsScroll:
                return StartScrolling(ScrollDirection.Right, stroke, shift);
        }

        if (stroke.Character is not { } character) return new ScrollEvent.Ignored();

        if (control)
        {
            return character switch
            {
                'n' => Select(AreaIndex + 1),
                'p' => Select(AreaIndex - 1),
                _ => new ScrollEvent.Ignored(),
            };
        }

        if (character == Keys.Left) return StartScrolling(ScrollDirection.Left, stroke, shift);
        if (character == Keys.Down) return StartScrolling(ScrollDirection.Down, stroke, shift);
        if (character == Keys.Up) return StartScrolling(ScrollDirection.Up, stroke, shift);
        if (character == Keys.Right) return StartScrolling(ScrollDirection.Right, stroke, shift);
        if (character == Keys.HalfPageDown) return new ScrollEvent.HalfPage(ScrollDirection.Down);
        if (character == Keys.HalfPageUp) return new ScrollEvent.HalfPage(ScrollDirection.Up);
        if (character == 'g')
        {
            if (shift) return new ScrollEvent.Bottom();
            if (pendingG is { } first && time - first <= SequenceTimeout) return new ScrollEvent.Top();
            firstGTime = time;
            return new ScrollEvent.Ignored();
        }
        if (char.IsAsciiDigit(character) && character - '0' < AreaCount)
        {
            AreaIndex = character - '0';
            return new ScrollEvent.SelectArea(AreaIndex);
        }
        return new ScrollEvent.Ignored();
    }

    public ScrollEvent KeyUp(ushort keyCode)
    {
        if (keyCode != scrollingKey) return new ScrollEvent.Ignored();
        scrollingKey = null;
        return new ScrollEvent.Stop();
    }

    private ScrollEvent StartScrolling(ScrollDirection direction, KeyStroke stroke, bool dash)
    {
        scrollingKey = stroke.KeyCode;
        return new ScrollEvent.Start(direction, dash);
    }

    private ScrollEvent Select(int index)
    {
        // Wraps around in both directions.
        AreaIndex = ((index % AreaCount) + AreaCount) % AreaCount;
        return new ScrollEvent.SelectArea(AreaIndex);
    }
}
