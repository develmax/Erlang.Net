namespace Erlang.Otp;

internal sealed class ProcLibLifecycle : IManagedHibernateEntry
{
    private static readonly ProcLibLifecycle Entry = new();
    int IManagedHibernateEntry.LiveArguments => 3;

    public static void Register(ModuleRegistry registry)
    {
        foreach (int arity in new[] { 3, 5 })
            registry.Register(
                ProcLibNames.Module,
                ProcLibNames.Initializer,
                arity,
                Initialize
            );
        registry.Register(
            ProcLibNames.Module,
            ProcLibLifecycleNames.WakeUp,
            3,
            Entry.WakeUp
        );
        registry.Register(
            ProcLibNames.Module,
            ProcLibLifecycleNames.Hibernate,
            3,
            Hibernate
        );
    }

    internal static async ValueTask<Term> Initialize(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        await context.ReduceAsync(); // init_p
        FunctionTerm? callback = null;
        if (arguments.Count == 3)
            callback = arguments[2] as FunctionTerm ?? throw ProcLibSourceSites.FunctionClause(context, arguments);
        else
            RequireMfa(context, arguments, 2);
        // Two puts and either fun_info_mfa or trans_init.
        await context.ChargeAsync(3);
        context.Dictionary[ProcLibAtoms.Ancestors] = new Cons(arguments[0], arguments[1]);
        context.Dictionary[ProcLibAtoms.InitialCall] = callback is not null
            ? await context.Runtime.Modules.Call(
                context,
                ProcLibNames.Erlang,
                ProcLibNames.FunInfoMfa,
                callback
            )
            : ProcLibInitialCallTranslation.Translate(
                (Atom)arguments[2],
                (Atom)arguments[3],
                arguments[4]
            );

        return await Execute(
            context,
            callback,
            arguments.Skip(2).ToArray(),
            callback is not null ? ProcLibNames.Initializer : ProcLibLifecycleNames.InitializeApply,
            callback is not null ? arguments : arguments.Skip(2).ToArray()
        );
    }

    private ValueTask<Term> WakeUp(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        try
        {
            RequireMfa(context, arguments);
            // OTP 29.2.1 wake_up/3 executes allocate 2,3 after the guards.
            // Its protected apply may be the first allocation after sleep.
            context.Runtime.CheckBeamHeap(context, 2);
        }
        finally
        {
            context.ReleaseHibernateArguments(this);
        }

        return Execute(
            context,
            null,
            arguments,
            ProcLibLifecycleNames.WakeUp,
            arguments
        );
    }

    private static async ValueTask<Term> Hibernate(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        RequireMfa(context, arguments);

        await context.ReduceAsync();

        return await context.Runtime.Modules.Call(
            context,
            ProcLibNames.Erlang,
            ProcLibLifecycleNames.Hibernate,
            ProcLibAtoms.Module,
            ProcLibLifecycleAtoms.WakeUp,
            Cons.From(arguments)
        );
    }

    private static void RequireMfa(ProcessContext context, IReadOnlyList<Term> arguments, int offset = 0)
    {
        if (arguments[offset] is not Atom || arguments[offset + 1] is not Atom || arguments[offset + 2] is not Cons and not Nil)
            throw ProcLibSourceSites.FunctionClause(context, arguments);
    }

    private static async ValueTask<Term> Execute(
        ProcessContext context,
        FunctionTerm? callback,
        IReadOnlyList<Term> arguments,
        string function,
        IReadOnlyList<Term> frameArguments
    )
    {
        if (callback is null)
            await context.ReduceAsync(); // init_p_do_apply or wake_up
        // A lifecycle target charges its own entry. A rejected fun never enters.
        if (callback is null ? !ChargesEntry(context.Runtime.Modules, arguments) : callback.Arity == 0)
            await context.ReduceAsync();
        using var frame = context.EnterSourceWrapperBody(
            ProcLibNames.Module,
            function,
            frameArguments.Count
        );
        var location = callback is not null ? ProcLibSourceSites.Callback
            : function == ProcLibLifecycleNames.WakeUp ? ProcLibSourceSites.Wake : ProcLibSourceSites.InitialApply;
        using var site = context.EnterSourceCallSite(ProcLibNames.Module, location);
        // The process entry continuation survives the tail call to exit_p.
        using var entry = context.ManagedStackWords == 0 ? context.EnterManagedFrame(0) : null;
        try
        {
            // The protected call saves two Y registers. A nested report sees
            // them until the exception unwinds this invocation.
            using var invocation = context.EnterManagedFrame(2);

            return callback is not null
                ? await callback.Invoke(context, [])
                : await context.Runtime.Modules.Call(
                    context,
                    ProcLibNames.Erlang,
                    ProcLibLifecycleNames.Apply,
                    arguments[0],
                    arguments[1],
                    arguments[2]
                );
        }
        catch (ErlangException error)
        {
            // A failed zero-argument fun dispatch has both the faulting call
            // and its saved continuation at the same source position. Keep
            // them inside normal depth accounting, only during capture.
            Term trace = CaptureFailure(
                context,
                callback,
                error,
                frameArguments.Count
            );
            await context.ReduceAsync(); // exit_p
            using var exit = context.EnterManagedFrame(3);
            Term initial = context.Dictionary.GetValueOrDefault(ProcLibAtoms.InitialCall, ProcessInfoAtoms.Undefined);
            Term start = Nil.Value;
            if (initial is TupleTerm { Items: [Atom module, Atom initialFunction, Integer arity] })
                start = Term.Tuple(module, initialFunction, await ProcLibIntrospection.MakeDummyArguments(context, arity));
            await ProcLibCrashReportLogging.Report(
                context,
                error.ExceptionClass,
                error.Reason,
                start,
                trace,
                nested: entry is null
            );
            // Exit reason translation, raise and transfer to the enclosing catch.
            await context.ChargeAsync(4);
            Term reason = error.ExceptionClass switch
            {
                ErlangExceptionClasses.Error => Term.Tuple(error.Reason, trace),
                ErlangExceptionClasses.Throw => Term.Tuple(
                    Term.Tuple(ProcLibLifecycleAtoms.NoCatch, error.Reason),
                    trace
                ),
                _ => error.Reason
            };

            throw new ErlangException(reason, ErlangExceptionClasses.Exit)
            {
                StackTraceTerm = trace,
                ExplicitStackTrace = true
            };
        }
    }

    private static bool ChargesEntry(ModuleRegistry registry, IReadOnlyList<Term> arguments)
    {
        if (!arguments[0].Equals(ProcLibAtoms.Module) || arguments[1] is not Atom function)
            return false;
        ErlangFunction? implementation = function.Name switch
        {
            ProcLibNames.Initializer => Initialize,
            ProcLibLifecycleNames.WakeUp => Entry.WakeUp,
            ProcLibLifecycleNames.Hibernate => Hibernate,
            _ => null
        };
        if (implementation is null)
            return false;

        Term tail = arguments[2];
        int arity = 0;
        while (tail is Cons item && arity < 5)
        {
            tail = item.Tail;
            arity++;
        }

        return tail is Nil && registry.HasImplementation(
            ProcLibNames.Module,
            function.Name,
            arity,
            implementation
        );
    }

    private static Term CaptureFailure(
        ProcessContext context,
        FunctionTerm? callback,
        ErlangException error,
        int arity
    )
    {
        if (error.ExplicitStackTrace || error.AutomaticStackTraceCaptured)
            return error.StackTraceTerm;
        bool rejected = callback is { Arity: not 0 } && error.Reason is TupleTerm
        { Items: [Atom { Name: ErlangErrorReasons.BadArity }, _] };
        using var call = rejected ? context.EnterSourceWrapper(ProcLibNames.Module, ProcLibNames.Initializer, arity) : null;
        using var site = rejected ? context.EnterSourceCallSite(ProcLibNames.Module, ProcLibSourceSites.Callback) : null;

        return Cons.From(Cons.Items(error.StackTraceTerm).Concat(
            Cons.Items(context.CaptureErrorStack(Term.I(arity), null))
        ));
    }
}
