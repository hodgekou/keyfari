// SPDX-License-Identifier: GPL-3.0-only
// The hintability rules are derived from ElementTree.swift in Vimac
// (https://github.com/nchudleigh/vimac), Copyright © 2021 Dexter Leng, licensed under GPL-3.0.

namespace Keyfari.Core;

public enum ElementSource
{
    Window,
    Taskbar,
    /// <summary>An icon in the notification area.</summary>
    Tray,
    /// <summary>Text or an icon found in a screenshot.</summary>
    Vision,
}

/// <summary>UI Automation control type names, as <c>ControlType</c> programmatic names without the prefix.</summary>
public static class Roles
{
    public const string Hyperlink = "Hyperlink";
    public const string Edit = "Edit";
    public const string ComboBox = "ComboBox";
    public const string ListItem = "ListItem";
    public const string DataItem = "DataItem";
    public const string TreeItem = "TreeItem";
    public const string Window = "Window";
    public const string ScrollBar = "ScrollBar";
    public const string Text = "Text";
}

/// <summary>UI Automation patterns an element supports, which stand for the actions it offers.</summary>
public static class Actions
{
    public const string Invoke = "Invoke";
    public const string Toggle = "Toggle";
    public const string SelectionItem = "SelectionItem";
    public const string ExpandCollapse = "ExpandCollapse";
    /// <summary>The element has an MSAA default action, which older controls use instead of the patterns.</summary>
    public const string LegacyDefaultAction = "LegacyDefaultAction";
    public const string ScrollItem = "ScrollItem";
}

/// <summary>
/// An immutable description of one on-screen element. Frames use screen coordinates:
/// physical pixels, origin at the top-left of the primary display, y growing downward.
/// </summary>
public sealed record ElementSnapshot
{
    public ElementSnapshot(
        string role,
        Rect frame,
        Rect? clippedFrame = null,
        IReadOnlyList<string>? actions = null,
        string searchText = "",
        ElementSource source = ElementSource.Window,
        string? stableIdentity = null)
    {
        Role = role;
        Frame = frame;
        ClippedFrame = clippedFrame ?? frame;
        Actions = actions ?? [];
        SearchText = searchText;
        Source = source;
        StableIdentity = stableIdentity;
    }

    public string Role { get; }
    public Rect Frame { get; }
    /// <summary>The part of <see cref="Frame"/> that is not clipped by ancestors.</summary>
    public Rect ClippedFrame { get; }
    public IReadOnlyList<string> Actions { get; }
    public string SearchText { get; }
    public ElementSource Source { get; }
    /// <summary>The element's place in its window's tree, or its automation id, which identifies it when it has no text.</summary>
    public string? StableIdentity { get; }

    /// <summary>Where a click lands and where the label is drawn.</summary>
    public Point ClickPoint
    {
        get
        {
            // A link can wrap over several lines, so its centre may be empty space.
            // Vimac clicks just inside the bottom-left corner instead, which is kept here.
            if (Role == Roles.Hyperlink)
            {
                var point = new Point(Frame.MinX + 5, Frame.MaxY - 5);
                // A link can be clipped by a scroll area. Keep its preferred point when visible,
                // otherwise move it just inside the visible bounds.
                var xInset = Math.Min(1, ClippedFrame.Width / 2);
                var yInset = Math.Min(1, ClippedFrame.Height / 2);
                return new Point(
                    Math.Min(Math.Max(point.X, ClippedFrame.MinX + xInset), ClippedFrame.MaxX - xInset),
                    Math.Min(Math.Max(point.Y, ClippedFrame.MinY + yInset), ClippedFrame.MaxY - yInset));
            }
            return ClippedFrame.Center;
        }
    }

    /// <summary>Roles that take typed text. A click chain stops on them so that typing reaches the field.</summary>
    public bool AcceptsText => Role is Roles.Edit or Roles.ComboBox;

    // Equality compares the actions by content, as Swift's synthesized Equatable does.
    public bool Equals(ElementSnapshot? other) =>
        other is not null
        && Role == other.Role && Frame == other.Frame && ClippedFrame == other.ClippedFrame
        && Actions.SequenceEqual(other.Actions) && SearchText == other.SearchText
        && Source == other.Source && StableIdentity == other.StableIdentity;

    public override int GetHashCode() => HashCode.Combine(Role, Frame, SearchText, Source, StableIdentity);
}

public static class Hintability
{
    /// <summary>Patterns that many elements support and that do not make one worth a label.</summary>
    internal static readonly HashSet<string> IgnoredActions = [Actions.ScrollItem];

    internal static readonly HashSet<string> ExcludedRoles = [Roles.Window, Roles.ScrollBar];

    /// <summary>Rows of a list, table or tree, which stay clickable when nothing inside them is.</summary>
    internal static readonly HashSet<string> RowRoles = [Roles.ListItem, Roles.DataItem, Roles.TreeItem];

    public static bool IsActionable(IEnumerable<string> actions) => actions.Any(action => !IgnoredActions.Contains(action));

    /// <summary>
    /// Returns the indices of the nodes that get a label, in depth-first order from <paramref name="root"/>.
    /// A node is hintable when it has a meaningful action, or when it is a row
    /// with no hintable descendant (so that plain list rows stay clickable).
    /// </summary>
    public static IReadOnlyList<int> HintableIndices(
        IReadOnlyList<string> roles,
        IReadOnlyList<IReadOnlyList<string>> actions,
        IReadOnlyList<IReadOnlyList<int>> children,
        int root)
    {
        if (root < 0 || root >= roles.Count) return [];
        var hintable = new bool[roles.Count];
        var descendantCount = new int[roles.Count];

        // Children before parents, without recursion.
        var order = new List<int>();
        var stack = new List<int> { root };
        while (stack.Count > 0)
        {
            var node = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            order.Add(node);
            stack.AddRange(children[node]);
        }

        for (var position = order.Count - 1; position >= 0; position--)
        {
            var node = order[position];
            var count = 0;
            foreach (var child in children[node])
            {
                count += descendantCount[child] + (hintable[child] ? 1 : 0);
            }
            descendantCount[node] = count;

            if (ExcludedRoles.Contains(roles[node])) continue;
            hintable[node] = IsActionable(actions[node]) || (RowRoles.Contains(roles[node]) && count == 0);
        }

        return order.Where(node => hintable[node]).ToList();
    }
}
