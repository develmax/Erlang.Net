using System.Reflection;

namespace Erlang.Tests;

internal static class ProcessLivenessTokenNames
{
    internal const string TerminalCase = "runtime/process-liveness626/real-closed-before-token-cancellation";
    internal const string LiveCase = "runtime/process-liveness626/live-unrelated-cancellation-visible";
    internal const string InterruptedSendCase = "runtime/process-liveness/interrupted-send-after-down";
    internal const string RecipientName = "interrupted_send_recipient";
    internal const string Collect = "garbage_collect";
    internal const int PayloadBytes = 4096;
    internal const string UnexpectedExit = "The interrupted sender did not terminate with the monitored kill reason.";
    internal const string DeliveryAfterExit = "The receiver must retain only messages published before sender termination.";
    internal const string ReplyAliasLost = "A retired sender consumed the receiver's reply alias.";
    internal const string Gate = "gate";
    internal const string Terminated = "Terminated";
    internal const string Closed = "closed593";
    internal const string Failure = "Process cancellation ordering did not preserve real termination and live errors.";
    internal const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(8);
}
