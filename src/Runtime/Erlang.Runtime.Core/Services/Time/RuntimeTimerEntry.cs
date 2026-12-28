using System.Diagnostics;

namespace Erlang;

internal sealed class RuntimeTimerEntry(RuntimeTimerSchedule schedule, RuntimePendingPayload payload)
{
    internal RuntimeTimerSchedule Schedule { get; } = schedule;
    internal long Milliseconds { get => Schedule.Milliseconds; set => Schedule.Milliseconds = value; }
    internal long Started { get => Schedule.Started; set => Schedule.Started = value; }
    internal bool Paused { get; set; }
    internal RuntimePendingPayload Payload { get; } = payload;
    internal ReferenceTerm Reference => (ReferenceTerm)Payload.Value.Items[RuntimeTimerPayloadLayout.Reference];
    internal Term Destination => Payload.Value.Items[RuntimeTimerPayloadLayout.Destination];
    internal Term Message => Payload.Value.Items[RuntimeTimerPayloadLayout.Message];
    internal Timer Timer { get; set; } = null!;
    internal bool RetirementStarted { get; set; }
    internal List<Exception>? CallbackFailures { get; set; }
    internal long Remaining => Paused ? Milliseconds : Math.Max(
        0,
        Milliseconds - Stopwatch.GetElapsedTime(Started).Ticks / TimeSpan.TicksPerMillisecond
    );
}
