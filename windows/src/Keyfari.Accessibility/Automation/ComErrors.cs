// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using global::Windows.Win32;

namespace Keyfari.Accessibility;

/// <summary>Sorts the exceptions that UI Automation calls throw.</summary>
internal static class ComErrors
{
    /// <summary>
    /// The application did not answer within the timeouts. UIA_E_TIMEOUT has the value of
    /// COR_E_TIMEOUT, so the runtime turns it into a <see cref="TimeoutException"/>.
    /// </summary>
    public static bool IsTimeout(Exception exception) =>
        exception is TimeoutException || exception.HResult == unchecked((int)PInvoke.UIA_E_TIMEOUT);

    /// <summary>
    /// Failures that come from the other end: the element or window is gone, the application is
    /// busy, elevated, or does not implement what was asked. The runtime maps some HRESULTs to
    /// specific exception types, which is why the list is longer than <see cref="COMException"/>.
    /// </summary>
    public static bool IsProviderFailure(Exception exception) =>
        exception is COMException or TimeoutException or UnauthorizedAccessException or InvalidOperationException
            or ArgumentException or NotSupportedException or InvalidCastException or NotImplementedException;
}

internal static class ComObjects
{
    /// <summary>
    /// Releases a runtime callable wrapper now instead of at garbage collection, so a large tree
    /// does not keep thousands of references into another process alive.
    /// </summary>
    public static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}
