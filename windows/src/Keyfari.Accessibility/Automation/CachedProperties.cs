// SPDX-License-Identifier: GPL-3.0-only

using global::Windows.Win32.UI.Accessibility;
using Keyfari.Core;
using static global::Windows.Win32.UI.Accessibility.UIA_PROPERTY_ID;

namespace Keyfari.Accessibility;

/// <summary>What a hint query needs to know about one element.</summary>
internal readonly record struct HintProperties(
    string Role,
    Rect Frame,
    bool IsOffscreen,
    bool IsEnabled,
    IReadOnlyList<string> Actions,
    string SearchText,
    string? AutomationId,
    bool ClipsChildren)
{
    /// <summary>
    /// Everything is fetched into the cache in the same request as the tree, so reading it costs
    /// no further cross-process calls.
    ///
    /// HelpText is left out on purpose. Microsoft documents that reading it from a SysListView32
    /// control can make the system unstable and lose data, and a cache request cannot leave out
    /// one class of control. FullDescription stands in for the description part of the search text.
    /// </summary>
    public static readonly UIA_PROPERTY_ID[] Ids =
    [
        UIA_BoundingRectanglePropertyId,
        UIA_ControlTypePropertyId,
        UIA_NamePropertyId,
        UIA_FullDescriptionPropertyId,
        UIA_ValueValuePropertyId,
        UIA_IsPasswordPropertyId,
        UIA_AutomationIdPropertyId,
        UIA_IsOffscreenPropertyId,
        UIA_IsEnabledPropertyId,
        UIA_NativeWindowHandlePropertyId,
        UIA_IsInvokePatternAvailablePropertyId,
        UIA_IsTogglePatternAvailablePropertyId,
        UIA_IsSelectionItemPatternAvailablePropertyId,
        UIA_IsExpandCollapsePatternAvailablePropertyId,
        UIA_IsScrollItemPatternAvailablePropertyId,
        UIA_IsScrollPatternAvailablePropertyId,
        UIA_IsLegacyIAccessiblePatternAvailablePropertyId,
        UIA_LegacyIAccessibleDefaultActionPropertyId,
    ];

    /// <summary>Each text part of the search text is cut to this many characters, as on macOS.</summary>
    private const int SearchTextPartLength = 100;

    /// <summary>
    /// Chromium gives text inside a link or button the MSAA default action "click ancestor". The
    /// ancestor gets its own label, so these would only add duplicates.
    /// </summary>
    private const string ClickAncestorAction = "click ancestor";

    private static readonly (UIA_PROPERTY_ID Id, string Action)[] PatternActions =
    [
        (UIA_IsInvokePatternAvailablePropertyId, Keyfari.Core.Actions.Invoke),
        (UIA_IsTogglePatternAvailablePropertyId, Keyfari.Core.Actions.Toggle),
        (UIA_IsSelectionItemPatternAvailablePropertyId, Keyfari.Core.Actions.SelectionItem),
        (UIA_IsExpandCollapsePatternAvailablePropertyId, Keyfari.Core.Actions.ExpandCollapse),
        (UIA_IsScrollItemPatternAvailablePropertyId, Keyfari.Core.Actions.ScrollItem),
    ];

    public static HintProperties Read(IUIAutomationElement element)
    {
        var role = ControlTypeNames.Of(element.CachedControlType);

        var actions = new List<string>(2);
        foreach (var (pattern, action) in PatternActions)
        {
            if (CachedValues.Bool(element, pattern)) actions.Add(action);
        }
        if (CachedValues.Bool(element, UIA_IsLegacyIAccessiblePatternAvailablePropertyId)
            && CachedValues.String(element, UIA_LegacyIAccessibleDefaultActionPropertyId) is { Length: > 0 } defaultAction
            && !defaultAction.Equals(ClickAncestorAction, StringComparison.OrdinalIgnoreCase))
        {
            actions.Add(Keyfari.Core.Actions.LegacyDefaultAction);
        }

        // The value of a password field is never read into the search text, even where a provider would hand it out.
        var isPassword = CachedValues.Bool(element, UIA_IsPasswordPropertyId);
        var searchText = JoinSearchText(
            CachedValues.String(element, UIA_NamePropertyId),
            CachedValues.String(element, UIA_FullDescriptionPropertyId),
            isPassword ? null : CachedValues.String(element, UIA_ValueValuePropertyId));

        // HWND-backed elements are clipped to their window, and scroll containers to their viewport.
        var clipsChildren = role == Roles.Window
            || CachedValues.Bool(element, UIA_IsScrollPatternAvailablePropertyId)
            || CachedValues.Int(element, UIA_NativeWindowHandlePropertyId) != 0;

        return new HintProperties(
            role,
            CachedValues.Frame(element),
            CachedValues.Bool(element, UIA_IsOffscreenPropertyId),
            // Only an explicit "disabled" counts: a provider that never reports the property would otherwise hide everything.
            CachedValues.ExplicitBool(element, UIA_IsEnabledPropertyId) != false,
            actions,
            searchText,
            CachedValues.String(element, UIA_AutomationIdPropertyId) is { } id && !string.IsNullOrWhiteSpace(id) ? id : null,
            clipsChildren);
    }

    /// <summary>Joins the text parts into the text that search mode matches against, as AXDecode.searchText does on macOS.</summary>
    internal static string JoinSearchText(params string?[] parts)
    {
        var kept = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            if (string.IsNullOrEmpty(part)) continue;
            kept.Add(Prefix(part, SearchTextPartLength));
        }
        return string.Join(' ', kept);
    }

    /// <summary>The first characters of <paramref name="text"/>, without splitting a surrogate pair.</summary>
    private static string Prefix(string text, int length)
    {
        if (text.Length <= length) return text;
        if (char.IsHighSurrogate(text[length - 1])) length--;
        return text[..length];
    }
}

/// <summary>What a scroll area query needs to know about one element.</summary>
internal readonly record struct ScrollProperties(Rect Frame, bool IsOffscreen, bool IsScrollable)
{
    public static readonly UIA_PROPERTY_ID[] Ids =
    [
        UIA_BoundingRectanglePropertyId,
        UIA_IsOffscreenPropertyId,
        UIA_IsScrollPatternAvailablePropertyId,
        UIA_ScrollHorizontallyScrollablePropertyId,
        UIA_ScrollVerticallyScrollablePropertyId,
    ];

    public static ScrollProperties Read(IUIAutomationElement element) =>
        new(
            CachedValues.Frame(element),
            CachedValues.Bool(element, UIA_IsOffscreenPropertyId),
            // Many frameworks put a scroll viewer around content that fits; only one that can move counts.
            CachedValues.Bool(element, UIA_IsScrollPatternAvailablePropertyId)
                && (CachedValues.Bool(element, UIA_ScrollHorizontallyScrollablePropertyId)
                    || CachedValues.Bool(element, UIA_ScrollVerticallyScrollablePropertyId)));
}

/// <summary>
/// Reads values from an element's cache. A property the provider does not support comes back as
/// UI Automation's "not supported" object rather than a value, which these treat as absent.
/// </summary>
internal static class CachedValues
{
    public static Rect Frame(IUIAutomationElement element) => TopLevelWindows.ToRect(element.CachedBoundingRectangle);

    public static bool Bool(IUIAutomationElement element, UIA_PROPERTY_ID id) => element.GetCachedPropertyValue(id) is true;

    /// <summary>The value the provider itself reported, or null when it left the property to UI Automation's default.</summary>
    public static bool? ExplicitBool(IUIAutomationElement element, UIA_PROPERTY_ID id) =>
        element.GetCachedPropertyValueEx(id, true) is bool value ? value : null;

    public static int Int(IUIAutomationElement element, UIA_PROPERTY_ID id) => element.GetCachedPropertyValue(id) is int value ? value : 0;

    public static string? String(IUIAutomationElement element, UIA_PROPERTY_ID id) => element.GetCachedPropertyValue(id) as string;
}
