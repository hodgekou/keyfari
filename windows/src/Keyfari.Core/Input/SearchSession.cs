// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

/// <summary>Turns text into Latin letters, one syllable per character separated by spaces, or returns null when it cannot.</summary>
public interface ITransliterator
{
    string? ToLatin(string text);
}

public abstract record SearchEvent
{
    /// <summary>The query, the matches, the label prefix or the focus changed.</summary>
    public sealed record Updated : SearchEvent;

    /// <summary>A label key that matches no label.</summary>
    public sealed record Rejected : SearchEvent;

    /// <summary>Perform <paramref name="Action"/> on the candidate at <paramref name="Index"/>.</summary>
    public sealed record Act(int Index, ClickAction Action) : SearchEvent;

    public sealed record Exit : SearchEvent;

    public sealed record Ignored : SearchEvent;
}

/// <summary>
/// The input state machine of search click mode.
/// Plain keys build a query that filters the candidates by their text. Each match gets a label;
/// typing a label with Shift held moves the focus, and Enter acts on the focused match.
/// </summary>
public sealed class SearchSession
{
    /// <summary>For each candidate, every form of its text that a query may match.</summary>
    private readonly IReadOnlyList<IReadOnlyList<string>> texts;
    private readonly string alphabet;

    /// <param name="texts">The searchable text of each candidate, in the order focus should move through them.</param>
    /// <param name="alphabet">The label characters.</param>
    /// <param name="transliterator">Romanizes non-Latin text, so Chinese text can be found through its pinyin.</param>
    public SearchSession(IEnumerable<string> texts, string alphabet = HintLabelGenerator.DefaultAlphabet, ITransliterator? transliterator = null)
    {
        this.texts = texts.Select(text => SearchForms(text, transliterator)).ToList();
        this.alphabet = alphabet;
    }

    public string Query { get; private set; } = "";
    /// <summary>Label characters typed so far with Shift held.</summary>
    public string LabelPrefix { get; private set; } = "";
    /// <summary>Indices of the candidates that match the query, in candidate order.</summary>
    public IReadOnlyList<int> Matches { get; private set; } = [];
    /// <summary>One label per match.</summary>
    public IReadOnlyList<string> Labels { get; private set; } = [];
    /// <summary>Position of the focused match within <see cref="Matches"/>.</summary>
    public int? Focus { get; private set; }

    /// <summary>The candidate that Enter would act on.</summary>
    public int? FocusedIndex => Focus is { } focus ? Matches[focus] : null;

    /// <summary>Search ignores case and whitespace.</summary>
    public static string Normalize(string text) =>
        new(text.ToLowerInvariant().Where(character => !char.IsWhiteSpace(character)).ToArray());

    /// <summary>
    /// The forms of <paramref name="text"/> a query is compared against: the text itself and, when it contains
    /// non-Latin characters, its romanization in full and as initials. Queries are typed by
    /// physical key, so Chinese text is found through its pinyin: "保存" matches "baocun" and "bc".
    /// </summary>
    public static IReadOnlyList<string> SearchForms(string text, ITransliterator? transliterator)
    {
        var plain = Normalize(text);
        if (plain.Length == 0 || plain.All(char.IsAscii) || transliterator?.ToLatin(text) is not { } latin)
        {
            return [plain];
        }
        // The transliteration yields one syllable per character, separated by spaces.
        var syllables = latin.ToLowerInvariant()
            .Split(latin.Where(character => !char.IsLetterOrDigit(character)).Distinct().ToArray(), StringSplitOptions.RemoveEmptyEntries);
        var full = string.Concat(syllables);
        var initials = new string(syllables.Select(syllable => syllable[0]).ToArray());
        return new[] { plain, full, initials }.Where(form => form.Length > 0).ToList();
    }

    public SearchEvent Handle(KeyStroke stroke)
    {
        var shift = stroke.Modifiers.HasFlag(Modifiers.Shift);
        var control = stroke.Modifiers.HasFlag(Modifiers.Control);

        if (stroke.KeyCode == KeyCode.Escape || (stroke.KeyCode == KeyCode.LeftBracket && control))
        {
            return new SearchEvent.Exit();
        }

        switch (stroke.KeyCode)
        {
            case KeyCode.Enter:
                if (stroke.IsRepeat || FocusedIndex is not { } index) return new SearchEvent.Ignored();
                return new SearchEvent.Act(index, ActionFor(stroke.Modifiers));
            case KeyCode.Tab:
                return MoveFocus(shift ? -1 : 1);
            case KeyCode.Down:
                return MoveFocus(1);
            case KeyCode.Up:
                return MoveFocus(-1);
            case KeyCode.Backspace:
                if (LabelPrefix.Length > 0)
                {
                    LabelPrefix = LabelPrefix[..^1];
                    return new SearchEvent.Updated();
                }
                if (Query.Length == 0) return new SearchEvent.Ignored();
                Query = Query[..^1];
                Recompute();
                return new SearchEvent.Updated();
        }

        if (stroke.Character is not { } character) return new SearchEvent.Ignored();

        if (control)
        {
            return character switch
            {
                'n' => MoveFocus(1),
                'p' => MoveFocus(-1),
                _ => new SearchEvent.Ignored(),
            };
        }
        if (stroke.IsRepeat || stroke.Modifiers.HasFlag(Modifiers.Alt) || stroke.Modifiers.HasFlag(Modifiers.Win))
        {
            return new SearchEvent.Ignored();
        }

        if (shift)
        {
            if (char.IsLetter(character)) return TypeLabel(character);
            // Shift-8 is the asterisk, which matches everything.
            if (character != '8') return new SearchEvent.Ignored();
            Query += "*";
        }
        else
        {
            Query += character;
        }
        Recompute();
        return new SearchEvent.Updated();
    }

    private static ClickAction ActionFor(Modifiers modifiers)
    {
        if (modifiers.HasFlag(Modifiers.Shift)) return ClickAction.Right;
        if (modifiers.HasFlag(Modifiers.Control)) return ClickAction.ControlLeft;
        if (modifiers.HasFlag(Modifiers.Alt)) return ClickAction.MoveOnly;
        return ClickAction.Left;
    }

    private SearchEvent MoveFocus(int offset)
    {
        if (Focus is not { } current || Matches.Count == 0) return new SearchEvent.Ignored();
        Focus = ((current + offset) % Matches.Count + Matches.Count) % Matches.Count;
        LabelPrefix = "";
        return new SearchEvent.Updated();
    }

    private SearchEvent TypeLabel(char character)
    {
        var candidate = LabelPrefix + char.ToUpperInvariant(character);
        if (!Labels.Any(label => label.StartsWith(candidate, StringComparison.Ordinal))) return new SearchEvent.Rejected();
        var position = Labels.ToList().IndexOf(candidate);
        if (position >= 0)
        {
            Focus = position;
            LabelPrefix = "";
        }
        else
        {
            LabelPrefix = candidate;
        }
        return new SearchEvent.Updated();
    }

    private void Recompute()
    {
        var normalized = Normalize(Query);
        if (normalized.Length == 0)
        {
            Matches = [];
        }
        else if (normalized is "*" or ";")
        {
            Matches = Enumerable.Range(0, texts.Count).ToList();
        }
        else
        {
            Matches = Enumerable.Range(0, texts.Count)
                .Where(index => texts[index].Any(form => form.Contains(normalized, StringComparison.Ordinal)))
                .ToList();
        }
        Labels = HintLabelGenerator.Labels(Matches.Count, alphabet);
        Focus = Matches.Count == 0 ? null : 0;
        LabelPrefix = "";
    }
}
