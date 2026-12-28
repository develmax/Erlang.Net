namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal ValueTask<Term> CallVmMfaRoot641(
        ProcessContext context,
        string module,
        string function,
        IReadOnlyList<Term> arguments,
        RuntimeProcessPayload? resumedArguments641 = null,
        Term? spawnList = null
    )
    {
        bool genuine;
        Term[]? registers = null;
        lock (gate)
        {
            var key = (module, function, arguments.Count);
            var kind = functions.TryGetValue(key, out var body)
                ? SelectedOwnedBinding507(key, body) : OwnedBindingKind.Opaque;
            genuine = kind is OwnedBindingKind.CompilerGuest or OwnedBindingKind.PreparedGuest;
            if (kind == OwnedBindingKind.PreparedGuest && spawnList is null && context.HasHibernateArguments)
                registers = context.ResumeBeamHibernateArguments(body!, arguments);
        }
        if (!genuine)
            return CallLegacyVmRoot641(
                context,
                module,
                function,
                arguments,
                resumedArguments641
            );

        if (!context.OwnedExecutionEnabled683)
        {
            if (resumedArguments641?.Graph641 is { HasGraphReferences593: true })
                context.ActivateGenuineVmExecution683(resumedArguments641);
            else
                context.AdmitOrdinaryGuestCollector();
        }

        return ExecuteVmRoot641(
            context,
            arguments,
            resumedArguments641,
            (rootedArguments, _) => CallInto506(
                context,
                module,
                function,
                rootedArguments.ToArray()
            ),
            null,
            spawnList is null ? null : (module, function, spawnList),
            registers is null ? null : (module, function, registers)
        );
    }

    internal ValueTask<Term> CallVmCallbackRoot641(
        ProcessContext context,
        Term callback,
        IReadOnlyList<Term> arguments,
        RuntimeProcessPayload? resumedArguments641 = null
    )
    {
        if (callback is FunctionTerm callable && callable.Arity == arguments.Count
            && RuntimeStoredFunctionRecipes.TryCaptureTransfer506(context.Runtime, callable, out var recipe)
            && recipe is ICanonicalGuestRecipe admitted && admitted.AdmittedTo507(context.Runtime))
        {
            if (!context.OwnedExecutionEnabled683)
                context.AdmitOrdinaryGuestCollector();

            return ExecuteVmRoot641(
                context,
                arguments,
                resumedArguments641,
                (rootedArguments, rootedCallable) => context.InvokeGuestFunction507(rootedCallable!, rootedArguments),
                callable
            );
        }

        return CallLegacyVmRoot641(
            context,
            ErlangModuleNames.Module,
            ErlangBasicBifNames.Apply,
            [callback, Cons.From(arguments)],
            resumedArguments641
        );
    }

    private async ValueTask<Term> CallLegacyVmRoot641(
        ProcessContext context,
        string module,
        string function,
        IReadOnlyList<Term> arguments,
        RuntimeProcessPayload? resumed
    )
    {
        try
        {
            _ = await Call(
                context,
                module,
                function,
                arguments.ToArray()
            ).ConfigureAwait(false);

            return Nil.Value;
        }
        catch (ErlangException error) when (resumed is not null)
        {
            using var atoms = new AtomNameScope(context.Runtime.AtomNames);
            // Error graphs may embed dynamic native values or module literals.
            // Capture before the genuine resumed producer releases its custody.
            Term reason = error.ExceptionClass == ErlangExceptionClasses.Exit ? error.Reason
                : Term.Tuple(
                    error.ExceptionClass == ErlangExceptionClasses.Throw
                    ? Term.Tuple(Term.A(ErlangErrorReasons.NoCatch), error.Reason) : error.Reason,
                    error.StackTraceTerm
                );
            RuntimeProcessPayload captured = RuntimeProcessPayload.PrepareWithLiteral814(
                context.Runtime,
                context,
                reason,
                resumed.Graph641?.LiteralRoots801
            );
            ProcessVmFailure failure;
            try
            {
                failure = new ProcessVmFailure(context, captured);
            }
            catch (Exception allocationFailure)
            {
                try
                {
                    captured.Close641();
                }
                catch (Exception cleanupFailure)
                {
                    throw new AggregateException(allocationFailure, cleanupFailure);
                }
                throw;
            }
            throw failure;
        }
        finally
        {
            resumed?.Close641();
        }
    }

    private async ValueTask<Term> ExecuteVmRoot641(
        ProcessContext context,
        IReadOnlyList<Term> arguments,
        RuntimeProcessPayload? resumed,
        Func<IReadOnlyList<Term>, FunctionTerm?, ValueTask<Term>> body,
        FunctionTerm? callable,
        (string Module, string Function, Term List)? spawn = null,
        (string Module, string Function, Term[] Registers)? wake = null
    )
    {
        RuntimeProcessPayload? payload = null;
        ProcessVmFailure? failure = null;
        OwnedTermInvocation? root = null;
        Exception? flow = null;
        bool transferred = false;
        bool previous = context.VmSourceRoot641;
        try
        {
            if (!ReferenceEquals(context.Runtime.Modules, this) || context.CurrentOwned506 is not null
                || !RuntimeActorExecutionTurn.IsOwnedBy(context))
                throw new InvalidOperationException(RuntimeProcessPayloadNames.Invalid);
            payload = RuntimeProcessPayload.Reserve641(context.Runtime, context);
            failure = new ProcessVmFailure(context, payload); // BEFORE native capture
            if (wake is { } target)
            {
                // These are already local, rooted terms. Importing the
                // portable payload again can allocate a fresh slab before
                // the very first allocation test of the resumed function.
                root = context.EnterOwnedInvocation506(target.Registers)!;
                root.PrepareResumedMfa(target.Module, target.Function);
                context.ReleaseHibernateArguments();
            }
            else
            {
                root = context.EnterOwnedInvocationWithLiteral801(
                    arguments,
                    resumed?.Graph641?.LiteralRoots801
                )!;
            }
            FunctionTerm? rootedCallable = callable is null ? null : (FunctionTerm)(resumed is null
                ? root.HoldGuestResult507(callable)
                : root.HoldGuestResultWithLiteral801(callable, resumed.Graph641?.LiteralRoots801));
            // New real frame owns resumed inputs before the old producer ends.
            if (rootedCallable is { Arity: 0 } && arguments.Count == 0 && resumed is not null)
                rootedCallable = root.PrepareSpawnCallback(rootedCallable);
            if (spawn is { } entry)
                root.PrepareSpawnMfa(
                    entry.Module,
                    entry.Function,
                    entry.List,
                    resumed?.Graph641?.LiteralRoots801
                );
            resumed?.Close641();
            resumed = null;
            context.VmSourceRoot641 = true;
            try
            {
                if (root.HasSpawnCallback) await context.ReduceAsync();
                _ = await body(root.Arguments, rootedCallable).ConfigureAwait(false);
            }
            catch (ErlangException error)
            {
                using var atoms = new AtomNameScope(context.Runtime.AtomNames);
                Term reason = error.ExceptionClass == ErlangExceptionClasses.Exit ? error.Reason
                    : Term.Tuple(
                        error.ExceptionClass == ErlangExceptionClasses.Throw
                        ? Term.Tuple(Term.A(ErlangErrorReasons.NoCatch), error.Reason) : error.Reason,
                        error.StackTraceTerm
                    );
                // Nested EXISTING Transfer retained these terms into root.
                payload.Capture641(reason);
                flow = failure;
                transferred = true;
            }
            catch (ProcessHibernateTransfer hibernate) when (hibernate.GuestArguments641)
            {
                payload.Capture641(Term.Tuple(hibernate.Arguments.ToArray()));
                hibernate.SetVmArguments641(((TupleTerm)payload.Value641).Items, payload);
                flow = hibernate;
                transferred = true;
            }
        }
        catch (Exception error)
        {
            flow = error;
        }
        finally
        {
            context.VmSourceRoot641 = previous;
            resumed?.Close641();
            try
            {
                root?.Dispose();
            }
            catch (Exception teardown)
            {
                if (flow is ProcessVmFailure captured) captured.Teardown641 = teardown;
                else if (flow is ProcessHibernateTransfer hibernate && transferred) hibernate.Teardown641 = teardown;
                else flow = flow is null ? teardown : new AggregateException(flow, teardown);
            }
            if (!transferred) payload?.Close641();
        }
        if (flow is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(flow).Throw();

        return Nil.Value; // actual spawned body result is discarded, no Host export
    }
}
