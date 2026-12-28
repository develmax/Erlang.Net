using C = Erlang.CerlNames;
using static Erlang.CerlClausesNames;
using static Erlang.Tests.ManagedCerlClausesTestNames;

namespace Erlang.Tests;

internal static class ManagedCerlClausesChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, Owners);
        test(Certainty, BoundValues);
        test(Guards, Select);
        test(Records, NativeRecord);
        test(Errors, Arity);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create() => ProcessRuntime.CreateWithOptionsAsync(
        new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Module, Dependencies),
            RuntimeModuleSelection.Managed(C.Module, C.Dependencies),
            RuntimeModuleSelection.Managed(ErlangModuleNames.Module),
            RuntimeModuleSelection.Managed(ListModuleNames.Module)
        ]),
        new RuntimeLibraryStartupOptions { ManagedOnly = true },
        CancellationToken.None
    );

    private static ValueTask<Term> Call(ProcessContext context, string name, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            Module,
            name,
            args
        );

    private static async Task Owners()
    {
        await using var original = new ProcessRuntime();
        Require(!original.Modules.IsModuleLoaded(Module));
        try
        {
            RuntimeModuleSelection.Managed(Module);

            throw new InvalidOperationException(Failure);
        }
        catch (ArgumentException error)
        {
            Require(error.Message.Contains(LibrarySelectionNames.Dependency, StringComparison.Ordinal));
        }
        await using var runtime = await Create();
        var target = runtime.LibrarySelection.Modules.Single(row => row.Module == Module);
        Require(target.ManagedAssemblies.Count > 0 && target.Exports.Count == Exports);
        Require(runtime.LibrarySelection.Modules.All(row => row.Backend == RuntimeModuleBackend.Managed));
        foreach (var export in target.Exports)
        {
            Require(runtime.Modules.HasExport(Module, export.Name, export.Arity));
            Require(runtime.Modules.SourceOwner(Module, export.Name, export.Arity) is not PreparedBeamImage);
        }

        runtime.AssertManagedOnly();
    }


    private static ValueTask<Term> Syntax(ProcessContext context, string name, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            C.Module,
            name,
            args
        );

    private static async Task BoundValues()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term a = await Syntax(context, C.CVar, Term.A(Bound));
            Term b = await Syntax(context, C.CVar, Term.A(Alias));
            Term literal = await Syntax(context, C.CInt, Term.I(7));
            Term pattern = await Syntax(context, C.CTuple, Term.List(literal, a));
            Term alias = await Syntax(
                context,
                C.CAlias,
                b,
                pattern
            );
            Term tuple = await Syntax(context, C.CTuple, Term.List(literal, literal));
            Term expected = Term.List(Term.Tuple(a, literal), Term.Tuple(b, tuple));
            Require((await Call(
                context,
                Match,
                alias,
                tuple
            )).Equals(Term.Tuple(Term.A(ErlangBooleanAtoms.True), expected)));
            Term unknown = Term.List(Term.Tuple(a, Term.A(Unknown)));
            Require((await Call(
                context,
                MatchList,
                Term.List(literal, a),
                Nil.Value
            )).Equals(Term.Tuple(Term.A(ErlangBooleanAtoms.False), unknown)));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Select()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term variable = await Syntax(context, C.CVar, Term.I(0));
            Term literal = await Syntax(context, C.CInt, Term.I(7));
            Term pats = Term.List(variable);
            Term yes = await Syntax(context, C.CAtom, Term.A(ErlangBooleanAtoms.True));
            Term no = await Syntax(context, C.CAtom, Term.A(ErlangBooleanAtoms.False));
            Term guard = await Syntax(context, C.CValues, Term.List(yes));
            Term certain = await Syntax(
                context,
                C.CClause,
                pats,
                guard,
                literal
            );
            Term possible = await Syntax(
                context,
                C.CClause,
                pats,
                variable,
                literal
            );
            Term impossible = await Syntax(
                context,
                C.CClause,
                pats,
                no,
                literal
            );
            Require((await Call(context, IsCatchall, certain)).Equals(Term.A(ErlangBooleanAtoms.True)));
            Require((await Call(context, AnyCatchall, Term.List(possible, impossible))).Equals(Term.A(ErlangBooleanAtoms.False)));
            Require((await Call(context, EvalGuard, variable)).Equals(Term.A(UnknownGuard)));
            Term result = await Call(
                context,
                Reduce,
                Term.List(impossible, certain, possible),
                Term.List(literal)
            );
            Term bindings = Term.List(Term.Tuple(variable, literal));
            Require(result.Equals(Term.Tuple(Term.A(ErlangBooleanAtoms.True), Term.Tuple(certain, bindings))));
            Term pending = await Call(context, Reduce, Term.List(possible, certain, possible));
            Require(pending.Equals(Term.Tuple(Term.A(ErlangBooleanAtoms.False), Term.List(possible, certain))));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task NativeRecord()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term name = await Syntax(context, C.CAtom, Term.A(Bound));
            Term record = await Syntax(
                context,
                C.CRecord,
                name,
                Nil.Value
            );
            Term tuple = await Syntax(context, C.CTuple, Term.List(name));
            Term map = await Syntax(context, C.CMapPattern, Nil.Value);
            Term pattern = await Syntax(context, C.CBinary, Nil.Value);
            Term bits = await Syntax(context, C.Abstract, new BitString(Array.Empty<byte>()));
            Require((await Call(
                context,
                Match,
                record,
                tuple
            )).Equals(Term.A(Impossible)));
            Require((await Call(
                context,
                Match,
                map,
                record
            )).Equals(Term.A(Impossible)));
            Require((await Call(
                context,
                Match,
                pattern,
                bits
            )).Equals(Term.Tuple(Term.A(ErlangBooleanAtoms.False), Nil.Value)));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Arity()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term variable = await Syntax(context, C.CVar, Term.I(0));
            Term literal = await Syntax(context, C.CInt, Term.I(7));
            try
            {
                await Call(
                    context,
                    MatchList,
                    Term.List(variable, literal),
                    Term.List(literal)
                );

                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.Reason.Equals(Term.A(ErlangErrorReasons.FunctionClause)));
                Term arguments = Term.List(Term.List(literal), Nil.Value, Term.List(Term.Tuple(variable, literal)));
                Term location = Term.List(Term.Tuple(Term.A(FileKey), Term.String(Source)), Term.Tuple(Term.A(LineKey), Term.I(432)));
                Term frame = Term.Tuple(
                    Term.A(Module),
                    Term.A(MatchList),
                    arguments,
                    location
                );
                Require(Cons.Items(error.StackTraceTerm).First().Equals(frame));
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }
}
