using static Erlang.DictNames;
using static Erlang.Tests.ManagedDictTestNames;

namespace Erlang.Tests;

internal static class ManagedDictChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Structure, Operations);
        test(Errors, UpdateErrors);
        test(Concurrent, Counters);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create() => ProcessRuntime.CreateWithOptionsAsync(
        new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Module)]),
        new RuntimeLibraryStartupOptions { ManagedOnly = true },
        CancellationToken.None
    );

    private static async Task Operations()
    {
        await using var original = new ProcessRuntime();
        Require(!original.Modules.IsModuleLoaded(Module));
        await using var runtime = await Create();
        var selected = runtime.LibrarySelection.Modules.Single();
        Require(selected.Module == Module && selected.Backend == RuntimeModuleBackend.Managed
            && selected.ManagedAssemblies.Count > 0 && selected.Exports.Count == Exports);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async ValueTask<Term> Call(string name, params Term[] args)
                => await runtime.Modules.Call(
                    context,
                    Module,
                    name,
                    args
                );

            Term pairs = Cons.From(Enumerable.Range(1, 81).Select(i => Term.Tuple(Term.I(i), Term.I(-i))));
            var table = (TupleTerm)await Call(FromList, pairs);
            Require(table.Items[SlotsField].Equals(Term.I(17)) && table.Items[CapacityField].Equals(Term.I(32)));
            Term extended = await Call(
                Store,
                new FloatTerm(1),
                Term.I(11),
                table
            );
            Require((await Call(Size, extended)).Equals(Term.I(82)));
            Require((await Call(Fetch, Term.I(1), extended)).Equals(Term.I(-1)));
            Require((await Call(Take, new FloatTerm(1), extended)).Equals(Term.Tuple(Term.I(11), table)));
            Term other = await Call(
                Store,
                Term.I(1),
                Term.I(10),
                await Call(New)
            );
            var merge = new FunctionTerm(3, (_, args) => ValueTask.FromResult<Term>(new TupleTerm(args)));
            Term joined = await Call(
                Merge,
                merge,
                other,
                table
            );
            Require((await Call(Fetch, Term.I(1), joined)).Equals(Term.Tuple(Term.I(1), Term.I(10), Term.I(-1))));
            Term appended = await Call(
                Append,
                Term.I(1),
                Term.I(3),
                await Call(New)
            );
            Term improper = await Call(
                AppendList,
                Term.I(1),
                Term.I(4),
                appended
            );
            Require((await Call(Fetch, Term.I(1), improper)).Equals(new Cons(Term.I(3), Term.I(4))));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task UpdateErrors()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async ValueTask<Term> Call(string name, params Term[] args)
                => await runtime.Modules.Call(
                    context,
                    Module,
                    name,
                    args
                );

            Term key = Term.I(1);
            Term empty = await Call(New);
            Term filled = await Call(
                Store,
                key,
                Nil.Value,
                empty
            );
            int count = 0;
            var callback = new FunctionTerm(1, (_, _) =>
            {
                count++;

                throw new ErlangException(Term.A(ErlangErrorReasons.BadArgument), ErlangExceptionClasses.Throw);
            });
            Require((await Call(
                Update,
                key,
                callback,
                Nil.Value,
                empty
            )).Equals(filled));
            Require(count == 0);
            foreach (bool initial in new[] { false, true })
            {
                try
                {
                    if (initial)
                        await Call(
                            Update,
                            key,
                            callback,
                            Nil.Value,
                            filled
                        );
                    else
                        await Call(
                            Update,
                            key,
                            callback,
                            filled
                        );

                    throw new InvalidOperationException(Failure);
                }
                catch (ErlangException error)
                {
                    Require(error.ExceptionClass == (initial ? ErlangExceptionClasses.Throw : ErlangExceptionClasses.Error));
                    Require(error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)));
                    Require(error.StackTraceTerm is Cons { Head: TupleTerm frame } && frame.Items[0].Equals(Term.A(Module)));
                }
            }
            Require(count == 2);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Counters()
    {
        await using var runtime = await Create();
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        Term key = Term.I(0);
        Term original = await owner.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            Module,
            Store,
            key,
            Term.I(10),
            await runtime.Modules.Call(context, Module, New)
        ));
        Term[] results = await Task.WhenAll(Enumerable.Range(1, Workers).Select(async delta =>
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);

            return await actor.InvokeAsync(async context =>
            {
                var updated = await runtime.Modules.Call(
                    context,
                    Module,
                    UpdateCounter,
                    key,
                    Term.I(delta),
                    original
                );

                return await runtime.Modules.Call(
                    context,
                    Module,
                    Fetch,
                    key,
                    updated
                );
            });
        }));
        Require(results.SequenceEqual(Enumerable.Range(1, Workers).Select(delta => Term.I(10 + delta))));
        var unchanged = await owner.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            Module,
            Fetch,
            key,
            original
        ));
        Require(unchanged.Equals(Term.I(10)));
        runtime.AssertManagedOnly();
    }
}
