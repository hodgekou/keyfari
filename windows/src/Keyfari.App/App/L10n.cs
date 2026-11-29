// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>The language the interface is shown in, and the function that translates into it.</summary>
internal static class L10n
{
    /// <summary>The language <see cref="Tr(string)"/> translates into. Set from the settings, on the UI thread.</summary>
    public static Language CurrentLanguage { get; private set; } = Language.English;

    /// <summary>Raised after <see cref="CurrentLanguage"/> changed, so open windows can rebuild their text.</summary>
    public static event Action? LanguageChanged;

    /// <summary>Follows the language chosen in the settings; "System" follows the Windows display language.</summary>
    public static void Apply(AppLanguage chosen)
    {
        var resolved = chosen.Resolved([CultureInfo.CurrentUICulture.Name, CultureInfo.InstalledUICulture.Name]);
        if (resolved == CurrentLanguage) return;
        CurrentLanguage = resolved;
        LanguageChanged?.Invoke();
    }

    /// <summary>Translates interface text. The English text is the key.</summary>
    public static string Tr(string english) => Localizer.Text(english, CurrentLanguage);

    /// <summary>Translates a composite format string, such as "{0} clicks", and fills in its arguments.</summary>
    public static string Tr(string english, params object[] arguments) => Localizer.Text(english, CurrentLanguage, arguments);
}
