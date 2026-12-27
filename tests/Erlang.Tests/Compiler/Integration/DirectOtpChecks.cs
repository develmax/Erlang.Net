using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.DirectOtpTestNames;

namespace Erlang.Tests;

internal static class DirectOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, Owners);
        test(Opcodes, Decode);
        test(Callbacks, Behaviour);
        test(Guards, Patterns);
        test(ParallelReads, Concurrent);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create(params string[] names) => ProcessRuntime.CreateWithOptionsAsync(
        new RuntimeLibrarySelection(names.Select(name => RuntimeModuleSelection.Managed(name))),
        new RuntimeLibraryStartupOptions { ManagedOnly = true },
        CancellationToken.None
    );

    private static ValueTask<Term> Call(
        ProcessContext context,
        string name,
        string function,
        params Term[] args
    ) => context.Runtime.Modules.Call(
        context,
        name,
        function,
        args
    );

    private static async Task Owners()
    {
        await using var one = await Create(M.Name_xmerl_text);
        Require(one.LibrarySelection.Modules.Count == 1);
        Require(!one.Modules.IsModuleLoaded(M.Name_erl_bifs));
        await using var actor = new RuntimeNodeFoundationHostActor(one);
        await actor.InvokeAsync(async context =>
        {
            Require(await Call(context, M.Name_xmerl_text, Inheritance) is Nil);
            Term text = new Cons(Term.I(7), Term.A(Data));
            Term result = await Call(
                context,
                M.Name_xmerl_text,
                Root,
                text,
                Nil.Value,
                Nil.Value,
                Term.A(Data)
            );
            Require(result.Equals(text));

            return true;
        });
        one.AssertManagedOnly();

        await using var all = await Create(M.Standalone);
        Require(all.LibrarySelection.Modules.Count == Modules);
        Require(all.LibrarySelection.Modules.Sum(row => row.Exports.Count) == Exports);
        foreach (var owner in all.LibrarySelection.Modules)
        {
            Require(owner.ManagedAssemblies.Count > 0 && owner.Backend == RuntimeModuleBackend.Managed);
            foreach (var export in owner.Exports)
                Require(all.Modules.SourceOwner(owner.Module, export.Name, export.Arity) is not PreparedBeamImage);
        }
        all.AssertManagedOnly();
    }

    private static async Task CheckError(
        ProcessContext context,
        string module,
        string function,
        int line,
        string reason,
        params Term[] args
    )
    {
        try
        {
            await Call(
                context,
                module,
                function,
                args
            );

            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(Term.A(reason)));
            Term location = line == 0 ? Nil.Value : Term.List(
                Term.Tuple(Term.A(FileKey), Term.String(module + SourceExtension)),
                Term.Tuple(Term.A(LineKey), Term.I(line))
            );
            Term expected = Term.Tuple(
                Term.A(module),
                Term.A(line == 0 ? GeneratedInfo : function),
                Term.List(args),
                location
            );
            Require(Cons.Items(error.StackTraceTerm).First().Equals(expected));
        }
    }

    private static async Task Decode()
    {
        await using var runtime = await Create(M.Name_beam_opcodes, M.Name_erl_bifs);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term label = await Call(
                context,
                M.Name_beam_opcodes,
                Opcode,
                Term.A(Entry),
                Term.I(1)
            );
            Require(label.Equals(Term.I(1)));
            Term obsolete = await Call(
                context,
                M.Name_beam_opcodes,
                Opname,
                Term.I(94)
            );
            Require(obsolete.Equals(Term.Tuple(Term.A(Obsolete), Term.I(0))));
            await CheckError(
                context,
                M.Name_beam_opcodes,
                Opcode,
                203,
                ErlangErrorReasons.BadArgument,
                Term.A(Obsolete),
                Term.I(0)
            );
            await CheckError(
                context,
                M.Name_beam_opcodes,
                Opname,
                397,
                ErlangErrorReasons.BadArgument,
                new FloatTerm(1.0)
            );
            Term result = await Call(
                context,
                M.Name_erl_bifs,
                Classify,
                Term.A(ErlangModuleNames.Module),
                Term.A(ErlangModuleNames.Throw),
                Term.I(1)
            );
            Require(result.Equals(Term.A(ErlangBooleanAtoms.True)));
            result = await Call(
                context,
                M.Name_erl_bifs,
                Classify,
                Term.A(ErlangModuleNames.Module),
                Term.A(ErlangModuleNames.Throw),
                new FloatTerm(1.0)
            );
            Require(result.Equals(Term.A(ErlangBooleanAtoms.False)));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Behaviour()
    {
        await using var runtime = await Create(M.Name_logger_handler, M.Name_mnesia_backend_type, M.Name_snmpm_user_old);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term callbacks = await Call(
                context,
                M.Name_logger_handler,
                Info,
                Term.A(Required)
            );
            Require(Cons.Items(callbacks).First().Equals(Term.Tuple(Term.A(Adding), Term.I(1))));
            Require(Cons.Items(callbacks).Contains(Term.Tuple(Term.A(Logging), Term.I(2))));
            Term optional = await Call(
                context,
                M.Name_logger_handler,
                Info,
                Term.A(Optional)
            );
            Require(!Cons.Items(optional).Contains(Term.Tuple(Term.A(Logging), Term.I(2))));
            await CheckError(
                context,
                M.Name_logger_handler,
                Info,
                0,
                ErlangErrorReasons.FunctionClause,
                Term.A(Unknown)
            );
            await CheckError(
                context,
                M.Name_mnesia_backend_type,
                Info,
                40,
                ErlangErrorReasons.FunctionClause,
                Term.A(Optional)
            );
            Term legacy = await Call(
                context,
                M.Name_snmpm_user_old,
                Info,
                Term.A(Unknown)
            );
            Require(legacy.Equals(Term.A(Undefined)));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Patterns()
    {
        await using var runtime = await Create(M.Name_snmpa_net_if_filter, M.Name_odbc_sup);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term value = await Call(
                context,
                M.Name_snmpa_net_if_filter,
                Accept,
                Term.A(Data),
                Nil.Value
            );
            Require(value.Equals(Term.A(ErlangBooleanAtoms.True)));
            value = await Call(
                context,
                M.Name_snmpa_net_if_filter,
                Accept,
                Nil.Value,
                Term.I(1)
            );
            Require(value.Equals(Term.A(ErlangBooleanAtoms.True)));
            await CheckError(
                context,
                M.Name_snmpa_net_if_filter,
                Accept,
                30,
                ErlangErrorReasons.FunctionClause,
                Nil.Value,
                new FloatTerm(1.0)
            );
            await CheckError(
                context,
                M.Name_odbc_sup,
                Start,
                31,
                ErlangErrorReasons.FunctionClause,
                new Cons(Term.I(1), Term.A(Data))
            );
            Term children = await Call(
                context,
                M.Name_odbc_sup,
                Start,
                Term.List(Term.A(Data))
            );
            Require(children is TupleTerm { Items: [Atom { Name: Adjusted }, TupleTerm { Items: [_, Cons { Head: TupleTerm { Items: [Atom { Name: Data }, ..] } }] }] });

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Concurrent()
    {
        await using var runtime = await Create(M.Name_xmerl_text, M.Name_beam_opcodes);
        var tasks = Enumerable.Range(1, Workers).Select(async id =>
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);

            return await actor.InvokeAsync(async context =>
            {
                Term text = Term.List(Term.I(id));
                for (int index = 1; index <= Iterations; index++)
                {
                    Term entry = await Call(
                        context,
                        M.Name_beam_opcodes,
                        Opname,
                        Term.I(index)
                    );
                    Require(entry is TupleTerm { Items.Count: 2 });
                    Term result = await Call(
                        context,
                        M.Name_xmerl_text,
                        Root,
                        text,
                        Nil.Value,
                        Nil.Value,
                        entry
                    );
                    Require(result.Equals(text));
                }

                return text;
            });
        });
        Term[] values = await Task.WhenAll(tasks);
        Require(values.Distinct().Count() == Workers);
        runtime.AssertManagedOnly();
    }
}
