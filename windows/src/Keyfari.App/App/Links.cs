// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;

namespace Keyfari.App;

/// <summary>Opens the addresses of <see cref="Keyfari.Core.ProductCatalog"/>. They go to the default browser; the app loads nothing itself.</summary>
internal static class Links
{
    public static void Open(string address)
    {
        // Only web addresses: the shell would run anything else it is handed.
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            // No browser is set up, or the shell refused. There is nothing to undo.
            Log.Error("The address could not be opened in the browser", exception);
        }
    }
}
