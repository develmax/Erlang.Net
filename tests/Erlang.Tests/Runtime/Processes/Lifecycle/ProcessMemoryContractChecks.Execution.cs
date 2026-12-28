using static Erlang.Term;
using static Erlang.Tests.ProcessMemoryContractNames;

namespace Erlang.Tests;

internal static partial class ProcessMemoryContractChecks
{
    internal static Task GarbageMajor() => CompareWorker(
        GcWorker,
        37,
        Run,
        MajorMode
    );

    internal static Task GarbageMinor() => CompareWorker(
        GcWorker,
        37,
        Run,
        MinorMode
    );

    internal static Task GarbageSelf() => CompareWorker(
        GcWorker,
        37,
        Run,
        SelfMode
    );

    internal static Task EntryRoots() => CompareWorker(EntryWorker, 51, Run);

    internal static Task TraceShort() => CompareWorker(
        ExceptionWorker,
        203,
        Run,
        steps: [1, 3, 6]
    );

    internal static Task TraceBoundary() => CompareWorker(
        ExceptionWorker,
        126,
        Run,
        steps: [8, 9]
    );

    internal static Task TraceRepeated() => CompareWorker(
        ExceptionWorker,
        126,
        Run,
        steps: [15, 17]
    );

    internal static Task TraceOverflow() => CompareWorker(
        ExceptionWorker,
        63,
        Run,
        steps: [25]
    );

    internal static Task TraceValues() => CompareWorker(
        PayloadWorker,
        102,
        Run,
        steps: [0]
    );

    internal static Task TraceNested() => CompareWorker(
        PayloadWorker,
        102,
        Run,
        steps: [3]
    );

    internal static Task TraceDeep() => CompareWorker(
        PayloadWorker,
        102,
        Run,
        steps: [10]
    );

    internal static Task SpawnArgs() => CompareWorker(SpawnWorker, 13, Run);

    internal static Task InstructionCosts() => CompareWorker(InstructionWorker, 78, Run);

    internal static Task SliceCosts() => CompareWorker(SliceWorker, 136, Run);

    internal static Task ReceiveCosts() => CompareWorker(ReceiveWorker, 94, Run);

    internal static Task SpawnCosts() => CompareWorker(ReceiveWorker, 94, Sample);

    internal static Task CallbackRoots() => CompareWorker(CallbackRootsWorker, 16, Run);

    internal static Task GuestStack() => CompareWorker(StackWorker, 7, Contract);

    private static async Task CompareWorker(
        string name,
        int count,
        string function,
        string? mode = null,
        int[]? steps = null
    )
    {
        await using var vm = new ProcessRuntime(2);
        Load(
            vm,
            name,
            ProcessMemoryContractNames.Runtime,
            name == CallbackRootsWorker ? AtomicsHostNames.Lists : name
        );
        Term fixture = vm.ImportExternalTerm(Read(name + Values)).Term;
        var rows = Cons.Items(fixture).Cast<TupleTerm>().ToDictionary(row => row.Items[0], row => row.Items[1]);
        int total = name switch
        {
            ExceptionWorker => ExceptionRows,
            PayloadWorker => PayloadRows,
            _ => mode is null ? count : CollectionRows
        };
        Require(rows.Count == total);
        int checkedRows = 0;
        foreach (var (key, value) in rows)
        {
            if (steps is not null)
            {
                var parameters = (TupleTerm)key;
                int step = (int)((Integer)parameters.Items[1]).Value;
                if (!steps.Contains(step)) continue;
            }
            if (mode is not null && !(key is TupleTerm pair && pair.Items[0].Equals(A(mode)))) continue;

            await using var actor = new RuntimeNodeFoundationHostActor(vm);
            Term expected = value;
            var actual = await actor.InvokeAsync(async context =>
            {
                var result = await vm.Modules.Call(
                    context,
                    name,
                    function,
                    key
                );
                if (name == SpawnWorker && key.Equals(A(Tags)))
                {
                    // The initial linear hash table uses three low ordinal
                    // bits. Both layouts are fixed, independent OTP rows.
                    // The paired runner also records the raw atom difference.
                    int first = AtomNameRegistry.IndexOf(KeyAtom);
                    int second = AtomNameRegistry.IndexOf(LabelAtom);
                    Require(first >= 0 && second >= 0 && first != second);
                    bool collision = first % InitialBuckets == second % InitialBuckets;
                    expected = rows[A(collision ? SameBucket : DifferentBuckets)];
                }

                return result;
            });
            Require(actual.Equals(expected));
            checkedRows++;
        }
        Require(checkedRows == count);
    }
}
