// SPDX-License-Identifier: GPL-3.0-only
// The node rules follow TreeTraversal.swift, whose traversal strategies are derived from
// TraverseGenericElementService.swift in Vimac (https://github.com/nchudleigh/vimac),
// Copyright © 2020 Dexter Leng, licensed under GPL-3.0.

using global::Windows.Win32.UI.Accessibility;
using Keyfari.Core;

namespace Keyfari.Accessibility;

/// <summary>The visible elements below one root, as read from UI Automation. Node 0 is the root.</summary>
internal sealed class ElementTree
{
    internal readonly record struct Node(
        string Role, Rect Frame, Rect ClippedFrame, IReadOnlyList<string> Actions, string SearchText, string? AutomationId);

    private readonly record struct WalkState(int Parent, Rect Clip);

    private readonly List<Node> nodes = [];
    private readonly List<List<int>> children = [];

    public int Count => nodes.Count;

    public Node this[int index] => nodes[index];

    /// <summary>
    /// Reads the tree below <paramref name="root"/>, which is released afterwards. Elements that are
    /// off screen or entirely clipped away are left out with their subtrees, as on macOS. Elements
    /// without a size or that are disabled are left out themselves and their children take their
    /// place: layout containers in several frameworks report no size although their children have
    /// one, and the children of a disabled element are checked one by one rather than assumed disabled.
    /// The window frame is the first clip: nothing outside it can be seen or clicked.
    /// </summary>
    public static ElementTree Read(IUIAutomationElement root, Rect clip, ChildSource childSource, int budget, CancellationToken cancellationToken)
    {
        var tree = new ElementTree();
        TreeWalk.Run(root, new WalkState(-1, clip), childSource, budget, cancellationToken,
            (IUIAutomationElement element, WalkState state, out WalkState childState) =>
            {
                childState = state;
                var properties = HintProperties.Read(element);

                if (state.Parent < 0)
                {
                    // The root is always kept, as the anchor of the tree, and the window clips everything in it.
                    var rootClip = state.Clip.IsEmpty ? properties.Frame : state.Clip;
                    var rootFrame = properties.Frame.IsEmpty ? rootClip : properties.Frame;
                    var visible = rootFrame.Intersection(rootClip) is { IsEmpty: false } overlap ? overlap : rootFrame;
                    childState = new WalkState(tree.Add(properties, rootFrame, visible, -1), visible);
                    return true;
                }

                if (properties.IsOffscreen) return false;
                if (properties.Frame.IsEmpty) return true;
                if (properties.Frame.Intersection(state.Clip) is not { IsEmpty: false } clipped) return false;

                var clipForChildren = properties.ClipsChildren ? clipped : state.Clip;
                if (!properties.IsEnabled)
                {
                    childState = state with { Clip = clipForChildren };
                    return true;
                }
                childState = new WalkState(tree.Add(properties, properties.Frame, clipped, state.Parent), clipForChildren);
                return true;
            });
        return tree;
    }

    private int Add(HintProperties properties, Rect frame, Rect clippedFrame, int parent)
    {
        var index = nodes.Count;
        nodes.Add(new Node(properties.Role, frame, clippedFrame, properties.Actions, properties.SearchText, properties.AutomationId));
        children.Add([]);
        if (parent >= 0) children[parent].Add(index);
        return index;
    }

    /// <summary>The nodes that get a label, in depth-first tree order.</summary>
    public List<int> HintableIndices()
    {
        if (nodes.Count == 0) return [];
        var indices = Hintability.HintableIndices(
            nodes.Select(node => node.Role).ToList(),
            nodes.Select(node => node.Actions).ToList(),
            children.Select(list => (IReadOnlyList<int>)list).ToList(),
            0).ToList();
        // Nodes are recorded parents first and siblings in order, so ascending indices are tree order.
        indices.Sort();
        return indices;
    }

    /// <summary>
    /// What identifies each node across activations when it has no text: its automation id where
    /// that is unique in the tree, otherwise its place in the tree, written as the roles on the way
    /// down from the root, each with its position among the siblings of the same role, such as
    /// <c>Window[0]/ToolBar[0]/Button[2]</c>. Like the macOS version it leaves out all text, which
    /// changes with the document.
    /// </summary>
    public string[] StableIdentities(string prefix)
    {
        var identities = new string[nodes.Count];
        if (nodes.Count == 0) return identities;

        var paths = new string[nodes.Count];
        paths[0] = $"{prefix}{nodes[0].Role}[0]";
        // A node is recorded before its descendants, so every parent's path exists when it is needed.
        var positions = new Dictionary<string, int>();
        for (var index = 0; index < nodes.Count; index++)
        {
            positions.Clear();
            foreach (var child in children[index])
            {
                var role = nodes[child].Role;
                var position = positions.GetValueOrDefault(role);
                positions[role] = position + 1;
                paths[child] = $"{paths[index]}/{role}[{position}]";
            }
        }

        // Lists and templated controls often repeat one automation id in every item, which then identifies nothing.
        var idCounts = nodes
            .Where(node => node.AutomationId is not null)
            .GroupBy(node => node.AutomationId!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        for (var index = 0; index < nodes.Count; index++)
        {
            var id = nodes[index].AutomationId;
            identities[index] = id is not null && idCounts[id] == 1 ? $"{prefix}#{id}" : paths[index];
        }
        return identities;
    }

    public ElementSnapshot Snapshot(int index, ElementSource source, string stableIdentity)
    {
        var node = nodes[index];
        return new ElementSnapshot(node.Role, node.Frame, node.ClippedFrame, node.Actions, node.SearchText, source, stableIdentity);
    }
}
