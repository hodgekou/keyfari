// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;

namespace Keyfari.App;

internal static class Json
{
    /// <summary>The data files are indented, so a person can read and compare them.</summary>
    public static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Limits for reading files from disk: no comments, and no nesting a real file would never need.</summary>
    public static readonly JsonDocumentOptions Strict = new() { MaxDepth = 16 };
}
