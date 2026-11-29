// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.Security;
using global::Windows.Win32.System.Threading;
using Keyfari.Core;
using Microsoft.Win32.SafeHandles;

namespace Keyfari.Accessibility;

public static unsafe partial class Windows
{
    /// <summary>Package family names are at most 64 + 1 + 13 characters; the margin covers the terminator.</summary>
    private const int PackageFamilyNameCapacity = 128;

    public static partial bool IsElevated(int processId)
    {
        // Windows refuses input sent to a process at a higher integrity level, so a process that
        // cannot even be inspected is treated as one that cannot be operated.
        using var process = OpenForQuery(processId);
        if (process is null) return true;
        if (!PInvoke.OpenProcessToken(process, TOKEN_ACCESS_MASK.TOKEN_QUERY, out var token)) return true;
        using (token)
        {
            TOKEN_ELEVATION elevation;
            if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenElevation, &elevation, (uint)sizeof(TOKEN_ELEVATION), out _))
            {
                return true;
            }
            return elevation.TokenIsElevated != 0;
        }
    }

    public static partial string AppIdOf(int processId)
    {
        using var process = OpenForQuery(processId);
        if (process is null) return "";
        return AppIdentity.Of(PackageFamilyName(process), ImagePath(process));
    }

    /// <summary>
    /// PROCESS_QUERY_LIMITED_INFORMATION is granted for elevated processes too, which is what lets a
    /// normal process tell that another one is elevated.
    /// </summary>
    private static SafeFileHandle? OpenForQuery(int processId)
    {
        if (processId <= 0) return null;
        var handle = PInvoke.OpenProcess_SafeHandle(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);
        if (!handle.IsInvalid) return handle;
        handle.Dispose();
        return null;
    }

    private static string? PackageFamilyName(SafeHandle process)
    {
        Span<char> buffer = stackalloc char[PackageFamilyNameCapacity];
        var length = (uint)buffer.Length;
        // Unpackaged processes answer APPMODEL_ERROR_NO_PACKAGE.
        if (PInvoke.GetPackageFamilyName(process, ref length, buffer) != WIN32_ERROR.ERROR_SUCCESS) return null;
        var name = buffer[..(int)Math.Min(length, (uint)buffer.Length)];
        var terminator = name.IndexOf('\0');
        if (terminator >= 0) name = name[..terminator];
        return name.IsEmpty ? null : new string(name);
    }

    private static string? ImagePath(SafeHandle process)
    {
        // Paths are almost always short; long-path-aware installs can reach 32767 characters.
        foreach (var capacity in (ReadOnlySpan<int>)[1024, 32768])
        {
            var buffer = new char[capacity];
            var size = (uint)buffer.Length;
            if (PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buffer, ref size))
            {
                return new string(buffer, 0, (int)Math.Min(size, (uint)buffer.Length));
            }
            if (Marshal.GetLastPInvokeError() != (int)WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER) return null;
        }
        return null;
    }
}
