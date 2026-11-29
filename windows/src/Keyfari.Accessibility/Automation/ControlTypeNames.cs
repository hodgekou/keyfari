// SPDX-License-Identifier: GPL-3.0-only

using global::Windows.Win32.UI.Accessibility;

namespace Keyfari.Accessibility;

/// <summary>Turns control type ids into the programmatic names that <see cref="Keyfari.Core.Roles"/> uses.</summary>
internal static class ControlTypeNames
{
    private const string Prefix = "UIA_";
    private const string Suffix = "ControlTypeId";
    private const string Fallback = "Custom";

    private static readonly Dictionary<UIA_CONTROLTYPE_ID, string> Names = Build();

    /// <summary>The name, such as "Button" for <c>UIA_ButtonControlTypeId</c>; "Custom" for an id this build does not know.</summary>
    public static string Of(UIA_CONTROLTYPE_ID id) => Names.TryGetValue(id, out var name) ? name : Fallback;

    private static Dictionary<UIA_CONTROLTYPE_ID, string> Build()
    {
        // The generated enum names follow UIA_<Name>ControlTypeId, where <Name> is the programmatic name.
        var names = new Dictionary<UIA_CONTROLTYPE_ID, string>();
        foreach (var id in Enum.GetValues<UIA_CONTROLTYPE_ID>())
        {
            var name = Enum.GetName(id);
            if (name is null || !name.StartsWith(Prefix, StringComparison.Ordinal) || !name.EndsWith(Suffix, StringComparison.Ordinal)) continue;
            names.TryAdd(id, name[Prefix.Length..^Suffix.Length]);
        }
        return names;
    }
}
