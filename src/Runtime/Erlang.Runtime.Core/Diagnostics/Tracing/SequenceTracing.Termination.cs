namespace Erlang;

internal sealed partial class SequenceTracing
{
    internal SequenceTraceToken? LinkedExitPrepared(
        ProcessContext sender,
        Pid destination,
        Term reason,
        PreparedSequenceTermination prepared,
        out PreparedMailboxMessage? signal
    )
    {
        lock (gate)
        {
            SequenceTraceToken? token = prepared.ConsumeNext(
                destination,
                reason,
                out PreparedSequenceTraceOutput? plan,
                out signal
            );
            if (token is not null)
            {
                // OTP 29.2.1 erl_proc_sig_queue.c:1700 and erl_trace.c:922.
                // A tagged exit checks tracer liveness after process removal,
                // even with send disabled. Never retarget the prepared event.
                _ = Tracer();
                sender.SequentialTrace.Clock = SequenceTraceParameters.Unsigned(token.Serial);
            }
            if (processes.ContainsKey(destination))
                OutputPrepared(
                    sender.Self,
                    token,
                    SequenceTraceFlags.Send,
                    destination,
                    Term.Tuple(Term.A(ProcessMessageTags.LinkedExit), sender.Self, reason),
                    plan
                );

            return token;
        }
    }
}
