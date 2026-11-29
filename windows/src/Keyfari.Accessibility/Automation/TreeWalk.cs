// SPDX-License-Identifier: GPL-3.0-only

using global::Windows.Win32.UI.Accessibility;

namespace Keyfari.Accessibility;

/// <summary>Decides what to do with one element: returns whether to visit its children, and the state they get.</summary>
internal delegate bool TreeVisitor<TState>(IUIAutomationElement element, TState state, out TState childState);

/// <summary>
/// Where the children of an element come from: the cache of one big request, or one request per element.
/// <paramref name="areLeaves"/> is set when the source returned descendants found by a search; those are
/// visited without going into their children, which the search already covered.
/// </summary>
internal delegate IUIAutomationElementArray? ChildSource(IUIAutomationElement element, out bool areLeaves);

internal static class TreeWalk
{
    /// <summary>
    /// After this many timeouts in one walk the application is taken to be hung, and asking it
    /// about the remaining elements would only wait longer.
    /// </summary>
    private const int MaximumTimeouts = 3;

    /// <summary>
    /// Visits <paramref name="root"/> and its descendants depth first, each parent before its
    /// children and siblings in order, until <paramref name="budget"/> elements have been visited.
    /// Every element is released once visited, including the root.
    /// </summary>
    public static void Run<TState>(
        IUIAutomationElement root, TState rootState, ChildSource children, int budget,
        CancellationToken cancellationToken, TreeVisitor<TState> visit)
    {
        // An explicit stack: the trees of some applications are deep enough to make recursion risky.
        var stack = new List<(IUIAutomationElement Element, TState State, bool IsLeaf)> { (root, rootState, false) };
        var timeouts = 0;
        try
        {
            while (stack.Count > 0 && budget > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (element, state, isLeaf) = stack[^1];
                stack.RemoveAt(stack.Count - 1);
                budget--;
                try
                {
                    bool descend;
                    TState childState;
                    try
                    {
                        descend = visit(element, state, out childState);
                    }
                    catch (Exception exception) when (ComErrors.IsProviderFailure(exception))
                    {
                        continue;
                    }
                    if (!descend || isLeaf) continue;

                    IUIAutomationElementArray? array;
                    bool areLeaves;
                    try
                    {
                        array = children(element, out areLeaves);
                    }
                    catch (Exception exception) when (ComErrors.IsProviderFailure(exception))
                    {
                        if (ComErrors.IsTimeout(exception) && ++timeouts >= MaximumTimeouts) return;
                        continue;
                    }
                    if (array is null) continue;
                    try
                    {
                        // Pushed in reverse so that the first child is visited first.
                        for (var index = array.Length - 1; index >= 0; index--)
                        {
                            if (array.GetElement(index) is { } child) stack.Add((child, childState, areLeaves));
                        }
                    }
                    catch (Exception exception) when (ComErrors.IsProviderFailure(exception))
                    {
                        // The children read so far are still visited.
                    }
                    finally
                    {
                        ComObjects.Release(array);
                    }
                }
                finally
                {
                    ComObjects.Release(element);
                }
            }
        }
        finally
        {
            foreach (var (element, _, _) in stack) ComObjects.Release(element);
        }
    }
}
