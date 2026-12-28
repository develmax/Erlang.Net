namespace Erlang;

internal sealed partial class ProcessTracing(ProcessRuntime runtime, object gate, Dictionary<Pid, ProcessContext> processes)
{
    private readonly Dictionary<Pid, ProcessTraceSettings> settings = new();
    private readonly Dictionary<(string Module, string Function, int Arity), ProcessTracePattern> patterns = new();
    private bool traceSend = true;
    private bool traceReceive = true;
    private ProcessTracePattern? sendPattern;
    private ProcessTracePattern? receivePattern;
    private readonly ProcessTraceActions callActions = new();
    private readonly ProcessTraceActions eventActions = new();

    public Term Configure(ProcessContext caller, IReadOnlyList<Term> arguments, Pid? defaultTracer425 = null)
    {
        ProcessTraceFlags flags = ProcessTraceFlags.None;
        Pid? tracer = null;
        bool specifiedTracer = false;
        try
        {
            foreach (Term item in Cons.Items(arguments[2]))
            {
                if (item is TupleTerm { Items: [Atom { Name: ProcessTraceNames.Tracer }, Pid recipient] })
                {
                    tracer = recipient;
                    specifiedTracer = true;
                }
                else if (item is Atom atom && Flag(atom.Name) != ProcessTraceFlags.None)
                    flags |= Flag(atom.Name);
                else
                    throw Invalid(
                        caller,
                        arguments,
                        ProcessTraceNames.Configure,
                        ProcessTraceNames.BadOption
                    );
            }
        }
        catch (ErlangException error) when (!error.ExplicitStackTrace)
        {
            throw Invalid(
                caller,
                arguments,
                ProcessTraceNames.Configure,
                ProcessTraceNames.BadOption
            );
        }
        if (arguments[1] is not Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } how)
            throw Invalid(caller, arguments, ProcessTraceNames.Configure);
        lock (gate)
        {
            runtime.ThrowIfHalted();
            RequireTraceLive425();
            tracer ??= defaultTracer425 ?? caller.Self;
            if (!runtime.IsCurrentLocal(tracer))
                throw Invalid(caller, arguments, ProcessTraceNames.Configure);
            if (arguments[0] is Atom { Name: ProcessTraceNames.New or ProcessTraceNames.NewProcesses })
            {
                ChangeNewProcesses(
                    how.Name == ErlangBooleanAtoms.True,
                    flags,
                    tracer,
                    specifiedTracer
                );

                return Term.I(0);
            }
            if (!processes.ContainsKey(tracer))
                throw Invalid(caller, arguments, ProcessTraceNames.Configure);
            Pid[] targets;
            if (arguments[0] is Pid pid && runtime.IsCurrentLocal(pid) && processes.ContainsKey(pid))
                targets = [pid];
            else if (arguments[0] is Atom { Name: ProcessTraceNames.Existing or ProcessTraceNames.ExistingProcesses })
                targets = flags == ProcessTraceFlags.None ? [] : processes.Keys.ToArray();
            else
                throw Invalid(caller, arguments, ProcessTraceNames.Configure);
            int changed = 0;
            foreach (Pid target in targets)
            {
                settings.TryGetValue(target, out ProcessTraceSettings? previous);
                if (how.Name == ErlangBooleanAtoms.True && previous is not null && !previous.Tracer.Equals(tracer) && processes.ContainsKey(previous.Tracer))
                {
                    if (targets.Length == 1)
                        throw Invalid(caller, arguments, ProcessTraceNames.Configure);
                    continue;
                }
                ProcessTraceFlags next = how.Name == ErlangBooleanAtoms.True ? (previous?.Flags ?? ProcessTraceFlags.None) | flags : (previous?.Flags ?? ProcessTraceFlags.None) & ~flags;
                if (next == ProcessTraceFlags.None)
                    settings.Remove(target);
                else
                    settings[target] = new(next, how.Name == ErlangBooleanAtoms.True || specifiedTracer ? tracer : previous!.Tracer);
                changed++;
            }

            return Term.I(changed);
        }
    }

    public Term Pattern(ProcessContext caller, IReadOnlyList<Term> arguments)
    {
        Term options = arguments.Count == 3 ? arguments[2] : Nil.Value;
        bool local = false, global = false;
        try
        {
            foreach (Term item in Cons.Items(options))
                if (!global && item is Atom { Name: ProcessTraceNames.Local })
                    local = true;
                else if (!local && item is Atom { Name: ProcessTraceNames.Global })
                    global = true;
                else
                    throw Invalid(
                        caller,
                        arguments,
                        ProcessTraceNames.Pattern,
                        ProcessTraceNames.BadOption
                    );
        }
        catch (ErlangException error) when (!error.ExplicitStackTrace)
        {
            throw Invalid(
                caller,
                arguments,
                ProcessTraceNames.Pattern,
                ProcessTraceNames.BadOption
            );
        }
        var source = local && arguments[1] is Cons && caller.OwnedExecutionEnabled683
            ? caller.CopyGuestEscape507(arguments[1]) : arguments[1];
        bool enable = source is not Atom { Name: ErlangBooleanAtoms.False };
        MatchSpecProgram? program = null;
        if (source is not Nil and not Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False })
        {
            MatchSpecCompilation compilation = MatchSpecCompiler.Compile(source, MatchSpecDialect.Trace);
            if (compilation.Program is null)
                throw Invalid(
                    caller,
                    arguments,
                    ProcessTraceNames.Pattern,
                    ProcessTraceNames.MatchSpec
                );
            program = compilation.Program;
        }
        var pattern = new ProcessTracePattern(program is null ? Nil.Value : source, program);
        if (arguments[0] is Atom { Name: ProcessTraceNames.Send or ProcessTraceNames.Receive } eventName)
        {
            if (options is not Nil)
                throw Invalid(caller, arguments, ProcessTraceNames.Pattern);
            RequireActions(program, eventActions);
            lock (gate)
            {
                runtime.ThrowIfHalted();
                RequireTraceLive425();
                if (eventName.Name == ProcessTraceNames.Send)
                {
                    traceSend = enable;
                    sendPattern = pattern;
                }
                else
                {
                    traceReceive = enable;
                    receivePattern = pattern;
                }
            }

            return Term.I(1);
        }
        if (arguments[0] is not TupleTerm { Items: [Atom module, Atom function, var arity] } || arity is not Integer && arity is not Atom { Name: ProcessTraceNames.Wildcard } || module.Name == ProcessTraceNames.Wildcard && function.Name != ProcessTraceNames.Wildcard || function.Name == ProcessTraceNames.Wildcard && arity is not Atom { Name: ProcessTraceNames.Wildcard })
            throw Invalid(caller, arguments, ProcessTraceNames.Pattern);
        if (arity is Integer actualArity && (actualArity.Value < ProcessTraceParameters.MinimumMfaArity || actualArity.Value > ProcessTraceParameters.MaximumMfaArity))
            throw Invalid(caller, arguments, ProcessTraceNames.Pattern);
        RequireActions(program, callActions);

        return InstallCallPattern(
            pattern,
            enable,
            local,
            key =>
            (module.Name == ProcessTraceNames.Wildcard || module.Name == key.Module) &&
            (function.Name == ProcessTraceNames.Wildcard || function.Name == key.Function) &&
            (arity is not Integer number || number.Value == key.Arity)
        );
    }

    public Term Info(ProcessContext caller, IReadOnlyList<Term> arguments)
    {
        lock (gate)
        {
            runtime.ThrowIfHalted();
            RequireTraceLive425();
            // A decoded external PID for this node's old creation denotes no
            // live process. Source trace_info_pid returns undefined before
            // inspecting Key. A foreign runtime-owned local PID must not take
            // this external-value branch, even when every wire field collides.
            if (arguments[0] is Pid external && external.LocalIdentity is null
                && external.Node == runtime.Node && !runtime.IsCurrentLocal(external))
                return Term.A(ProcessTraceNames.Undefined);
            if (arguments[1] is not Atom key)
                throw Invalid(caller, arguments, ProcessTraceNames.Info);
            Term value;
            if (arguments[0] is Pid pid && runtime.IsCurrentLocal(pid))
            {
                if (key.Name is not (ProcessTraceNames.Flags or ProcessTraceNames.Tracer))
                    throw Invalid(caller, arguments, ProcessTraceNames.Info);
                if (!processes.ContainsKey(pid))
                    return Term.A(ProcessTraceNames.Undefined);
                ProcessTraceSettings? current = Current(pid);
                value = key.Name == ProcessTraceNames.Tracer ? current?.Tracer ?? (Term)Nil.Value : FlagList(current?.Flags ?? ProcessTraceFlags.None);
            }
            else if (arguments[0] is Atom { Name: ProcessTraceNames.New or ProcessTraceNames.NewProcesses })
            {
                var current = NewProcessSettings();
                value = key.Name switch
                {
                    ProcessTraceNames.Tracer => current?.Tracer ?? (Term)Nil.Value,
                    ProcessTraceNames.Flags => FlagList(current?.Flags ?? ProcessTraceFlags.None),
                    _ => throw Invalid(caller, arguments, ProcessTraceNames.Info)
                };
            }
            else if (arguments[0] is Atom { Name: ProcessTraceNames.Send or ProcessTraceNames.Receive } eventName && key.Name == ProcessTraceNames.MatchSpec)
            {
                bool enabled = eventName.Name == ProcessTraceNames.Send ? traceSend : traceReceive;
                ProcessTracePattern? eventPattern = eventName.Name == ProcessTraceNames.Send ? sendPattern : receivePattern;
                value = !enabled ? CoreModules.Boolean(false) : eventPattern?.Program is null ? CoreModules.Boolean(true) : eventPattern.Source;
            }
            else if (arguments[0] is TupleTerm { Items: [Atom module, Atom function, Integer arity] } && arity.Value >= ProcessTraceParameters.MinimumMfaArity && arity.Value <= ProcessTraceParameters.MaximumMfaArity)
            {
                if (key.Name is not (ProcessTraceNames.Traced or ProcessTraceNames.MatchSpec))
                    throw Invalid(caller, arguments, ProcessTraceNames.Info);
                if (arity.Value < 0 || arity.Value > int.MaxValue)
                    return Term.Tuple(key, Term.A(ProcessTraceNames.Undefined));
                var mfa = (module.Name, function.Name, (int)arity.Value);
                value = FunctionTraceInfo(mfa, key);
            }
            else
                throw Invalid(caller, arguments, ProcessTraceNames.Info);

            return Term.Tuple(key, value);
        }
    }

    public ReferenceTerm Delivered(Term target, ProcessContext caller)
    {
        if (target is not Atom { Name: ProcessTraceNames.All } && (target is not Pid pid || pid.Node != runtime.Node || pid.Creation != runtime.InitializationPid.Creation))
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        lock (gate)
        {
            runtime.ThrowIfHalted();
            ReferenceTerm reference = runtime.MakeReference();
            Term notification = Term.Tuple(Term.A(ProcessTraceNames.Delivered), target, reference);
            caller.Mailbox.SendTraced(
                notification,
                null,
                true,
                traceAdmission: false
            );
            Admitted(caller, notification, Term.A(ProcessTraceNames.System));

            return reference;
        }
    }

    public void Sent(
        ProcessContext sender,
        Term destination,
        Term message,
        bool exists
    )
        => SentCore593(
            sender,
            destination,
            message,
            exists,
            null
        );

    internal void SentSnapshot593(
        ProcessContext sender,
        Term destination,
        Term message,
        bool exists,
        MailboxPublicationScope publication
    )
        => SentCore593(
            sender,
            destination,
            message,
            exists,
            publication
        );

    private void SentCore593(
        ProcessContext sender,
        Term destination,
        Term message,
        bool exists,
        MailboxPublicationScope? publication593
    )
    {
        foreach (var view in LiveTraceViews425()) view.SentCore593(
            sender,
            destination,
            message,
            exists,
            publication593
        );
        lock (gate)
        {
            if (runtime.IsHaltRequested)
                return;
            if (traceSend && !sender.Sensitive)
            {
                MatchSpecResult result = Run(
                    sendPattern,
                    sender,
                    Cons.From([destination, message]),
                    eventActions
                );
                if (!result.Matched || result.Value is Atom { Name: ErlangBooleanAtoms.False })
                    return;
                Output(
                    sender.Self,
                    ProcessTraceFlags.Send,
                    [Term.A(exists ? ProcessTraceNames.Send : ProcessTraceNames.MissingSend), message, destination],
                    result.Value,
                    publication593
                );
            }
        }
    }

    public void Admitted(ProcessContext receiver, Term message, Term? from = null)
        => AdmittedCore593(
            receiver,
            message,
            from,
            null
        );

    internal void AdmittedSnapshot593(
        ProcessContext receiver,
        Term message,
        Term? from,
        MailboxPublicationScope publication
    )
        => AdmittedCore593(
            receiver,
            message,
            from,
            publication
        );

    private void AdmittedCore593(
        ProcessContext receiver,
        Term message,
        Term? from,
        MailboxPublicationScope? publication593
    )
    {
        foreach (var view in LiveTraceViews425()) view.AdmittedCore593(
            receiver,
            message,
            from,
            publication593
        );
        lock (gate)
        {
            if (runtime.IsHaltRequested)
                return;
            if (traceReceive && !receiver.Sensitive)
            {
                Term source = from ?? Term.A(ProcessTraceNames.System);
                Term node = source is Pid sender ? Term.A(sender.Node) : source;
                Term pid = source is Pid ? source : Term.A(ProcessTraceNames.Undefined);
                MatchSpecResult result = Run(
                    receivePattern,
                    receiver,
                    Cons.From([node, pid, message]),
                    eventActions
                );
                if (!result.Matched || result.Value is Atom { Name: ErlangBooleanAtoms.False })
                    return;
                Output(
                    receiver.Self,
                    ProcessTraceFlags.Receive,
                    [Term.A(ProcessTraceNames.Receive), message],
                    result.Value,
                    publication593
                );
            }
        }
    }

    public ProcessTraceInvocation? Called(
        ProcessContext context,
        string module,
        string function,
        IReadOnlyList<Term> arguments
    )
        => CalledEntry(
            context,
            module,
            function,
            arguments,
            null
        );

    internal ProcessTraceInvocation? CalledEntry(
        ProcessContext context,
        string module,
        string function,
        IReadOnlyList<Term> arguments,
        object? entry
    )
    {
        if (context.OwnedExecutionEnabled683)
        {
            lock (gate)
                if (patterns.Count == 0 && namedSessions425.Count == 0)
                    return null; // Trace-hook linearization precedes later configuration.
            arguments = arguments.Select(context.CopyGuestEscape507).ToArray();
        }
        lock (gate)
        {
            if (sessionView425 || sessionsClosed425 || namedSessions425.Count == 0)
                return CalledLocal425(
                    context,
                    module,
                    function,
                    arguments,
                    entry
                );
            var children = new List<ProcessTraceChildInvocation>();
            foreach (var view in LiveTraceViews425())
                if (view.CalledLocal425(
                    context,
                    module,
                    function,
                    arguments,
                    entry
                ) is { } invocation)
                    children.Add(new(view, invocation));
            ProcessTraceInvocation? legacy = CalledLocal425(
                context,
                module,
                function,
                arguments,
                entry
            );

            return children.Count == 0 ? legacy : (legacy ?? new ProcessTraceInvocation(Nil.Value, false, false)) with { Children425 = children.ToArray() };
        }
    }

    private ProcessTraceInvocation? CalledLocal425(
        ProcessContext context,
        string module,
        string function,
        IReadOnlyList<Term> arguments,
        object? entry
    )
    {
        lock (gate)
        {
            runtime.ThrowIfHalted();
            if (context.Sensitive || !patterns.TryGetValue((module, function, arguments.Count), out ProcessTracePattern? pattern)
                || !pattern.MatchesEntry(entry))
                return null;
            ProcessTraceSettings? current = Current(context.Self);
            if (current is null || (current.Flags & ProcessTraceFlags.Call) == 0)
                return null;
            MatchSpecResult result = Run(
                pattern,
                context,
                Cons.From(arguments),
                callActions
            );
            if (!result.Matched)
                return null;
            Term final = current is not null && (current.Flags & ProcessTraceFlags.Arity) != 0 ? Term.I(arguments.Count) : Cons.From(arguments);
            if (result.Value is not Atom { Name: ErlangBooleanAtoms.False })
                Output(
                    context.Self,
                    ProcessTraceFlags.Call,
                    [Term.A(ProcessTraceNames.Call), Term.Tuple(Term.A(module), Term.A(function), final)],
                    result.Value
                );

            return new(Term.Tuple(Term.A(module), Term.A(function), Term.I(arguments.Count)), result.ReturnTrace, result.ExceptionTrace);
        }
    }

    public ValueTask<Term> Complete(ProcessContext context, ProcessTraceInvocation? invocation, ValueTask<Term> pending)
    {
        if (invocation is null || !invocation.ReturnTrace && !invocation.ExceptionTrace && invocation.Children425 is null)
            return pending;
        if (pending.IsCompletedSuccessfully)
        {
            Term value = pending.Result;
            Returned(context, invocation, value);

            return ValueTask.FromResult(value);
        }

        return AwaitCompletion(context, invocation, pending);
    }

    private async ValueTask<Term> AwaitCompletion(ProcessContext context, ProcessTraceInvocation invocation, ValueTask<Term> pending)
    {
        try
        {
            Term value = await pending;
            Returned(context, invocation, value);

            return value;
        }
        catch (ErlangException exception)
        {
            Failed(context, invocation, exception);
            throw;
        }
    }

    internal void Returned(ProcessContext context, ProcessTraceInvocation invocation, Term value)
    {
        value = context.CopyGuestEscape507(value);
        if (invocation.Children425 is { } children)
            foreach (var child in children) child.Owner.Returned(context, child.Invocation, value);
        lock (gate)
            if (invocation.ReturnTrace || invocation.ExceptionTrace)
                Output(context.Self, ProcessTraceFlags.Call, [Term.A(ProcessTraceNames.Return), invocation.Mfa, value]);
    }

    public void Failed(ProcessContext context, ProcessTraceInvocation? invocation, ErlangException exception)
    {
        if (invocation is null)
            return;

        Term portableReason507 = context.CopyGuestEscape507(exception.Reason);
        if (invocation?.Children425 is { } children)
            foreach (var child in children) child.Owner.Failed(context, child.Invocation, exception);
        lock (gate)
            if (invocation?.ExceptionTrace == true)
                Output(
                    context.Self,
                    ProcessTraceFlags.Call,
                    [Term.A(ProcessTraceNames.Exception), invocation.Mfa, Term.Tuple(Term.A(exception.ExceptionClass), portableReason507)]
                );
    }

    private static void RequireActions(MatchSpecProgram? program, ProcessTraceActions actions)
    {
        if (program is null)
            return;
        foreach (MatchSpecTraceAction action in program.RequiredTraceActions)
            if (!actions.Supports(action.Name, action.Arity))
                throw MatchSpecNames.UnsupportedAction(action.Name, action.Arity);
    }

    private static MatchSpecResult Run(
        ProcessTracePattern? pattern,
        ProcessContext context,
        Term against,
        ProcessTraceActions actions
    ) => pattern?.Program?.Run(
        context,
        against,
        MatchSpecRunMode.Production,
        actions
    ) ?? new(
        true,
        CoreModules.Boolean(true),
        false,
        false
    );

    public void Terminated(Pid tracee)
    {
        foreach (var view in LiveTraceViews425()) view.Terminated(tracee);
        lock (gate)
        {
            settings.Remove(tracee);
            if (newProcesses?.Tracer.Equals(tracee) == true)
                newProcesses = null;
        }
    }

    internal void StopForHalt()
    {
        CloseTraceSessions425();
        lock (gate)
        {
            newProcesses = null;
            settings.Clear();
            patterns.Clear();
            RefreshLocalEntries();
            sendPattern = null;
            receivePattern = null;
            traceSend = false;
            traceReceive = false;
        }
    }

    private ProcessTraceSettings? Current(Pid tracee)
    {
        if (!settings.TryGetValue(tracee, out ProcessTraceSettings? current))
            return null;
        if (!processes.ContainsKey(current.Tracer))
        {
            settings.Remove(tracee);

            return null;
        }

        return current;
    }

    private void Output(
        Pid tracee,
        ProcessTraceFlags flag,
        IReadOnlyList<Term> details,
        Term? matchValue = null,
        MailboxPublicationScope? publication593 = null
    )
    {
        ProcessTraceSettings? current = Current(tracee);
        if (current is null || (current.Flags & flag) == 0 || current.Tracer.Equals(tracee)
            || (processes.TryGetValue(tracee, out var actor) && actor.Sensitive))
            return;
        if (ReadonlyTraceOutputScope.TryPublish(
            this,
            tracee,
            current,
            details,
            matchValue
        )) return;
        var fields = new List<Term> { Term.A(ProcessTraceNames.Message), tracee };
        fields.AddRange(details);
        if (matchValue is not null && matchValue is not Atom { Name: ErlangBooleanAtoms.True })
            fields.Add(matchValue);
        Term? timestamp = null;
        if ((current.Flags & ProcessTraceFlags.Timestamp) != 0)
            timestamp = runtime.Clock.Timestamp(false);
        else if ((current.Flags & ProcessTraceFlags.StrictMonotonicTimestamp) != 0)
            timestamp = Term.Tuple(
                new Integer(ErlangClockState.MonotonicNanoseconds),
                runtime.UniqueMonotonic436.Next(false)
            );
        else if ((current.Flags & ProcessTraceFlags.MonotonicTimestamp) != 0)
            timestamp = new Integer(ErlangClockState.MonotonicNanoseconds);
        if (timestamp is not null)
        {
            fields[0] = Term.A(ProcessTraceNames.TimestampedMessage);
            fields.Add(timestamp);
        }
        processes[current.Tracer].Mailbox.SendTracedSnapshot593(
            new TupleTerm(fields),
            null,
            true,
            traceAdmission: false,
            publication593: publication593
        );
    }

    private static Term FlagList(ProcessTraceFlags flags) => Cons.From(new[]
    {
        ProcessTraceNames.Arity,
        ProcessTraceNames.Call,
        ProcessTraceNames.Receive,
        ProcessTraceNames.Send,
        ProcessTraceNames.MonotonicTimestamp,
        ProcessTraceNames.StrictMonotonicTimestamp,
        ProcessTraceNames.Timestamp
    }.Where(name => (flags & Flag(name)) != 0).Select(Term.A));

    private static ProcessTraceFlags Flag(string name) => name switch
    {
        ProcessTraceNames.Send => ProcessTraceFlags.Send,
        ProcessTraceNames.Receive => ProcessTraceFlags.Receive,
        ProcessTraceNames.Call => ProcessTraceFlags.Call,
        ProcessTraceNames.Arity => ProcessTraceFlags.Arity,
        ProcessTraceNames.Timestamp => ProcessTraceFlags.Timestamp,
        ProcessTraceNames.MonotonicTimestamp => ProcessTraceFlags.MonotonicTimestamp,
        ProcessTraceNames.StrictMonotonicTimestamp => ProcessTraceFlags.StrictMonotonicTimestamp,
        _ => ProcessTraceFlags.None
    };

    private static ErlangException Invalid(
        ProcessContext caller,
        IReadOnlyList<Term> arguments,
        string function,
        string? cause = null
    )
    {
        var fields = new List<KeyValuePair<Term, Term>> { new(Term.A(ProcessTraceNames.ErrorModule), Term.A(ProcessTraceNames.ErrorFormatter)) };
        if (cause is not null)
            fields.Add(new(Term.A(ProcessTraceNames.Cause), Term.A(cause)));

        var info = new MapTerm(fields);
        if (TraceErrorOrigin.TryCapture(caller, info, out ErlangException nativeError)) return nativeError;

        return new ErlangException(ErlangErrorReasons.BadArgument)
        {
            ExplicitStackTrace = true,
            StackTraceTerm = caller.CaptureErrorStack(Cons.From(arguments), info, function)
        };
    }
}
