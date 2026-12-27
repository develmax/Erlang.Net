namespace Erlang;

internal static class ProcessSpawnOptionRegistrations
{
    public static void Register(ModuleRegistry registry)
    {
        foreach (int arity in new[] { 2, 3, 4, 5 })
            registry.RegisterCanonicalRuntimeRead535(
                ErlangModuleNames.Module,
                ProcessSpawnOptionNames.Function,
                arity,
                Start
            );
    }

    private static async ValueTask<Term> Start(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        bool remote = arguments.Count is 3 or 5;
        string node = context.Runtime.Node;
        if (remote)
            node = arguments[0] is Atom address ? address.Name : throw Invalid(context, arguments);
        // The local /5 wrapper reaches the /4 BIF only for two atoms
        // and list-shaped arguments and options. Improper cons cells pass
        // this guard. The BIF still checks the full lists.
        if (arguments.Count == 5 && node == context.Runtime.Node
            && (arguments[1] is not Atom || arguments[2] is not Atom
                || arguments[3] is not (Cons or Nil) || arguments[4] is not (Cons or Nil)))
            throw Invalid(context, arguments);
        // bif.c spawn_opt_4 attaches the badopt cause before validating the
        // target. This includes an invalid target and invalid options together.
        ProcessSpawnOptions? direct = arguments.Count >= 4 && node == context.Runtime.Node
            ? ParseOptions(context, arguments) : null;
        Func<ProcessContext, ValueTask<Term>> body;
        SequenceSpawnDescription description;
        if (arguments.Count is 2 or 3)
        {
            Term callback = arguments[remote ? 1 : 0];
            bool valid = !remote || node == context.Runtime.Node
                ? callback is FunctionTerm or TupleTerm { Items: [Atom, Atom] }
                : callback is FunctionTerm { Arity: 0 } or TupleTerm { Items: [Atom, Atom] };
            if (!valid)
                throw Invalid(context, arguments);
            body = RuntimeVmSpawnInput.Callback641(callback, Array.Empty<Term>());
            description = SequenceSpawnDescription.Callback(callback, arguments[^1]);
        }
        else
        {
            int offset = remote ? 1 : 0;
            if (arguments[offset] is not Atom module || arguments[offset + 1] is not Atom function)
                throw Invalid(context, arguments);
            try
            {
                _ = Cons.Items(arguments[offset + 2]).Count();
            }
            catch (ErlangException)
            {
                throw Invalid(context, arguments);
            }
            body = RuntimeVmSpawnInput.Mfa641(module.Name, function.Name, arguments[offset + 2]);
            description = SequenceSpawnDescription.Module(
                module,
                function,
                arguments[offset + 2],
                arguments[^1]
            );
        }
        ProcessSpawnOptions options;
        try
        {
            options = direct ?? (node == context.Runtime.Node
                ? ProcessSpawnOptions.Parse(arguments[^1], context.Runtime.ActorDispatchCapacity)
                : ProcessSpawnOptions.ParseRemote(arguments[^1]));
        }
        catch (ErlangException)
        {
            throw Invalid(context, arguments, true);
        }
        if (node != context.Runtime.Node)
        {
            var remoteResult = await context.Runtime.DistributionPending.TrySpawnConnectedAsync(
                context,
                node,
                description,
                options
            );
            if (remoteResult?.Value is { } value)
                return value;
            Term failure = remoteResult?.Failure ?? Term.A(NodeSpawnNames.Disconnected);
            if (!failure.Equals(Term.A(NodeSpawnNames.Disconnected)) && !failure.Equals(Term.A(DistributionSpawnNames.NotSupported)))
                throw Invalid(
                    context,
                    arguments,
                    failure.Equals(Term.A(ProcessSpawnOptionNames.BadOption)),
                    failure.Equals(Term.A(ProcessSpawnOptionNames.BadOption)) ? null : failure
                );
            body = child =>
            {
                child.Exit(failure);

                return ValueTask.FromResult<Term>(Nil.Value);
            };
        }

        try
        {
            _ = options.ResolveScheduler(context.Runtime.ActorDispatchCapacity);
        }
        catch (ErlangException)
        {
            throw Invalid(context, arguments, true);
        }

        return context.Runtime.SpawnWithOptions(
            context,
            body,
            options,
            arguments,
            node == context.Runtime.Node ? description : null
        );
    }

    internal static ProcessSpawnOptions ParseOptions(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        try
        {
            return ProcessSpawnOptions.Parse(arguments[^1], context.Runtime.ActorDispatchCapacity);
        }
        catch (ErlangException)
        {
            throw Invalid(context, arguments, true);
        }
    }

    internal static ErlangException Invalid(
        ProcessContext context,
        IReadOnlyList<Term> arguments,
        bool badOption = false,
        Term? reason = null
    )
    {
        // The tuple clause calls the /4 BIF without a catch. Its source
        // frame remains below the failed BIF, unlike the local /3 wrapper.
        using var caller = arguments is [TupleTerm { Items: [Atom, Atom] }, _]
            && context.CaptureExecutionChain() is
            { Module: ErlangModuleNames.Module, Function: ProcessSpawnOptionNames.Function, Arity: 2 }
            ? context.EnterSourceLocation(ErlangErrorHelperMetadata.SpawnOptionTupleCaller) : null;
        if (arguments is [TupleTerm { Items: [Atom, Atom] } pair, var options])
            arguments = [Term.A(ErlangModuleNames.Module), Term.A(ErlangBasicBifNames.Apply), Term.List(pair, Nil.Value), options];
        else if (arguments is [var node, TupleTerm { Items: [Atom, Atom] } remotePair, var remoteOptions]
            && !node.Equals(Term.A(context.Runtime.Node)))
            arguments = [node, Term.A(ErlangModuleNames.Module), Term.A(ErlangBasicBifNames.Apply),
                Term.List(remotePair, Nil.Value), remoteOptions];
        var fields = new List<KeyValuePair<Term, Term>>
        {
            new(Term.A(ProcessSpawnOptionNames.ErrorModule), Term.A(ProcessSpawnOptionNames.ErrorFormatter))
        };
        if (badOption)
            fields.Add(new(Term.A(ProcessSpawnOptionNames.Cause), Term.A(ProcessSpawnOptionNames.BadOption)));

        return new ErlangException(reason ?? Term.A(ErlangErrorReasons.BadArgument))
        {
            ExplicitStackTrace = true,
            StackTraceTerm = context.CaptureErrorStack(
                Cons.From(arguments),
                new MapTerm(fields),
                ProcessSpawnOptionNames.Function,
                RuntimeNativeErrorMetadata.SpawnOptionLocation(context, arguments, badOption)
            )
        };
    }
}
