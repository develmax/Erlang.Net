using static Erlang.ArrayNames;
using static Erlang.Tests.ManagedArrayTestNames;

namespace Erlang.Tests;

internal static class ManagedArrayChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Shape, Structure);
        test(Callbacks, Traversal);
        test(Concurrent, Branches);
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

    private static async Task Structure()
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

            Term zero = Term.I(0);
            Term fixedFlag = Term.A(ErlangBooleanAtoms.False);
            Term defaults = Term.List(Term.I(17), Term.Tuple(Term.A(FixedOption), fixedFlag), Term.Tuple(Term.A(Default), zero));
            Term empty = await Call(New, defaults);
            Term leaf = new TupleTerm(Enumerable.Repeat<Term>(zero, Width));
            Require(empty.Equals(Term.Tuple(
                Term.A(Module),
                Term.I(17),
                zero,
                fixedFlag,
                zero,
                leaf,
                zero,
                Nil.Value,
                Term.I(IndexBits)
            )));
            Term changed = await Call(
                Set,
                Term.I(16),
                Term.I(9),
                empty
            );
            var tuple = (TupleTerm)changed;
            Require(tuple.Items[CacheIndexSlot].Equals(Term.I(16)));
            Require(((TupleTerm)tuple.Items[ElementsSlot]).Items[0].Equals(leaf));
            Require((await Call(Get, Term.I(16), empty)).Equals(zero));
            Require((await Call(Get, Term.I(16), changed)).Equals(Term.I(9)));
            Term subrange = await Call(
                Slice,
                Term.I(5),
                Term.I(10),
                changed
            );
            Term grown = await Call(Resize, Term.I(24), subrange);
            Require((await Call(SparseToList, grown)).Equals(Nil.Value));
            Term fixedArray = await Call(Fix, changed);
            Term appended = await Call(Append, Term.I(8), fixedArray);
            Require((await Call(IsFix, appended)).Equals(Term.A(ErlangBooleanAtoms.True)));
            Require((await Call(Get, Term.I(17), appended)).Equals(Term.I(8)));
            try
            {
                await Call(
                    Set,
                    Term.I(17),
                    Term.I(8),
                    fixedArray
                );

                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)));
                Require(error.StackTraceTerm is Cons { Head: TupleTerm frame } && frame.Items[0].Equals(Term.A(Module)));
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Traversal()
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

            Term one = Term.I(1);
            Term list = Term.List(
                one,
                new FloatTerm(1.0),
                Term.I(3),
                one,
                Term.I(5)
            );
            Term array = await Call(FromList, list, one);
            var seen = new List<Term>();
            var callback = new FunctionTerm(3, (_, args) =>
            {
                seen.Add(args[0]);

                return ValueTask.FromResult<Term>(Term.Tuple(args[0], new Cons(args[1], args[2])));
            });
            var result = (TupleTerm)await Call(
                SparseMapFoldRight,
                one,
                Term.I(4),
                callback,
                Nil.Value,
                array
            );
            Require(seen.SequenceEqual([Term.I(4), Term.I(2), one]));
            Require(result.Items[1].Equals(Term.List(new FloatTerm(1.0), Term.I(3), Term.I(5))));
            Require((await Call(ToList, result.Items[0])).Equals(Term.List(
                one,
                one,
                Term.I(2),
                one,
                Term.I(4)
            )));
            Require((await Call(ToList, array)).Equals(list));
            Term high = new Integer(System.Numerics.BigInteger.One << LargeIndexBits);
            var sparse = await Call(
                Set,
                high,
                Term.I(7),
                await Call(New)
            );
            Require((await Call(SparseToOrddict, sparse)).Equals(Term.List(Term.Tuple(high, Term.I(7)))));
            var fail = new FunctionTerm(3, (_, args) => throw new ErlangException(args[0], ErlangExceptionClasses.Throw));
            try
            {
                await Call(
                    SparseFoldRight,
                    fail,
                    Nil.Value,
                    sparse
                );

                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.ExceptionClass == ErlangExceptionClasses.Throw && error.Reason.Equals(high));
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Branches()
    {
        await using var runtime = await Create();
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        Term source = Cons.From(Enumerable.Range(1, 32).Select(i => Term.I(i)));
        Term original = await owner.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            Module,
            FromList,
            source
        ));
        var results = await Task.WhenAll(Enumerable.Range(1, Workers).Select(async key =>
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);

            return await actor.InvokeAsync(async context =>
            {
                var left = await runtime.Modules.Call(
                    context,
                    Module,
                    Prepend,
                    Term.I(-key),
                    original
                );
                var branch = await runtime.Modules.Call(
                    context,
                    Module,
                    Set,
                    Term.I(16),
                    Term.I(key),
                    left
                );
                var first = await runtime.Modules.Call(
                    context,
                    Module,
                    Get,
                    Term.I(0),
                    branch
                );
                var middle = await runtime.Modules.Call(
                    context,
                    Module,
                    Get,
                    Term.I(16),
                    branch
                );

                return Term.Tuple(first, middle);
            });
        }));
        Require(results.SequenceEqual(Enumerable.Range(1, Workers).Select(key => Term.Tuple(Term.I(-key), Term.I(key)))));
        Term unchanged = await owner.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            Module,
            ToList,
            original
        ));
        Require(unchanged.Equals(source));
        runtime.AssertManagedOnly();
    }
}
