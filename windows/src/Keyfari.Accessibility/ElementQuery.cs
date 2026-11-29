// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using Keyfari.Core;

namespace Keyfari.Accessibility;

/// <summary>
/// The query thread: one thread in the multithreaded apartment that owns the UI Automation client
/// and runs the requests one after another. UI Automation clients must not run on a UI thread,
/// and keeping every COM object on one thread means none is used where it was not created.
/// </summary>
public sealed partial class ElementQuery
{
    /// <summary>How long <see cref="Dispose"/> waits for a request in progress before leaving the thread to finish alone.</summary>
    private static readonly TimeSpan DisposeWait = TimeSpan.FromSeconds(1);

    private readonly Lock gate = new();
    private readonly BlockingCollection<WorkItem> queue = [];
    private Thread? thread;
    private volatile bool disposed;

    public partial Task<IReadOnlyList<QueriedElement>> QueryWindowAsync(WindowInfo window, int nodeBudget, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(window);
        return Enqueue((client, token) => client.QueryWindow(window, nodeBudget > 0 ? nodeBudget : NodeBudget, token), cancellationToken);
    }

    public partial Task<IReadOnlyList<QueriedElement>> QueryTaskbarAsync(CancellationToken cancellationToken) =>
        Enqueue((client, token) => client.QueryTaskbar(token), cancellationToken);

    public partial Task<IReadOnlyList<Rect>> QueryScrollAreasAsync(WindowInfo window, int maximumAreas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(window);
        return Enqueue((client, token) => client.QueryScrollAreas(window, maximumAreas, NodeBudget, token), cancellationToken);
    }

    public partial void Dispose()
    {
        Thread? running;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            queue.CompleteAdding();
            running = thread;
        }
        // Requests still queued are failed by the thread; the one in progress is bounded by the timeouts.
        if (running is not null && running != Thread.CurrentThread) running.Join(DisposeWait);
    }

    private Task<T> Enqueue<T>(Func<AutomationClient, CancellationToken, T> work, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<T>(cancellationToken);
        var item = new WorkItem<T>(work, cancellationToken);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (thread is null)
            {
                thread = new Thread(Run) { IsBackground = true, Name = "Keyfari UI Automation" };
                thread.SetApartmentState(ApartmentState.MTA);
                thread.Start();
            }
            queue.Add(item);
        }
        return item.Task;
    }

    private void Run()
    {
        AutomationClient? client = null;
        try
        {
            foreach (var item in queue.GetConsumingEnumerable())
            {
                if (disposed)
                {
                    item.Fail(new ObjectDisposedException(nameof(ElementQuery)));
                    continue;
                }
                if (item.IsFinished) continue;
                try
                {
                    // Created on first use, so that an ElementQuery that is never asked costs nothing.
                    client ??= new AutomationClient();
                    client.ApplyTimeout(Timeout);
                }
                catch (Exception exception)
                {
                    item.Fail(exception);
                    continue;
                }
                item.Execute(client);
            }
        }
        finally
        {
            client?.Dispose();
            queue.Dispose();
        }
    }

    private abstract class WorkItem
    {
        public abstract bool IsFinished { get; }

        public abstract void Execute(AutomationClient client);

        public abstract void Fail(Exception exception);
    }

    /// <summary>
    /// One request. Its task completes on the query thread, and continuations run asynchronously
    /// so that none of them runs on the query thread. Cancellation completes the task at once,
    /// even while the request waits for an application; the request itself stops at its next check.
    /// </summary>
    private sealed class WorkItem<T> : WorkItem
    {
        private readonly TaskCompletionSource<T> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Func<AutomationClient, CancellationToken, T> work;
        private readonly CancellationToken cancellationToken;
        private readonly CancellationTokenRegistration registration;

        public WorkItem(Func<AutomationClient, CancellationToken, T> work, CancellationToken cancellationToken)
        {
            this.work = work;
            this.cancellationToken = cancellationToken;
            registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        }

        public Task<T> Task => completion.Task;

        public override bool IsFinished
        {
            get
            {
                if (!completion.Task.IsCompleted) return false;
                registration.Dispose();
                return true;
            }
        }

        public override void Execute(AutomationClient client)
        {
            try
            {
                completion.TrySetResult(work(client, cancellationToken));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                completion.TrySetCanceled(cancellationToken);
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
            finally
            {
                registration.Dispose();
            }
        }

        public override void Fail(Exception exception)
        {
            completion.TrySetException(exception);
            registration.Dispose();
        }
    }
}
