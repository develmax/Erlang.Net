using System.Text;
namespace Erlang;

public sealed partial class ProcessRuntime
{
    private void SendDebugInternalWarning419(ProcessContext context)
    {
        string message = DebugInternalNames.ProcessPrefix + DebugInternalTermFormatting.Text(this, context.Self) + DebugInternalNames.Space;
        if (IsDistributionAlive) message += DebugInternalNames.NodePrefix + DebugInternalTermFormatting.Text(this, NodeAtom) + DebugInternalNames.Space;
        message += DebugInternalNames.EnableMessage;
        SendEmulatorWarning(context, message);
    }

    internal void SendEmulatorWarning(ProcessContext context, string message)
    {
        Term level = WarningMapNative.Value(WarningMapping);
        string tag = WarningMapping switch
        {
            RuntimeWarningMapping.Info => DebugInternalNames.InfoMessage,
            RuntimeWarningMapping.Warning => DebugInternalNames.WarningMessage,
            _ => DebugInternalNames.Error
        };
        Term text = Cons.From(Encoding.UTF8.GetBytes(message).Select(value => (Term)Term.I(value)));
        var metadata = EmulatorMetadata(context, tag);
        Term notice = Term.Tuple(
            Term.A(DebugInternalNames.Log),
            level,
            Term.String(DebugInternalNames.Format),
            Term.List(text),
            metadata
        );
        DeliverVmNotice(context, notice);
    }

    private void DeliverVmNotice(ProcessContext context, Term notice)
    {
        bool fallback = false;
        lock (gate)
        {
            // A warning is a VM system message; it must not inherit a caller seq token.
            // No retained background task or captured ProcessContext is created.
            if (disposed || IsHaltRequested) return;
            Term target = systemLogger;
            bool named = target is Atom { Name: RuntimeSystemLoggerNames.Logger };
            ProcessContext? receiver = null;
            if (target is Atom { Name: RuntimeSystemLoggerNames.Undefined }) return;
            if (target is Pid pid && (!processes.TryGetValue(pid, out receiver) || !IsOwnedLiveNodeProcess(receiver)))
            {
                systemLogger = RuntimeSystemLoggerAtoms.Logger;
                named = true;
            }
            if (named)
            {
                receiver = names.GetValueOrDefault(RuntimeSystemLoggerNames.Logger) is Pid registered ? processes.GetValueOrDefault(registered) : null;
                if (receiver is not null && !IsOwnedLiveNodeProcess(receiver)) receiver = null;
                if (receiver is not null && receiver.Self.Equals(context.Self)) return;
            }
            if (receiver is null) fallback = true;
            else receiver.Mailbox.SendTraced(
                notice,
                null,
                preserve: true,
                from: Term.A(DebugInternalNames.System)
            );
        }
        if (fallback)
        {
            byte[] bytes = [.. Encoding.UTF8.GetBytes(DebugInternalNames.NoLogger), .. DebugInternalTermFormatting.Bytes(this, notice).Span, .. Encoding.UTF8.GetBytes(DebugInternalNames.Newline)];
            StandardStreams.Write(
                ErlangStandardStreamNames.StandardError,
                BitString.FromOwnedBytes(OperatingSystem.IsWindows() ? NativePrintfOutput.Encode(bytes) : bytes)
            );
        }
    }

    private static Term EmulatorMetadata(ProcessContext context, string tag)
    {
        var origin = new MapTerm([new(Term.A(DebugInternalNames.Emulator), Term.A(ErlangBooleanAtoms.True)), new(Term.A(DebugInternalNames.Tag), Term.A(tag))]);

        return new MapTerm([new(Term.A(DebugInternalNames.ErrorLogger),origin),new(Term.A(DebugInternalNames.GroupLeader),context.GroupLeader),new(Term.A(DebugInternalNames.Pid),context.Self),new(
            Term.A(DebugInternalNames.Time),
            new Integer(context.Runtime.Clock.SystemNanoseconds / ErlangClockParameters.NanosecondsPerMicrosecond)
        )]);
    }
}
