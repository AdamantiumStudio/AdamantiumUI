using Adamantium.UI.WebView.Cef.Interop;

namespace Adamantium.UI.WebView.Cef;

/// <summary>What Chromium says of a download at one moment, read on CEF's thread from its item - borrowed only for its
/// callback - and taken in on the UI loop.</summary>
internal sealed record WebDownloadSnapshot(
    uint Id,
    string Address,
    string OriginalAddress,
    string SuggestedName,
    string MimeType,
    string FullPath,
    bool IsComplete,
    bool IsCanceled,
    bool IsInterrupted,
    bool IsPaused,
    CefDownloadInterruptReason InterruptReason,
    DateTimeOffset? StartTime,
    DateTimeOffset? EndTime,
    long TotalBytes,
    long ReceivedBytes,
    long BytesPerSecond,
    int PercentComplete)
{
    /// <summary>Reads <paramref name="item"/> now, on CEF's thread.</summary>
    public static unsafe WebDownloadSnapshot Read(CefDownloadItem* item) => new(
        item->get_id(item),
        CefStrings.ReadAndFree(item->get_url(item)),
        CefStrings.ReadAndFree(item->get_original_url(item)),
        CefStrings.ReadAndFree(item->get_suggested_file_name(item)),
        CefStrings.ReadAndFree(item->get_mime_type(item)),
        CefStrings.ReadAndFree(item->get_full_path(item)),
        item->is_complete(item) != 0,
        item->is_canceled(item) != 0,
        item->is_interrupted(item) != 0,
        item->is_paused(item) != 0,
        item->get_interrupt_reason(item),
        CefTimes.Read(item->get_start_time(item)),
        CefTimes.Read(item->get_end_time(item)),
        item->get_total_bytes(item),
        item->get_received_bytes(item),
        item->get_current_speed(item),
        item->get_percent_complete(item));
}
