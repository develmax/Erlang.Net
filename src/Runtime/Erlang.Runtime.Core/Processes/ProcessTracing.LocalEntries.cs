namespace Erlang;

internal sealed partial class ProcessTracing
{
    private volatile bool hasLocalBeamEntries;
    private long nextBreakpointOrder;
    internal bool HasLocalBeamEntries => hasLocalBeamEntries;

    private void RefreshLocalEntries()
    {
        var root = runtime.ProcessTracing;
        root.hasLocalBeamEntries = root.patterns.Values.Any(pattern => pattern.LocalBeam) ||
            root.namedSessions425.Any(session => session.Alive &&
                session.Tracing.patterns.Values.Any(pattern => pattern.LocalBeam));
    }

    private Term InstallCallPattern(
        ProcessTracePattern pattern,
        bool enable,
        bool local,
        Func<(string Module, string Function, int Arity), bool> selected
    )
    {
        // Resolve the exact entries without holding the process-table gate.
        // A breakpoint belongs to this image or delegate, never its name.
        var entries = runtime.Modules.TraceEntries(local, selected);
        var changes = entries.Select(pair => (pair.Key, Target: pair.Value, Pattern: !enable ? pattern : pattern with
        {
            Entry = new(pair.Value),
            Local = local,
            LocalBeam = local && pair.Value is ModuleCodeImage
        })).ToArray();
        lock (gate)
        {
            runtime.ThrowIfHalted();
            RequireTraceLive425();
            long order = 0;
            if (enable)
            {
                patterns.EnsureCapacity(checked(patterns.Count + changes.Length));
                order = checked(++runtime.ProcessTracing.nextBreakpointOrder);
            }
            // erl_bif_trace.c clears matching local breakpoints before
            // installing global export trampolines, including private
            // functions that do not contribute to the global result count.
            if (enable && !local)
                foreach (var key in patterns.Where(pair => pair.Value.Local && selected(pair.Key))
                    .Select(pair => pair.Key).ToArray())
                    patterns.Remove(key);
            foreach (var change in changes)
            {
                patterns.TryGetValue(change.Key, out var existing);
                if (enable)
                {
                    // Replacing a match specification in the same scope
                    // preserves the breakpoint's place in its session list.
                    change.Pattern.Order = existing is not null && local == existing.Local &&
                        existing.MatchesEntry(change.Target) ? existing.Order : order;
                    patterns[change.Key] = change.Pattern;
                }
                else if (existing is not null && local == existing.Local)
                    patterns.Remove(change.Key);
            }
            RefreshLocalEntries();
        }

        return Term.I(changes.Length);
    }

    private ProcessTracePattern? ActiveBreakpoint(
        (string Module, string Function, int Arity) key, (object? Local, object? Export) targets
    )
    {
        if (!patterns.TryGetValue(key, out var pattern)) return null;
        var current = pattern.Local ? targets.Local : targets.Export;
        if (current is not null && pattern.MatchesEntry(current)) return pattern;
        patterns.Remove(key);
        RefreshLocalEntries();

        return null;
    }

    private Term FunctionTraceInfo((string Module, string Function, int Arity) key, Atom item)
    {
        var targets = runtime.Modules.TraceTargets(key);
        var pattern = ActiveBreakpoint(key, targets);
        if (targets.Local is null) return Term.A(ProcessTraceNames.Undefined);
        if (pattern is null) return CoreModules.Boolean(false);
        if (item.Name == ProcessTraceNames.MatchSpec) return pattern.Source;

        return Term.A(pattern.Local ? ProcessTraceNames.Local : ProcessTraceNames.Global);
    }

    private Term FunctionTraceSessions((string Module, string Function, int Arity) key)
    {
        var targets = runtime.Modules.TraceTargets(key);
        if (targets.Local is null) return Term.A(ProcessTraceNames.Undefined);
        var found = new List<(ProcessTracePattern Pattern, Term Session)>();
        if (ActiveBreakpoint(key, targets) is { } legacy)
            found.Add((legacy, Term.Tuple(Term.A(InternalTraceNames.Legacy), Term.A(InternalTraceNames.Default))));
        foreach (var state in namedSessions425)
            if (state.Alive && state.Tracing.ActiveBreakpoint(key, targets) is { } pattern)
                found.Add((pattern, state.WeakTerm));

        // erl_bif_trace.c function_traced_by_sessions starts with export
        // entries. beam_bp.c prepends locals ahead of that list. Within
        // each scope the first installed session is observed first.
        return Cons.From(found.OrderByDescending(row => row.Pattern.Local)
            .ThenBy(row => row.Pattern.Order).Select(row => row.Session));
    }

    internal ProcessTraceInvocation? EnteredLocalBeam(
        ProcessContext context,
        ModuleCodeImage image,
        string function,
        IReadOnlyList<Term> arguments
    )
    {
        var key = (image.Module, function, arguments.Count);
        lock (gate)
        {
            if (!HasLocalBeamEntries || context.Sensitive) return null;

            bool Interested(ProcessTracing view) => view.patterns.TryGetValue(key, out var entry) &&
                entry.MatchesEntry(image) && view.Current(context.Self) is { } settings &&
                (settings.Flags & ProcessTraceFlags.Call) != 0;
            if (!Interested(this) && !namedSessions425.Any(session => session.Alive && Interested(session.Tracing)))
                return null;
        }
        // A fun may still execute retained old code. Reusing its MFA, or
        // even the exact same BEAM bytes, cannot activate a new breakpoint.
        if (!runtime.Modules.IsCurrentTraceImage(image)) return null;

        return CalledEntry(
            context,
            image.Module,
            function,
            arguments,
            image
        );
    }
}
