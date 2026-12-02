// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core;

/// <summary>
/// Comparable semantic version such as <c>0.2.1</c> or <c>1.0.0-beta.1</c>.
/// Numeric core components ignore trailing zeros (<c>1.0</c> equals <c>1.0.0</c>); prerelease
/// versions sort before the matching release.
/// </summary>
public sealed class UpdateVersion : IEquatable<UpdateVersion>, IComparable<UpdateVersion>
{
    public string RawValue { get; }
    public IReadOnlyList<int> Core { get; }
    public IReadOnlyList<string> Prerelease { get; }

    private UpdateVersion(string rawValue, int[] core, string[] prerelease)
    {
        RawValue = rawValue;
        Core = core;
        Prerelease = prerelease;
    }

    public static UpdateVersion? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V')) trimmed = trimmed[1..];
        if (trimmed.Length == 0) return null;

        var plusIndex = trimmed.IndexOf('+');
        var withoutBuild = plusIndex >= 0 ? trimmed[..plusIndex] : trimmed;
        var dashIndex = withoutBuild.IndexOf('-');
        var coreText = dashIndex >= 0 ? withoutBuild[..dashIndex] : withoutBuild;
        if (coreText.Length == 0) return null;

        var rawSegments = coreText.Split('.');
        var core = new int[rawSegments.Length];
        for (var i = 0; i < rawSegments.Length; i++)
        {
            var segment = rawSegments[i];
            if (segment.Length == 0 || !segment.All(char.IsAsciiDigit) || !int.TryParse(segment, out var number) || number < 0)
            {
                return null;
            }
            core[i] = number;
        }

        string[] prerelease;
        if (dashIndex >= 0)
        {
            var preText = withoutBuild[(dashIndex + 1)..];
            if (preText.Length == 0) return null;
            prerelease = preText.Split('.');
            if (prerelease.Any(part => part.Length == 0)) return null;
        }
        else
        {
            prerelease = [];
        }

        return new UpdateVersion(trimmed, core, prerelease);
    }

    public int CompareTo(UpdateVersion? other)
    {
        if (other is null) return 1;
        var count = Math.Max(Core.Count, other.Core.Count);
        for (var i = 0; i < count; i++)
        {
            var left = i < Core.Count ? Core[i] : 0;
            var right = i < other.Core.Count ? other.Core[i] : 0;
            if (left != right) return left.CompareTo(right);
        }

        var leftHasPre = Prerelease.Count > 0;
        var rightHasPre = other.Prerelease.Count > 0;
        if (!leftHasPre && !rightHasPre) return 0;
        if (!leftHasPre) return 1;
        if (!rightHasPre) return -1;

        var preCount = Math.Max(Prerelease.Count, other.Prerelease.Count);
        for (var i = 0; i < preCount; i++)
        {
            if (i >= Prerelease.Count) return -1;
            if (i >= other.Prerelease.Count) return 1;
            var left = Prerelease[i];
            var right = other.Prerelease[i];
            if (string.Equals(left, right, StringComparison.Ordinal)) continue;
            if (int.TryParse(left, out var leftNum) && int.TryParse(right, out var rightNum))
            {
                return leftNum.CompareTo(rightNum);
            }
            return string.Compare(left, right, StringComparison.Ordinal);
        }
        return 0;
    }

    public bool Equals(UpdateVersion? other) => other is not null && CompareTo(other) == 0;

    public override bool Equals(object? obj) => obj is UpdateVersion other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        var lastNonZero = Core.Count - 1;
        while (lastNonZero > 0 && Core[lastNonZero] == 0) lastNonZero--;
        for (var i = 0; i <= lastNonZero; i++) hash.Add(Core[i]);
        foreach (var part in Prerelease) hash.Add(part, StringComparer.Ordinal);
        return hash.ToHashCode();
    }

    public override string ToString() => RawValue;

    public static bool operator ==(UpdateVersion? left, UpdateVersion? right) => Equals(left, right);
    public static bool operator !=(UpdateVersion? left, UpdateVersion? right) => !Equals(left, right);
    public static bool operator <(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) < 0;
    public static bool operator <=(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) <= 0;
    public static bool operator >(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) > 0;
    public static bool operator >=(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) >= 0;
}

/// <summary>Metadata describing one full release package for the current Windows architecture.</summary>
public sealed record UpdatePackageInfo(
    UpdateVersion Version,
    string FileName,
    string? Sha256,
    string? Sha1,
    long Size)
{
    /// <summary>Whether two descriptors represent the same release package and digest.</summary>
    public bool Matches(UpdatePackageInfo other)
    {
        if (Version != other.Version) return false;
        if (!string.Equals(FileName, other.FileName, StringComparison.OrdinalIgnoreCase)) return false;
        if (Size > 0 && other.Size > 0 && Size != other.Size) return false;
        if (!string.IsNullOrWhiteSpace(Sha256) && !string.IsNullOrWhiteSpace(other.Sha256))
        {
            return string.Equals(Sha256, other.Sha256, StringComparison.OrdinalIgnoreCase);
        }
        if (!string.IsNullOrWhiteSpace(Sha1) && !string.IsNullOrWhiteSpace(other.Sha1))
        {
            return string.Equals(Sha1, other.Sha1, StringComparison.OrdinalIgnoreCase);
        }
        return true;
    }
}

public enum RemoteCheckKind
{
    UpdateAvailable,
    UpToDate,
    OfflineOrFailed,
}

public sealed record RemoteCheckResult(RemoteCheckKind Kind, UpdatePackageInfo? Target = null, string? ErrorMessage = null)
{
    public static RemoteCheckResult Available(UpdatePackageInfo target) => new(RemoteCheckKind.UpdateAvailable, target);
    public static RemoteCheckResult UpToDate() => new(RemoteCheckKind.UpToDate);
    public static RemoteCheckResult Offline(string message) => new(RemoteCheckKind.OfflineOrFailed, ErrorMessage: message);
}

public enum CheckDecisionKind
{
    UpToDate,
    Ready,
    Download,
    Offline,
}

public sealed record CheckDecision(
    CheckDecisionKind Kind,
    UpdatePackageInfo? Package = null,
    bool ShouldPrompt = false,
    bool CleanupStaged = false,
    string? ErrorMessage = null);

public enum PreInstallDecisionKind
{
    InstallStaged,
    PrepareNewerAndReprompt,
    AlreadyUpToDate,
    OfflineKeepCache,
}

public sealed record PreInstallDecision(PreInstallDecisionKind Kind, UpdatePackageInfo? Package = null);

/// <summary>Pure update planning and cache-cleanup rules shared by the Windows updater and unit tests.</summary>
public static class UpdatePolicy
{
    public static CheckDecision DecideAfterCheck(
        UpdateVersion currentVersion,
        RemoteCheckResult result,
        UpdatePackageInfo? staged,
        UpdateVersion? lastPromptedVersion,
        bool userInitiated)
    {
        var validStaged = staged is not null && staged.Version > currentVersion ? staged : null;
        return result.Kind switch
        {
            RemoteCheckKind.UpToDate => new CheckDecision(CheckDecisionKind.UpToDate, CleanupStaged: staged is not null),
            RemoteCheckKind.OfflineOrFailed => new CheckDecision(
                CheckDecisionKind.Offline,
                Package: validStaged,
                ErrorMessage: result.ErrorMessage),
            RemoteCheckKind.UpdateAvailable when result.Target is { } target =>
                target.Version <= currentVersion
                    ? new CheckDecision(CheckDecisionKind.UpToDate, CleanupStaged: staged is not null)
                    : validStaged is not null && validStaged.Matches(target)
                        ? new CheckDecision(
                            CheckDecisionKind.Ready,
                            Package: validStaged,
                            ShouldPrompt: userInitiated || lastPromptedVersion != validStaged.Version)
                        : new CheckDecision(CheckDecisionKind.Download, Package: target),
            _ => new CheckDecision(CheckDecisionKind.UpToDate, CleanupStaged: staged is not null),
        };
    }

    public static PreInstallDecision DecideBeforeInstall(
        UpdateVersion currentVersion,
        UpdatePackageInfo staged,
        RemoteCheckResult recheck)
    {
        return recheck.Kind switch
        {
            RemoteCheckKind.OfflineOrFailed => new PreInstallDecision(PreInstallDecisionKind.OfflineKeepCache, staged),
            RemoteCheckKind.UpToDate => new PreInstallDecision(PreInstallDecisionKind.AlreadyUpToDate),
            RemoteCheckKind.UpdateAvailable when recheck.Target is { } latest =>
                latest.Version <= currentVersion
                    ? new PreInstallDecision(PreInstallDecisionKind.AlreadyUpToDate)
                    : staged.Matches(latest)
                        ? new PreInstallDecision(PreInstallDecisionKind.InstallStaged, staged)
                        : new PreInstallDecision(PreInstallDecisionKind.PrepareNewerAndReprompt, latest),
            _ => new PreInstallDecision(PreInstallDecisionKind.AlreadyUpToDate),
        };
    }

    /// <summary>
    /// Returns temporary and obsolete package files inside Velopack's packages folder that can be
    /// removed safely while keeping the active staged package and the currently installed base package.
    /// </summary>
    public static IReadOnlyList<string> ObsoletePackageFiles(
        IEnumerable<string> fileNames,
        UpdateVersion currentVersion,
        string? activeStagedFileName)
    {
        var remove = new List<string>();
        var currentPrefix = $"Keyfari-{currentVersion.RawValue}-";
        foreach (var fileName in fileNames)
        {
            if (string.IsNullOrWhiteSpace(fileName)) continue;
            if (fileName.EndsWith(".partial", StringComparison.OrdinalIgnoreCase)
                || fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
            {
                remove.Add(fileName);
                continue;
            }
            if (!fileName.EndsWith(".nupkg", StringComparison.OrdinalIgnoreCase))
            {
                // Leave Velopack lock files and release metadata untouched.
                continue;
            }
            if (activeStagedFileName is not null
                && string.Equals(fileName, activeStagedFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (fileName.StartsWith(currentPrefix, StringComparison.OrdinalIgnoreCase)
                && fileName.EndsWith("-full.nupkg", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            remove.Add(fileName);
        }
        return remove;
    }
}
