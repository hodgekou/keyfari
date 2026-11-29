// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using System.Text.Json.Nodes;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>Keeps the usage counts in the data folder, on this computer only. The counting lives in <see cref="UsageLedger"/>.</summary>
internal sealed class UsageStore
{
    /// <summary>Years of daily counts for hundreds of applications stay far below this.</summary>
    private const int MaximumFileSize = 2_000_000;

    private UsageStore(UsageLedger ledger)
    {
        Ledger = ledger;
    }

    public UsageLedger Ledger { get; private set; }

    public static UsageStore Load()
    {
        var text = AtomicFile.Read(DataFolder.PathOf(DataFolder.UsageFile), MaximumFileSize);
        if (text is null) return new UsageStore(new UsageLedger());
        try
        {
            return new UsageStore(UsageLedger.FromJson(JsonNode.Parse(text, documentOptions: Json.Strict)));
        }
        catch (JsonException)
        {
            return new UsageStore(new UsageLedger());
        }
    }

    public void Record(string appId, int clicks, bool isNewAction)
    {
        Ledger.Record(appId, clicks, isNewAction, DateOnly.FromDateTime(DateTime.Now));
        AtomicFile.Write(DataFolder.PathOf(DataFolder.UsageFile), Ledger.ToJson().ToJsonString(Json.Indented));
    }

    public void Clear()
    {
        Ledger = new UsageLedger();
        AtomicFile.Delete(DataFolder.PathOf(DataFolder.UsageFile));
    }
}
