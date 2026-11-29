// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.Security;
using global::Windows.Win32.UI.WindowsAndMessaging;

namespace Keyfari.Accessibility;

/// <summary>
/// Some applications (Firefox, older Office, many owner-drawn controls) expose their interface only
/// while a screen reader is running, which they learn from this flag. The flag is system-wide, so
/// Keyfari only ever clears what it set: it leaves the flag alone when something else turned it on,
/// and keeps a marker file while the flag is its own so that a run that crashed can be cleaned up.
///
/// The flag is changed without SPIF_UPDATEINIFILE, so it is not saved in the profile and ends with the
/// logon session. The marker therefore records which session it belongs to; a marker left by an
/// earlier session is dropped without touching the flag, which by then may be a screen reader's.
/// </summary>
public static unsafe partial class ScreenReaderFlag
{
    private static readonly Lock Gate = new();
    private static bool setByThisRun;

    private static string MarkerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Keyfari", "data", "screen-reader-flag");

    public static partial void Enable()
    {
        lock (Gate)
        {
            if (setByThisRun) return;
            var session = LogonSession.Current();
            var marker = ReadMarker();
            if (marker is { } previous && previous.Matches(session))
            {
                // An earlier run in this session set the flag and ended without clearing it, so it is still Keyfari's.
                setByThisRun = Set(true);
                return;
            }
            if (marker is not null) DeleteMarker();

            // A screen reader or another tool set it: it is theirs to clear.
            if (IsSet()) return;
            // Without a marker a crash would leave the flag set for the rest of the session.
            if (!WriteMarker(session)) return;
            if (!Set(true))
            {
                DeleteMarker();
                return;
            }
            setByThisRun = true;
        }
    }

    public static partial void RestoreIfSet()
    {
        lock (Gate)
        {
            var marker = ReadMarker();
            if (setByThisRun || (marker is { } previous && previous.Matches(LogonSession.Current())))
            {
                Set(false);
            }
            if (marker is not null) DeleteMarker();
            setByThisRun = false;
        }
    }

    private static bool IsSet()
    {
        BOOL value = false;
        return PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETSCREENREADER, 0, &value, 0) && value;
    }

    /// <summary>SPIF_SENDCHANGE broadcasts WM_SETTINGCHANGE so that running applications notice.</summary>
    private static bool Set(bool on) =>
        PInvoke.SystemParametersInfo(
            SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETSCREENREADER, on ? 1u : 0u, null,
            SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_SENDCHANGE);

    private static LogonSession? ReadMarker()
    {
        try
        {
            var file = new FileInfo(MarkerPath);
            // The file is a few dozen bytes; anything else was not written by Keyfari.
            if (!file.Exists) return null;
            if (file.Length > 256) return LogonSession.Unknown;
            return LogonSession.Parse(File.ReadAllText(file.FullName)) ?? LogonSession.Unknown;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool WriteMarker(LogonSession session)
    {
        try
        {
            var path = MarkerPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, session.Serialize());
            File.Move(temporary, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void DeleteMarker()
    {
        try
        {
            File.Delete(MarkerPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A marker that cannot be deleted is matched against the session next time, which is still safe.
        }
    }

    /// <summary>
    /// Identifies one logon session: its logon id is unique until the system restarts, and the boot
    /// time tells restarts apart.
    /// </summary>
    private readonly record struct LogonSession(long BootTime, ulong LogonId)
    {
        /// <summary>The boot time is derived from the clock, which may be adjusted while the system runs.</summary>
        private const long BootTimeTolerance = 300;

        /// <summary>A marker that cannot be read. It matches no session, so the flag is left alone.</summary>
        public static readonly LogonSession Unknown = new(0, 0);

        public bool Matches(LogonSession other) =>
            LogonId != 0 && LogonId == other.LogonId && Math.Abs(BootTime - other.BootTime) <= BootTimeTolerance;

        public static LogonSession Current() =>
            new(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Environment.TickCount64 / 1000, CurrentLogonId());

        public string Serialize() =>
            string.Create(CultureInfo.InvariantCulture, $"boot={BootTime}\nlogon={LogonId:x16}\n");

        public static LogonSession? Parse(string text)
        {
            long? boot = null;
            ulong? logon = null;
            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var separator = line.IndexOf('=');
                if (separator <= 0) return null;
                var key = line[..separator];
                var value = line[(separator + 1)..];
                if (key == "boot" && long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var b)) boot = b;
                else if (key == "logon" && ulong.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var l)) logon = l;
                else return null;
            }
            return boot is { } bootTime && logon is { } logonId ? new LogonSession(bootTime, logonId) : null;
        }

        /// <summary>The authentication id of Keyfari's own token, which every process of the logon shares.</summary>
        private static ulong CurrentLogonId()
        {
            HANDLE token;
            if (!PInvoke.OpenProcessToken(PInvoke.GetCurrentProcess(), TOKEN_ACCESS_MASK.TOKEN_QUERY, &token)) return 0;
            try
            {
                TOKEN_STATISTICS statistics;
                uint length;
                if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenStatistics, &statistics, (uint)sizeof(TOKEN_STATISTICS), &length))
                {
                    return 0;
                }
                return ((ulong)(uint)statistics.AuthenticationId.HighPart << 32) | statistics.AuthenticationId.LowPart;
            }
            finally
            {
                PInvoke.CloseHandle(token);
            }
        }
    }
}
