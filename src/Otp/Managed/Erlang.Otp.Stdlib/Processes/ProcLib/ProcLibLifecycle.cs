namespace Erlang.Otp;

internal static class ProcLibLifecycle
{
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
            WakeUp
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
            callback = arguments[2] as FunctionTerm ?? throw new ErlangException(ErlangErrorReasons.FunctionClause);
        else
            RequireMfa(arguments.Skip(2).ToArray());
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

    private static ValueTask<Term> WakeUp(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        RequireMfa(arguments);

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
        RequireMfa(arguments);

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

    private static void RequireMfa(IReadOnlyList<Term> arguments)
    {
        if (arguments[0] is not Atom || arguments[1] is not Atom || arguments[2] is not Cons and not Nil)
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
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
            ProcLibLifecycleNames.WakeUp => WakeUp,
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
