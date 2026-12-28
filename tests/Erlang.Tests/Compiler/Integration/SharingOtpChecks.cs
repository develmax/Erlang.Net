using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.SharingOtpTestNames;
using static Erlang.Term;

namespace Erlang.Tests;

internal static class SharingOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Owners, VerifyOwners);
        test(Snapshot, () => Run(VerifySnapshots));
        test(Aliasing, () => Run(VerifyAlias));
        test(Extraction, () => Run(VerifyExtraction));
        test(Merging, () => Run(VerifyMerge));
        test(Arguments, () => Run(VerifyArguments));
        test(NonMap, () => Run(VerifyGuard));
        test(Calls, () => Run(VerifyCalls));
        test(Liveness, () => Run(VerifyPruning));
        test(Depth, () => Run(VerifyDepth));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create()
    {
        var generated = new[] { M.Name_beam_ssa_ss, M.Name_graph };
        var selected = generated.Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        var names = selected.SelectMany(option => option.Dependencies).ToHashSet(StringComparer.Ordinal);
        names.ExceptWith(generated);
        foreach (string name in names.Order(StringComparer.Ordinal))
            selected.Add(RuntimeModuleSelection.Managed(name));

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(selected),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
    }

    private static async Task Run(Func<ProcessContext, Task> test)
    {
        await using var runtime = await Create();
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            await test(context);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static ValueTask<Term> Call(ProcessContext context, string operation, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            M.Name_beam_ssa_ss,
            operation,
            arguments
        );

    private static Term Var(int index) => Tuple(A(Variable), I(index));

    private static MapTerm Singleton(int index) => new([new(Var(index), Nil.Value)]);

    private static Term State(Term pair, int count)
    {
        if (pair is not TupleTerm { Items: [var state, var next] } || !next.Equals(I(count)))
            throw new InvalidOperationException(Failure);

        return state;
    }

    private static async Task<Term> Base(ProcessContext context)
        => State(
            await Call(
                context,
                New,
                List(Var(1), Var(2)),
                List(A(Unique), A(Unique)),
                I(Counter)
            ),
            Counter
        );

    private static async Task<Term> Status(ProcessContext context, Term state, int variable)
        => await Call(
            context,
            GetStatus,
            Var(variable),
            state
        );

    private static async Task VerifyOwners()
    {
        await using var runtime = await Create();
        var rows = runtime.LibrarySelection.Modules;
        Require(rows.Count == Selected && rows.All(row => row.Backend == RuntimeModuleBackend.Managed));
        Require(rows.Single(row => row.Module == M.Name_beam_ssa_ss).Exports.Count == Public);
        Require(rows.Single(row => row.Module == M.Name_graph).Exports.Count == GraphEntries);
        Require(M.Required(M.Name_beam_ssa_ss).Count() == Dependencies);
        Require(!runtime.Modules.IsModuleLoaded(M.Name_beam_types));
        runtime.AssertManagedOnly();
    }

    private static async Task VerifySnapshots(ProcessContext context)
    {
        var empty = await Call(context, New);
        var original = await Call(
            context,
            Add,
            Var(1),
            A(Unknown),
            empty
        );
        var updated = await Call(
            context,
            SetStatus,
            Var(1),
            A(Unique),
            original
        );
        Require((await Call(context, Size, empty)).Equals(I(0)));
        Require((await Call(context, Variables, updated)).Equals(List(Var(1))));
        Require((await Status(context, original, 1)).Equals(A(Unknown)));
        Require((await Status(context, updated, 1)).Equals(A(Unique)));
    }

    private static async Task VerifyAlias(ProcessContext context)
    {
        var initial = await Base(context);
        var first = await Call(
            context,
            Derive,
            Var(3),
            Var(1),
            initial
        );
        var again = await Call(
            context,
            Derive,
            Var(4),
            Var(1),
            first
        );
        Require((await Status(context, first, 1)).Equals(A(Unique)));
        foreach (int index in new[] { 1, 3, 4 })
            Require((await Status(context, again, index)).Equals(A(Aliased)));
    }

    private static async Task VerifyExtraction(ProcessContext context)
    {
        var aggregate = await Call(
            context,
            Embed,
            Var(2),
            List(Tuple(I(0), Var(1))),
            await Base(context)
        );
        var first = await Call(
            context,
            Extract,
            Var(3),
            Var(2),
            I(0),
            aggregate
        );
        var again = await Call(
            context,
            Extract,
            Var(4),
            Var(2),
            I(0),
            first
        );
        Require((await Status(context, first, 3)).Equals(A(Unique)));
        Require((await Status(context, again, 3)).Equals(A(Aliased)));
        Require((await Status(context, again, 4)).Equals(A(Aliased)));
    }

    private static async Task VerifyMerge(ProcessContext context)
    {
        var initial = await Base(context);
        var other = await Call(
            context,
            SetStatus,
            Var(1),
            A(Aliased),
            initial
        );
        foreach (string operation in new[] { Merge, Forward })
        {
            var joined = await Call(
                context,
                operation,
                initial,
                other
            );
            Require(joined.Equals(other));
            Require((await Status(context, initial, 1)).Equals(A(Unique)));
        }
    }

    private static async Task VerifyArguments(ProcessContext context)
    {
        var values = List(A(Unique), A(Aliased));
        Require((await Call(context, Initialize, values)).Equals(values));
        var left = Tuple(A(Unique), new MapTerm([new(I(0), A(Unique))]));
        var right = Tuple(A(Unique), new MapTerm([new(I(0), A(Aliased))]));
        Require((await Call(context, Meet, List(left, right))).Equals(right));
        Require((await Call(context, Meet, values)).Equals(A(Aliased)));
    }

    private static async Task VerifyGuard(ProcessContext context)
    {
        var initial = await Base(context);
        var derived = await Call(
            context,
            Derive,
            Var(3),
            Var(1),
            initial
        );

        async Task<Term> Read(int index, Term status)
            => await Call(
                context,
                MergeArgs,
                List(Var(index)),
                List(status),
                derived
            );

        var empty = Tuple(A(Unique), new MapTerm([]));
        var populated = Tuple(A(Unique), new MapTerm([new(I(1), A(Aliased))]));
        Require((await Read(2, empty)).Equals(List(A(Unique))));
        Require((await Read(2, populated)).Equals(List(populated)));
        Require((await Read(3, A(Unknown))).Equals(List(A(Unique))));
        try
        {
            await Read(2, Tuple(A(Unique), A(Broken)));
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error);
            Require(error.Reason.Equals(A(ErlangErrorReasons.FunctionClause)));
        }
    }

    private static async Task VerifyCalls(ProcessContext context)
    {
        var status = Tuple(A(Unique), new MapTerm([new(I(0), A(Aliased))]));
        var call = await Call(
            context,
            SetCall,
            Var(2),
            status,
            await Base(context),
            I(Counter)
        );
        var state = State(call, Counter + 1);
        Require((await Status(context, state, Counter)).Equals(A(Aliased)));
        var merged = await Call(
            context,
            Phi,
            Var(3),
            List(Var(1), Var(Counter)),
            state,
            I(Counter + 1)
        );
        Require((await Status(context, State(merged, Counter + 1), 3)).Equals(A(Aliased)));
    }

    private static async Task VerifyPruning(ProcessContext context)
    {
        var start = await Base(context);
        var pruned = await Call(
            context,
            Prune,
            Singleton(1),
            Singleton(2),
            start
        );
        var rebuilt = await Call(
            context,
            PruneByAdd,
            Singleton(1),
            start
        );
        Require(pruned.Equals(rebuilt));
        Require((await Call(context, Variables, rebuilt)).Equals(List(Var(1))));
        Require((await Call(context, Size, start)).Equals(I(2)));
    }

    private static async Task VerifyDepth(ProcessContext context)
    {
        var current = await Base(context);
        for (int index = 3; index <= DeepChain; index++)
            current = await Call(
                context,
                Derive,
                Var(index),
                Var(index - 1),
                current
            );
        try
        {
            await Call(
                context,
                PruneByAdd,
                Singleton(DeepChain),
                current
            );
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Throw);
            Require(error.Reason.Equals(A(TooDeep)));
        }
    }
}
