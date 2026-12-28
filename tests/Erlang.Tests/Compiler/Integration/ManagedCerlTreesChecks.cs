using C = Erlang.CerlNames;
using static Erlang.CerlTreesNames;
using static Erlang.Tests.ManagedCerlTreesTestNames;

namespace Erlang.Tests;

internal static class ManagedCerlTreesChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, Owners);
        test(Traversal, Walk);
        test(VariablesTest, Scope);
        test(Labels, Binding);
        test(Errors, TailFailure);
        test(Concurrent, SharedInputs);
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
            RuntimeModuleSelection.Managed(OrdsetCoreNames.Module),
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

    private static async Task Walk()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term literal = await Syntax(context, C.Abstract, Term.List(Term.I(1), Term.I(2)));
            Require((await Call(context, Depth, literal)).Equals(Term.I(0)));
            Require((await Call(context, Size, literal)).Equals(Term.I(5)));
            var visited = new List<Term>();
            var visitor = new FunctionTerm(1, (_, args) =>
            {
                visited.Add(args[0]);

                return ValueTask.FromResult(args[0]);
            });
            Require((await Call(
                context,
                Map,
                visitor,
                literal
            )).Equals(literal));
            Require(visited.Count == 5 && visited[^1].Equals(literal));
            Require((await Syntax(context, C.Concrete, visited[0])).Equals(Term.I(1)));
            Require((await Syntax(context, C.Concrete, visited[1])).Equals(Term.I(2)));
            Require((await Syntax(context, C.Concrete, visited[2])) is Nil);

            Term variable = await Syntax(context, C.CVar, Term.I(7));
            Term input = await Syntax(context, C.CValues, Term.List(variable, literal));
            var pre = new FunctionTerm(2, (_, args) =>
                ValueTask.FromResult<Term>(args[0].Equals(literal) ? Term.A(Skip) : Term.Tuple(args[0], args[1])));
            var post = new FunctionTerm(2, (_, args) =>
                ValueTask.FromResult<Term>(Term.Tuple(args[0], new Integer(((Integer)args[1]).Value + 1))));
            Term output = await Call(
                context,
                Mapfold,
                pre,
                post,
                Term.I(0),
                input
            );
            Require(output.Equals(Term.Tuple(input, Term.I(2))));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async ValueTask<Term> Sample(ProcessContext context)
    {
        Term variable = await Syntax(context, C.CVar, Term.A(Bound));
        Term argument = await Syntax(context, C.CVar, Term.I(8));
        Term free = await Syntax(context, C.CVar, Term.I(9));
        Term body = await Syntax(context, C.CValues, Term.List(variable, free));

        return await Syntax(
            context,
            C.CLet,
            Term.List(variable),
            argument,
            body
        );
    }

    private static async Task Scope()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term input = await Sample(context);
            Require((await Call(context, Variables, input)).Equals(Term.List(Term.I(8), Term.I(9), Term.A(Bound))));
            Require((await Call(context, FreeVariables, input)).Equals(Term.List(Term.I(8), Term.I(9))));
            Require((await Call(context, NextFreeVariableName, input)).Equals(Term.I(10)));

            Term name = await Syntax(context, C.CVar, Term.I(30));
            Term record = await Syntax(
                context,
                C.CRecord,
                name,
                Nil.Value
            );
            Require((await Call(context, Size, record)).Equals(Term.I(1)));
            Require((await Call(context, Variables, record)) is Nil);
            Require((await Call(context, NextFreeVariableName, record)).Equals(Term.I(0)));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Binding()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term input = await Sample(context);
            var result = (TupleTerm)await Call(
                context,
                Label,
                input,
                Term.I(10)
            );
            Term labelled = result.Items[0];
            Require(result.Items[1].Equals(Term.I(15)));
            Require((await Call(context, GetLabel, labelled)).Equals(Term.I(14)));
            Term declaration = ((Cons)await Syntax(context, C.LetVars, labelled)).Head;
            Term body = await Syntax(context, C.LetBody, labelled);
            Term use = ((Cons)await Syntax(context, C.ValuesEs, body)).Head;
            Require(declaration.Equals(use));
            Require((await Call(context, GetLabel, use)).Equals(Term.I(11)));
            Require((await Syntax(context, C.GetAnn, input)) is Nil);

            var repeated = (TupleTerm)await Call(
                context,
                Label,
                labelled,
                Term.I(10)
            );
            Require(repeated.Equals(result));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task TailFailure()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term leaf = await Syntax(context, C.CVar, Term.I(1));
            var callback = new FunctionTerm(1, (_, _) => throw new ErlangException(Term.A(Marker), ErlangExceptionClasses.Throw));
            try
            {
                await Call(
                    context,
                    Map,
                    callback,
                    leaf
                );
                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.Reason.Equals(Term.A(Marker)) && error.ExceptionClass == ErlangExceptionClasses.Throw);
                Require(!Cons.Items(error.StackTraceTerm).OfType<TupleTerm>().Any(item => item.Items[0].Equals(Term.A(Module))));
            }
            try
            {
                await Call(
                    context,
                    Mapfold,
                    Term.A(Bad),
                    callback,
                    Term.I(0),
                    leaf
                );
                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.Reason.Equals(Term.Tuple(Term.A(ErlangErrorReasons.BadFunction), Term.A(Bad))));
                var frames = Cons.Items(error.StackTraceTerm).Take(2).Cast<TupleTerm>().ToArray();
                Require(frames.Length == 2 && frames[0].Equals(frames[1]));
                Require(frames[0].Items[1].Equals(Term.A(Mapfold)));
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task SharedInputs()
    {
        await using var runtime = await Create();
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        Term source = await owner.InvokeAsync(async context => await Sample(context));
        var results = await Task.WhenAll(Enumerable.Range(1, Workers).Select(async i =>
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);

            return await actor.InvokeAsync(async context =>
            {
                var pair = (TupleTerm)await Call(
                    context,
                    Label,
                    source,
                    Term.I(i)
                );

                return await Call(context, GetLabel, pair.Items[0]);
            });
        }));
        Require(results.SequenceEqual(Enumerable.Range(1, Workers).Select(i => Term.I(i + 4))));
        runtime.AssertManagedOnly();
    }
}
