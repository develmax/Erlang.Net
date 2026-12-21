using System.Diagnostics.Tracing;

namespace Erlang;

[EventSource(Name = EtsCodecEventNames.Source)]
internal sealed class EtsCodecEvents : EventSource
{
    internal static readonly EtsCodecEvents Log = new();

    private EtsCodecEvents() { }

    [Event(EtsCodecEventNames.EncodeProgress, Level = EventLevel.Verbose)]
    public void EncodeProgress(long completedBytes, long totalBytes)
    {
        if (IsEnabled()) WriteEvent(EtsCodecEventNames.EncodeProgress, completedBytes, totalBytes);
    }

    [Event(EtsCodecEventNames.DecodeProgress, Level = EventLevel.Verbose)]
    public void DecodeProgress(long completedBytes, long totalBytes)
    {
        if (IsEnabled()) WriteEvent(EtsCodecEventNames.DecodeProgress, completedBytes, totalBytes);
    }
}
