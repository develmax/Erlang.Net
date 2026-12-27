namespace Erlang;

internal sealed partial class SequenceTracing(ProcessRuntime runtime, object gate, Dictionary<Pid, ProcessContext> processes)
{
    private Pid? tracer;

    internal void StopForHalt(IEnumerable<ProcessContext> contexts)
    {
        lock (gate)
        {
            tracer = null;
            foreach (ProcessContext context in contexts)
                context.SequentialTrace.Reset();
        }
    }

    internal Term Reset()
    {
        lock (gate)
        {
            runtime.ThrowIfHalted();
            // OTP clears labels and serial clocks, including queued signals, without changing the tracer.
            foreach (ProcessContext context in processes.Values)
            {
                context.SequentialTrace.Reset();
                context.Mailbox.ResetSequenceTrace();
            }

            return CoreModules.Boolean(true);
        }
    }

    public SequenceTraceToken? LinkedExit(ProcessContext sender, Pid destination, Term reason)
    {
        lock (gate)
        {
            SequenceTraceToken? token = Advance(sender);
            if (processes.ContainsKey(destination))
                Output(
                    sender,
                    token,
                    SequenceTraceFlags.Send,
                    destination,
                    Term.Tuple(Term.A(ProcessMessageTags.LinkedExit), sender.Self, reason)
                );

            return token;
        }
    }


    public Term Set(ProcessContext context, Term component, Term value)
    {
        if (component is Atom { Name: SequenceTraceNames.Label })
            return SetLabelPrepared(context, value);
        if (component is Atom { Name: SequenceTraceNames.Token } && value is Nil)
            return ClearTokenPrepared(context);
        lock (gate)
        {
            runtime.ThrowIfHalted();
            if (component is not Atom item)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            SequenceTraceState state = context.SequentialTrace;
            if (item.Name == SequenceTraceNames.Token)
            {
                if (value is not Nil)
                    throw new ErlangException(ErlangErrorReasons.BadArgument);
                Term previous = state.Token?.ToTerm() ?? Nil.Value;
                state.Token = null;

                return previous;
            }
            if (item.Name == SequenceTraceNames.Serial)
            {
                if (value is not TupleTerm { Items: [Integer previous, Integer current] } || previous.Value < SequenceTraceParameters.MinimumSerial || previous.Value > SequenceTraceParameters.MaximumSerial || current.Value < SequenceTraceParameters.MinimumSerial || current.Value > SequenceTraceParameters.MaximumSerial)
                    throw new ErlangException(ErlangErrorReasons.BadArgument);
                SequenceTraceToken token = EnsureToken(context);
                Term previousSerial = Term.Tuple(Term.I(token.LastCount), Term.I(token.Serial));
                state.Token = token with
                {
                    LastCount = (long)previous.Value,
                    Serial = (long)current.Value
                };
                state.LastCount = SequenceTraceParameters.Unsigned((long)previous.Value);
                state.Clock = SequenceTraceParameters.Unsigned((long)current.Value);

                return previousSerial;
            }
            SequenceTraceFlags flag = Flag(item.Name);
            if (flag == SequenceTraceFlags.None || value is not Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } boolean)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            SequenceTraceToken existing = EnsureToken(context);
            bool old = (existing.Flags & flag) != 0;
            state.Token = existing with
            {
                Flags = boolean.Name == ErlangBooleanAtoms.True ? existing.Flags | flag : existing.Flags & ~flag
            };

            return CoreModules.Boolean(old);
        }
    }

    public Term Info(ProcessContext context, Term component)
    {
        lock (gate)
        {
            runtime.ThrowIfHalted();
            if (component is not Atom item)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            SequenceTraceToken? token = context.SequentialTrace.Token;
            SequenceTraceFlags flag = Flag(item.Name);
            if (flag != SequenceTraceFlags.None || token is null && item.Name == SequenceTraceNames.Spawn)
                return Term.Tuple(item, CoreModules.Boolean(token is not null && (token.Flags & flag) != 0));
            if (item.Name is SequenceTraceNames.Label or SequenceTraceNames.Serial)
                return token is null ? Nil.Value : Term.Tuple(item, item.Name == SequenceTraceNames.Label ? token.Label : Term.Tuple(Term.I(token.LastCount), Term.I(token.Serial)));

            throw new ErlangException(ErlangErrorReasons.BadArgument);
        }
    }

    public Term Print(ProcessContext context, Term? label, Term message)
    {
        runtime.AssertSequenceTracePreparation();
        while (true)
        {
            SequenceTraceSendPreview preview;
            ProcessTermBorrow? borrow;
            lock (gate)
            {
                runtime.ThrowIfHalted();
                SequenceTraceToken? token = context.SequentialTrace.Token;
                if (token is null || label is not null && !label.Equals(token.Label))
                    return CoreModules.Boolean(false);
                preview = PreviewSent(context);
                borrow = context.SequentialTrace.BorrowPhysical();
            }
            using (borrow)
            {
                SequenceTraceToken next = preview.Next!;
                PreparedSequenceTraceOutput? plan = (next.Flags & SequenceTraceFlags.Print) == 0 ? null
                    : PrepareOutputAsync([next.Label, next.Sender, message], context.Self).GetAwaiter().GetResult();
                try
                {
                    lock (gate)
                    {
                        runtime.ThrowIfHalted();
                        if (!IsCurrentSendPreview(context, preview) || !IsCurrentOutputPlanOrSuppressed(
                            plan,
                            next,
                            SequenceTraceFlags.Print,
                            context.Self
                        )) continue;
                        SequenceTraceToken? token = Advance(context);
                        OutputPrepared(
                            context.Self,
                            token,
                            SequenceTraceFlags.Print,
                            Nil.Value,
                            message,
                            plan
                        );

                        return CoreModules.Boolean(true);
                    }
                }
                finally
                {
                    if (plan is not null) plan.DisposeAsync().GetAwaiter().GetResult();
                }
            }
        }
    }

    public Term SetTracer(Term value)
    {
        lock (gate)
        {
            runtime.ThrowIfHalted();
            Pid? next = value switch
            {
                Atom { Name: ErlangBooleanAtoms.False } => null,
                Pid target => target,
                TupleTerm { Items: [Atom { Name: SequenceTraceNames.DefaultTracer }, Pid target] } => target,
                _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
            };
            if (next is not null && (next.Node != runtime.Node || !processes.ContainsKey(next)))
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            // erl_trace.c validates the new tracer only. A read checks and
            // removes a dead tracer, an exchange returns the previous state.
            Term old = tracer ?? (Term)Term.A(ErlangBooleanAtoms.False);
            tracer = next;

            return old;
        }
    }

    public Term Tracer()
    {
        lock (gate)
        {
            if (tracer is not null && !processes.ContainsKey(tracer))
                tracer = null;

            return tracer ?? (Term)Term.A(ErlangBooleanAtoms.False);
        }
    }

    internal SequenceTraceSendPreview PreviewSent(ProcessContext sender)
    {
        lock (gate)
        {
            var state = sender.SequentialTrace;
            bool selfTracer = Tracer().Equals(sender.Self);
            SequenceTraceToken? next = state.Token;
            if (next is not null && !selfTracer)
                next = next with
                {
                    Sender = sender.Self,
                    Serial = SequenceTraceParameters.Signed(unchecked(state.Clock + 1)),
                    LastCount = SequenceTraceParameters.Signed(state.LastCount)
                };

            return new(
                state.Token,
                state.Clock,
                state.LastCount,
                selfTracer,
                next
            );
        }
    }

    internal bool IsCurrentSendPreview(ProcessContext sender, SequenceTraceSendPreview preview)
    {
        lock (gate)
        {
            var state = sender.SequentialTrace;

            return ReferenceEquals(state.Token, preview.Original) && state.Clock == preview.Clock &&
                state.LastCount == preview.LastCount && Tracer().Equals(sender.Self) == preview.SelfTracer;
        }
    }

    public SequenceTraceToken? Sent(ProcessContext sender, Term destination, Term message)
    {
        lock (gate)
        {
            SequenceTraceToken? token = Advance(sender);
            Output(
                sender,
                token,
                SequenceTraceFlags.Send,
                destination,
                message
            );

            return token;
        }
    }

    public void Received(
        ProcessContext receiver,
        Term message,
        SequenceTraceToken? token,
        bool preserve,
        long resetRevision
    )
    {
        if (preserve || resetRevision != receiver.Mailbox.SequenceResetRevision) return;
        runtime.AssertSequenceTracePreparation();
        using PreparedSequenceTraceTransport? transport = token is null ? null : CaptureReceived(receiver, token, resetRevision);
        while (true)
        {
            SequenceTraceStorage? prepared = transport is null ? null
                : SequenceTraceStorage.CreatePreparedWithLiteral814(receiver, transport.Token, transport.LiteralRoots814);
            PreparedSequenceTraceOutput? plan = null;
            Exception? primary = null;
            try
            {
                plan = prepared is null || (prepared.Token.Flags & SequenceTraceFlags.Receive) == 0 ? null
                    : PrepareOutputAsync([prepared.Token.Label, prepared.Token.Sender, message], receiver.Self).GetAwaiter().GetResult();
                lock (gate)
                {
                    if (runtime.IsHaltRequested || resetRevision != receiver.Mailbox.SequenceResetRevision) return;
                    if (prepared is not null && !IsCurrentOutputPlanOrSuppressed(
                        plan,
                        prepared.Token,
                        SequenceTraceFlags.Receive,
                        receiver.Self
                    )) continue;
                    if (prepared is null) receiver.SequentialTrace.Token = null;
                    else
                    {
                        receiver.SequentialTrace.InstallPrepared(prepared);
                        prepared = null;
                    }
                    SequenceTraceToken? installed = receiver.SequentialTrace.Token;
                    if (installed is not null)
                    {
                        ulong serial = SequenceTraceParameters.Unsigned(installed.Serial);
                        receiver.SequentialTrace.LastCount = serial;
                        receiver.SequentialTrace.Clock = Math.Max(receiver.SequentialTrace.Clock, serial);
                        OutputPrepared(
                            receiver.Self,
                            installed,
                            SequenceTraceFlags.Receive,
                            receiver.Self,
                            message,
                            plan
                        );
                    }

                    return;
                }
            }
            catch (Exception error)
            {
                primary = error;
                throw;
            }
            finally
            {
                DisposeReceivedPreparation456(prepared, plan, primary);
            }
        }
    }

    private PreparedSequenceTraceTransport? CaptureReceived(ProcessContext receiver, SequenceTraceToken token, long resetRevision)
    {
        ProcessTermBorrow? borrow = null;
        lock (gate)
        {
            if (runtime.IsHaltRequested || resetRevision != receiver.Mailbox.SequenceResetRevision) return null;
            // Ordinary fragments are protected by the receive operation. Legacy self/trace sends can
            // still refer directly to a live process token. Keep its physical tuple rooted across reset.
            if (token.PhysicalTuple is { } tuple)
            {
                if (token.Sender is Pid source && processes.TryGetValue(source, out var sender)
                    && ReferenceEquals(sender.SequentialTrace.Token?.PhysicalTuple, tuple))
                    borrow = sender.SequentialTrace.BorrowPhysical();
                else if (tracer is not null && processes.TryGetValue(tracer, out var traceProcess)
                    && ReferenceEquals(traceProcess.SequentialTrace.Token?.PhysicalTuple, tuple))
                    borrow = traceProcess.SequentialTrace.BorrowPhysical();
            }
        }
        using (borrow)
            return PreparedSequenceTraceTransport.Capture(runtime, token);
    }

    private static void DisposeReceivedPreparation456(
        SequenceTraceStorage? storage,
        PreparedSequenceTraceOutput? output,
        Exception? primary
    )
    {
        Exception? storageFailure = null, outputFailure = null;
        try
        {
            storage?.Dispose();
        }
        catch (Exception error)
        {
            storageFailure = error;
        }
        try
        {
            if (output is not null) output.DisposeAsync().GetAwaiter().GetResult();
        }
        catch (Exception error)
        {
            outputFailure = error;
        }
        if (storageFailure is null && outputFailure is null) return;
        if (primary is not null || storageFailure is not null && outputFailure is not null)
            throw new AggregateException(new[] { primary, storageFailure, outputFailure }.OfType<Exception>());

        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(storageFailure ?? outputFailure!).Throw();
    }

    public void Spawned(
        ProcessContext parent,
        ProcessContext child,
        SequenceSpawnDescription? description,
        ReferenceTerm? spawnReference,
        bool asynchronous = false,
        bool successReply = true
    )
    {
        lock (gate)
        {
            if (asynchronous && description is not null)
                description = description.Asynchronous();
            SequenceTraceToken? requestToken = Advance(parent);
            if (requestToken is null)
                return;
            child.SequentialTrace.Token = requestToken;
            child.SequentialTrace.Clock = SequenceTraceParameters.Unsigned(requestToken.Serial);
            child.SequentialTrace.LastCount = child.SequentialTrace.Clock;
            ReferenceTerm reference = spawnReference ?? runtime.MakeReference();
            if (description is not null)
            {
                Term request = Term.Tuple(
                    Term.A(SequenceTraceNames.SpawnRequest),
                    reference,
                    parent.Self,
                    child.GroupLeader,
                    description.Mfa,
                    description.Options,
                    description.ReplyTag ?? Term.A(SequenceTraceNames.SpawnReply),
                    description.Arguments
                );
                Output(
                    parent,
                    requestToken,
                    SequenceTraceFlags.Send,
                    child.Self,
                    request
                );
                Output(
                    parent,
                    requestToken,
                    SequenceTraceFlags.Receive,
                    child.Self,
                    request
                );
            }
            SequenceTraceToken? replyToken = Advance(child);
            if (replyToken is not null)
            {
                if (!asynchronous)
                {
                    parent.SequentialTrace.LastCount = SequenceSpawnSerialLayout.TaggedWord(replyToken.Serial);
                    parent.SequentialTrace.Clock = parent.SequentialTrace.LastCount;
                }
                if (description is not null && successReply)
                {
                    Term reply = Term.Tuple(
                        description.ReplyTag ?? Term.A(SequenceTraceNames.SpawnReply),
                        reference,
                        Term.A(SequenceTraceNames.Success),
                        child.Self
                    );
                    Output(
                        parent,
                        replyToken,
                        SequenceTraceFlags.Send,
                        parent.Self,
                        reply
                    );
                    if (!asynchronous)
                        Output(
                            parent,
                            replyToken,
                            SequenceTraceFlags.Receive,
                            parent.Self,
                            reply
                        );
                }
            }
        }
    }

    private SequenceTraceToken EnsureToken(ProcessContext context)
    {
        return context.SequentialTrace.Token ??= new(
            SequenceTraceFlags.None,
            Term.I(0),
            0,
            context.Self,
            SequenceTraceParameters.Signed(context.SequentialTrace.LastCount)
        );
    }

    private SequenceTraceToken? Advance(ProcessContext context)
    {
        SequenceTraceState state = context.SequentialTrace;
        if (state.Token is null || Tracer().Equals(context.Self))
            return state.Token;
        state.Clock = unchecked(state.Clock + 1);
        state.Token = state.Token with
        {
            Sender = context.Self,
            Serial = SequenceTraceParameters.Signed(state.Clock),
            LastCount = SequenceTraceParameters.Signed(state.LastCount)
        };

        return state.Token;
    }

    private void Output(
        ProcessContext context,
        SequenceTraceToken? token,
        SequenceTraceFlags kind,
        Term destination,
        Term message
    )
    {
        Output(
            context.Self,
            token,
            kind,
            destination,
            message
        );
    }

    private void Output(
        Term tracee,
        SequenceTraceToken? token,
        SequenceTraceFlags kind,
        Term destination,
        Term message
    )
    {
        if (token is null || (token.Flags & kind) == 0 || Tracer() is not Pid recipient || recipient.Equals(tracee)
            || SensitiveTracee(tracee))
            return;
        string type = kind switch
        {
            SequenceTraceFlags.Send => SequenceTraceNames.Send,
            SequenceTraceFlags.Receive => SequenceTraceNames.Receive,
            _ => SequenceTraceNames.PrintEvent
        };
        Term details = Term.Tuple(
            Term.A(type),
            Term.Tuple(Term.I(token.LastCount), Term.I(token.Serial)),
            token.Sender,
            destination,
            message
        );
        Term notification;
        if ((token.Flags & SequenceTraceFlags.Timestamp) != 0)
            notification = Term.Tuple(
                Term.A(SequenceTraceNames.Message),
                token.Label,
                details,
                runtime.Clock.Timestamp(false)
            );
        else if ((token.Flags & SequenceTraceFlags.StrictMonotonicTimestamp) != 0)
            notification = Term.Tuple(
                Term.A(SequenceTraceNames.Message),
                token.Label,
                details,
                Term.Tuple(
                    new Integer(ErlangClockState.MonotonicNanoseconds),
                    runtime.UniqueMonotonic436.Next(false)
                )
            );
        else if ((token.Flags & SequenceTraceFlags.MonotonicTimestamp) != 0)
            notification = Term.Tuple(
                Term.A(SequenceTraceNames.Message),
                token.Label,
                details,
                new Integer(ErlangClockState.MonotonicNanoseconds)
            );
        else
            notification = Term.Tuple(Term.A(SequenceTraceNames.Message), token.Label, details);
        processes[recipient].Mailbox.SendTraced(
            notification,
            null,
            true,
            traceAdmission: false
        );
    }

    private static SequenceTraceFlags Flag(string name) => name switch
    {
        SequenceTraceNames.Send => SequenceTraceFlags.Send,
        SequenceTraceNames.Receive => SequenceTraceFlags.Receive,
        SequenceTraceNames.PrintEvent => SequenceTraceFlags.Print,
        SequenceTraceNames.Timestamp => SequenceTraceFlags.Timestamp,
        SequenceTraceNames.MonotonicTimestamp => SequenceTraceFlags.MonotonicTimestamp,
        SequenceTraceNames.StrictMonotonicTimestamp => SequenceTraceFlags.StrictMonotonicTimestamp,
        _ => SequenceTraceFlags.None
    };
}
