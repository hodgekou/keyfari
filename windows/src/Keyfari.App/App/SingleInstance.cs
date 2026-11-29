// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Principal;

namespace Keyfari.App;

/// <summary>
/// Keeps one Keyfari running per user. Opening the app again, from the Start menu for example,
/// tells the running one to open its settings: with the notification area icon hidden, that is
/// the way back to them, as reopening the app is on macOS.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex mutex;
    private readonly EventWaitHandle openSettings;
    private RegisteredWaitHandle? registration;

    private SingleInstance(Mutex mutex, EventWaitHandle openSettings)
    {
        this.mutex = mutex;
        this.openSettings = openSettings;
    }

    // "Local\" keeps the names inside the sign-in session; the user's SID keeps two accounts
    // in one session, as with "Run as different user", apart.
    private static string Suffix => WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
    private static string MutexName => $@"Local\Keyfari.Instance.{Suffix}";
    private static string EventName => $@"Local\Keyfari.OpenSettings.{Suffix}";

    /// <summary>Claims the instance, or returns null when another Keyfari of this user runs already.</summary>
    public static SingleInstance? TryAcquire()
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return null;
        }
        // Created before anything slow happens, so a second launch right after this one finds it.
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        return new SingleInstance(mutex, signal);
    }

    /// <summary>Asks the running instance to open its settings. Returns false when there is none to ask.</summary>
    public static bool SignalRunning()
    {
        if (!EventWaitHandle.TryOpenExisting(EventName, out var signal)) return false;
        using (signal)
        {
            return signal.Set();
        }
    }

    /// <summary>Calls <paramref name="onSignal"/> on a pool thread each time another launch asks for the settings.</summary>
    public void Listen(Action onSignal)
    {
        registration = ThreadPool.RegisterWaitForSingleObject(
            openSettings, (_, _) => onSignal(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>Must run on the thread that called <see cref="TryAcquire"/>, which owns the mutex.</summary>
    public void Dispose()
    {
        registration?.Unregister(null);
        openSettings.Dispose();
        try
        {
            mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Not owned by this thread any more; closing the handle frees it all the same.
        }
        mutex.Dispose();
    }
}
