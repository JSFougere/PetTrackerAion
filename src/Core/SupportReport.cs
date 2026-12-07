using System.Text.Json;

namespace PetTracker;

// Explicit allowlist: never serialize the worker view, message samples, event
// text or exceptions into a report intended to be shared with another person.
public static class SupportReport
{
    static string? FaultCategory(string? reason) => reason switch
    {
        null => null,
        "Decoder buffer limit exceeded" or "Invalid compressed stream" or
        "Invalid frame length inside compressed block" or "Invalid frame boundary inside compressed block" or
        "Invalid nested compression header" or "Invalid nested compression size" or "Invalid nested compressed block" or
        "Unexpected soul batch layout" or "Unsupported soul batch entry" or "Unexpected collection snapshot" => reason,
        _ => "Unclassified decoder failure"
    };

    public static string Create(WorkerView view, string version)
    {
        var h = view.Health;
        var now = DateTimeOffset.UtcNow;
        var stocks = (view.Market ?? Array.Empty<MarketStock>()).Where(s => s.Fresh(now)).ToArray();
        return JsonSerializer.Serialize(new
        {
            ReportFormat = 1,
            Version = version,
            RecordedUtc = now,
            view.Ready,
            view.CollectionSynced,
            CharacterDetected = !string.IsNullOrWhiteSpace(view.DetectedCharacter),
            AccountConfigured = view.Selected != null,
            view.Devices,
            AdapterPacketsReceived = view.Received,
            AdapterPacketsDropped = view.Dropped,
            GameStreamGaps = view.Gaps,
            view.LastSync,
            RecentPets = view.Recent.Count,
            Merchant = new
            {
                Enabled = view.Settings.BlackMarketAlerts,
                FreshStockTabs = stocks.Length,
                MappedOffers = stocks.Sum(s => s.Offers.Count),
                EligiblePets = MarketOverlay.Select(view, now).Count
            },
            Counters = h == null ? null : new
            {
                h.Payloads, h.Frames, h.Rewards, h.DecoderFaults,
                h.ActiveInterruptions, h.BackgroundInterruptions, h.RetiredFlows,
                h.LastPayload, h.LastIdentity, h.LastReward
            },
            // Typed counts explain unsupported login formats and binding failures
            // without exporting names, server tokens, entity IDs or body prefixes.
            Identity = h?.Identity,
            LastDecoderFailure = FaultCategory(h?.LastFault?.Reason),
            Note = "Adapter counters include other network traffic. Idle connection cleanup is not a stream interruption."
        }, new JsonSerializerOptions { WriteIndented = true });
    }
}
