using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.AssemblerOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class AssemblerOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Owners, VerifyOwners);
        test(Opcodes, () => Run(VerifyOpcodes));
        test(AtomBytes, () => Run(VerifyAtoms));
        test(Labels, () => Run(VerifyLabels));
        test(Imports, () => Run(VerifyImports));
        test(Strings, () => Run(VerifyStrings));
        test(Lambdas, () => Run(VerifyLambdas));
        test(SignedZero, () => Run(VerifySignedZero));
        test(LiteralMaps, () => Run(VerifyLiteralMaps));
        test(LiteralFailure, () => Run(VerifyLiteralFailure));
        test(Lines, () => Run(VerifyLines));
        test(Debug, () => Run(VerifyDebug));
        test(TypeEntries, () => Run(VerifyTypes));
        test(Malformed, () => Run(VerifyRejected));
        test(Snapshots, () => Run(VerifySnapshots));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create()
    {
        var generated = new[] { M.Name_beam_dict, M.Name_beam_types };
        var selected = generated.Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        var names = selected.SelectMany(option => option.Dependencies).ToHashSet(StringComparer.Ordinal);
        names.ExceptWith(generated);
        Require(names.Remove(SofsNames.Module));
        selected.Add(RuntimeModuleSelection.Managed(SofsNames.Module, [DigraphLibraryNames.Graph]));
        selected.Add(RuntimeModuleSelection.Managed(DigraphLibraryNames.Graph, DigraphLibraryNames.GraphDependencies));
        names.UnionWith(DigraphLibraryNames.GraphDependencies);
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
            M.Name_beam_dict,
            operation,
            arguments
        );

    private static async Task<Term> Insert(
        ProcessContext context,
        string operation,
        int expected,
        params Term[] arguments
    )
    {
        Term result = await Call(context, operation, arguments);
        if (result is not TupleTerm { Items: [var index, TupleTerm state] })
            throw new InvalidOperationException(Failure);
        Require(index.Equals(I(expected)));
        Require(state.Items.Count == TupleLength && state.Items[0].Equals(A(Dictionary)));

        return state;
    }

    private static async Task<Term[]> FailureTrace(ValueTask<Term> call, Term reason)
    {
        try
        {
            await call;
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(reason));
            Require(error.StackTraceTerm is Cons);

            return Cons.Items(error.StackTraceTerm).ToArray();
        }
    }

    private static async Task VerifyOwners()
    {
        await using var runtime = await Create();
        var rows = runtime.LibrarySelection.Modules;
        Require(rows.Count == AssemblyModules);
        Require(rows.All(row => row.Backend == RuntimeModuleBackend.Managed && row.ManagedAssemblies.Count > 0));
        Require(rows.Single(row => row.Module == M.Name_beam_dict).Exports.Count == Exports);
        Require(rows.Single(row => row.Module == M.Name_beam_types).Exports.Count == TypeOtpTestNames.PublicEntries);
        Require(M.Required(M.Name_beam_dict).Count() == DirectDependencies);
        Require(!runtime.Modules.IsModuleLoaded(M.Name_graph));
        runtime.AssertManagedOnly();
    }

    private static async Task VerifyOpcodes(ProcessContext context)
    {
        var start = await Call(context, New);
        var current = await Call(
            context,
            Opcode,
            I(FirstCode),
            start
        );
        var same = await Call(
            context,
            Opcode,
            I(FirstCode - 1),
            current
        );
        var changed = await Call(
            context,
            Opcode,
            I(SecondCode),
            same
        );
        Require(current.Equals(same));
        Require((await Call(context, HighestOpcode, start)).Equals(I(0)));
        Require((await Call(context, HighestOpcode, current)).Equals(I(FirstCode)));
        Require((await Call(context, HighestOpcode, changed)).Equals(I(SecondCode)));
    }

    private static async Task VerifyAtoms(ProcessContext context)
    {
        var start = await Call(context, New);
        var first = await Insert(
            context,
            InsertAtom,
            1,
            A(SingleByte),
            start
        );
        var next = await Insert(
            context,
            InsertAtom,
            2,
            A(Supplementary),
            first
        );
        var same = await Insert(
            context,
            InsertAtom,
            1,
            A(SingleByte),
            next
        );
        Require(next.Equals(same));
        var ascii = List(I(1), new BitString([0x61]));
        var emoji = List(I(4), new BitString([0xF0, 0x9F, 0x98, 0x8A]));
        Require((await Call(context, AtomTable, next)).Equals(Tuple(I(2), List(ascii, emoji))));
    }
}
