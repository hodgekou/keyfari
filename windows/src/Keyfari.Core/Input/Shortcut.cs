// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

/// <summary>A global keyboard shortcut: one key plus modifiers. <see cref="KeyCode"/> is a scan code, as in <see cref="KeyStroke"/>.</summary>
public readonly record struct Shortcut(ushort KeyCode, Modifiers Modifiers)
{
    /// <summary>A shortcut without Ctrl, Alt or the Windows key would swallow ordinary typing.</summary>
    public bool IsUsable => (Modifiers & (Modifiers.Control | Modifiers.Alt | Modifiers.Win)) != 0;

    public bool Matches(KeyStroke stroke) => stroke.KeyCode == KeyCode && stroke.Modifiers == Modifiers;

    /// <summary>The modifier names followed by the key name, one entry per key, as Windows writes them.</summary>
    public IReadOnlyList<string> DisplayParts
    {
        get
        {
            var parts = new List<string>();
            if (Modifiers.HasFlag(Modifiers.Win)) parts.Add("Win");
            if (Modifiers.HasFlag(Modifiers.Control)) parts.Add("Ctrl");
            if (Modifiers.HasFlag(Modifiers.Alt)) parts.Add("Alt");
            if (Modifiers.HasFlag(Modifiers.Shift)) parts.Add("Shift");
            parts.Add(Core.KeyCode.NameOf(KeyCode));
            return parts;
        }
    }

    /// <summary>For example "Ctrl+Shift+Space".</summary>
    public string DisplayString => string.Join("+", DisplayParts);
}

/// <summary>What is kept of the last click made through a label, so it can be made again.</summary>
/// <remarks>
/// It names the element, not a place on screen: the element is looked up again when the click
/// is repeated, so a moved window or a scrolled list does not send the click astray.
/// </remarks>
public sealed record LastClick
{
    private LastClick(string appId, string fingerprint, ClickAction action)
    {
        AppId = appId;
        Fingerprint = fingerprint;
        Action = action;
    }

    /// <summary>The application the element belongs to.</summary>
    public string AppId { get; }
    public string Fingerprint { get; }
    public ClickAction Action { get; }

    /// <summary>Null when the element cannot be told apart, or the action only moved the pointer.</summary>
    public static LastClick? Create(ElementSnapshot element, string appId, ClickAction action)
    {
        if (action == ClickAction.MoveOnly || appId.Length == 0 || StableLabels.Fingerprint(element) is not { } fingerprint) return null;
        return new LastClick(appId, fingerprint, action);
    }

    /// <summary>The position of the same element among <paramref name="elements"/>, or null when it is not there.</summary>
    /// <param name="elements">The elements on screen now.</param>
    /// <param name="appIds">The application each element belongs to, one per element.</param>
    public int? IndexIn(IReadOnlyList<ElementSnapshot> elements, IReadOnlyList<string> appIds)
    {
        for (var index = 0; index < Math.Min(elements.Count, appIds.Count); index++)
        {
            if (appIds[index] == AppId && StableLabels.Fingerprint(elements[index]) == Fingerprint) return index;
        }
        return null;
    }
}
