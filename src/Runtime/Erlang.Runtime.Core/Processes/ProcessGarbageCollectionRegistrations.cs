namespace Erlang;

internal static class ProcessGarbageCollectionRegistrations
{
    public static void Register(ModuleRegistry registry)
    {
        foreach (int arity in new[] { 0, 1, 2 })
            registry.Register(
                ErlangModuleNames.Module,
                ProcessGarbageCollectionNames.Function,
                arity,
                Collect
            );
        registry.Register(
            ErlangModuleNames.Module,
            ProcessGarbageCollectionNames.MessageAreaFunction,
            0,
            (_, _) => throw new ErlangException(ProcessGarbageCollectionNames.MessageAreaError)
        );
    }

    private static async ValueTask<Term> Collect(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        bool guest = context.VmStorageBackingEnabled && RuntimeActorExecutionTurn.IsOwnedBy(context);
        bool wrapper = arguments.Count != 0 && guest;
        bool charge = guest && context.InBeamExecution;
        // Direct registry dispatch replaces the erlang.erl wrappers. Account
        // for each entered function and its return, including get_gc_opts.
        int wrappers = arguments.Count == 1 ? 2 : 1;
        if (charge) await context.ChargeAsync(wrappers);
        // erlang:garbage_collect/0 ends with call_ext_only to the heavy
        // erts_internal BIF. x86/ops.tab inserts allocate 0 before it.
        if (charge && arguments.Count == 0)
            context.Runtime.CheckBeamHeap(context, 0);
        if (wrapper && arguments.Count == 1)
            context.Runtime.CheckBeamHeap(context, ProcessGarbageCollectionParameters.WrapperLocals);
        using var outer = wrapper && arguments.Count == 1
            ? context.EnterManagedFrame(ProcessGarbageCollectionParameters.WrapperLocals) : null;
        ProcessGarbageCollectionOptions options;
        try
        {
            var list = arguments.Count == 2 ? arguments[1] : Nil.Value;
            if (charge && wrapper) await context.ReduceAsync();
            options = wrapper ? ProcessGarbageCollectionOptions.ParseOwned(context, list)
                : ProcessGarbageCollectionOptions.Parse(list);
            if (charge && wrapper) await context.ReduceAsync();
        }
        catch (ErlangException exception) when (exception.Reason.Equals(Term.A(ProcessGarbageCollectionNames.BadOption)))
        {
            throw InvalidArguments(context, arguments, true);
        }
        using var locals = wrapper
            ? context.EnterManagedFrame(ProcessGarbageCollectionParameters.OptionLocals) : null;
        Term target = arguments.Count == 0 ? context.Self : arguments[0];
        if (target is not Pid pid || pid.Node != context.Runtime.Node ||
            options.Type is not Atom { Name: ProcessGarbageCollectionNames.Major or ProcessGarbageCollectionNames.Minor })
            throw InvalidArguments(context, arguments, false);

        // The Windows BEAM JIT keeps both return addresses during the
        // tail-dispatched zero-arity call. The option wrapper already
        // holds one of them in its managed frame.
        using var call = guest && !options.Async && pid.Equals(context.Self)
            ? context.EnterManagedFrame(wrapper ? 0 : 1) : null;

        var outcome = await context.Runtime.CollectProcessGarbage(context, pid, options);
        if (charge) await context.ChargeAsync(wrappers);

        return outcome;
    }

    private static ErlangException InvalidArguments(ProcessContext context, IReadOnlyList<Term> arguments, bool badOption)
    {
        var entries = new List<KeyValuePair<Term, Term>>
        {
            new(Term.A(ProcessGarbageCollectionNames.ErrorModuleKey), Term.A(ProcessGarbageCollectionNames.ErrorFormatter))
        };
        if (badOption)
            entries.Add(new(Term.A(ProcessGarbageCollectionNames.ErrorCauseKey), Term.A(ProcessGarbageCollectionNames.BadOption)));

        // These are the same original erlang.erl helper functions used by
        // other wrapper BIFs, not unrelated equal-valued line constants.
        Term location = badOption
            ? PortErrorSourceLocations.BadArgumentWithCause
            : arguments.Count == 1
                ? PortErrorSourceLocations.ErrorWithInfo
                : ErlangErrorHelperMetadata.BadArgumentWithInfo;

        return new ErlangException(ErlangErrorReasons.BadArgument)
        {
            ExplicitStackTrace = true,
            StackTraceTerm = context.CaptureErrorStack(
                Cons.From(arguments),
                new MapTerm(entries),
                ProcessGarbageCollectionNames.Function,
                location
            )
        };
    }
}
