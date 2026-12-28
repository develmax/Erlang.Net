using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.SsaOtpTestNames;
using static Erlang.Term;

namespace Erlang.Tests;

internal static class SsaOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Owners, VerifyOwners);
        test(LiteralCall, () => Run(VerifyLiterals));
        test(Rejected, () => Run(VerifyRejected));
        test(FailureValue, () => Run(VerifyFailure));
        test(Edges, () => Run(VerifyEdges));
        test(Dominance, () => Run(VerifyDominance));
        test(Rename, () => Run(VerifyRename));
        test(Annotations, () => Run(VerifyAnnotations));
        test(Hidden, () => Run(VerifyMissing));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create()
    {
        var generated = new[] { M.Name_beam_ssa, M.Name_erl_bifs };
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
            M.Name_beam_ssa,
            operation,
            arguments
        );

    private static Term Var(int index) => Tuple(A(Variable), I(index));

    private static MapTerm Empty() => new([]);

    private static Term Literal(Term value) => Tuple(A(LiteralTag), value);

    private static Term Instruction(string function, params Term[] items)
        => Tuple(
            A(Set),
            Empty(),
            Var(1),
            Tuple(A(Bif), A(function)),
            List(items)
        );

    private static Term Block(Term last, params Term[] instructions)
        => Tuple(
            A(BlockTag),
            Empty(),
            List(instructions),
            last
        );

    private static Term Ret(Term operand) => Tuple(A(Return), Empty(), operand);

    private static async Task VerifyOwners()
    {
        await using var runtime = await Create();
        var rows = runtime.LibrarySelection.Modules;
        Require(rows.Count == Selected && rows.All(row => row.Backend == RuntimeModuleBackend.Managed));
        Require(rows.Single(row => row.Module == M.Name_beam_ssa).Exports.Count == Public);
        Require(M.Required(M.Name_beam_ssa).Count() == Dependencies);
        Require(!runtime.Modules.IsModuleLoaded(M.Name_beam_ssa_ss));
        Require(!runtime.Modules.IsModuleLoaded(M.Name_graph));
        runtime.AssertManagedOnly();
    }

    private static async Task VerifyLiterals(ProcessContext context)
    {
        var unary = Instruction(Absolute, Literal(I(-7)));
        var binary = Instruction(Add, Literal(I(5)), Literal(I(2)));
        var ternary = Instruction(
            SetElement,
            Literal(I(2)),
            Literal(Tuple(I(1), I(3))),
            Literal(I(7))
        );
        Require((await Call(context, Evaluate, unary)).Equals(Literal(I(7))));
        Require((await Call(context, Evaluate, binary)).Equals(Literal(I(7))));
        Require((await Call(context, Evaluate, ternary)).Equals(Literal(Tuple(I(1), I(7)))));
        await VerifyIdentityCalls(context);
    }

    // These values have VM-local identity. Exercise valid arguments in
    // the target process and keep these identities out of the oracle inputs.
    private static async Task VerifyIdentityCalls(ProcessContext context)
    {
        var print = Instruction(ProcessIdentifierTextNames.PidToList, Literal(context.Self));
        if (await Call(context, Evaluate, print) is not TupleTerm { Items: [Atom { Name: LiteralTag }, Cons chars] })
            throw new InvalidOperationException(Failure);
        var parse = Instruction(ProcessIdentifierTextNames.ListToPid, Literal(chars));
        Require((await Call(context, Evaluate, parse)).Equals(Literal(context.Self)));

        var module = A(ErlangModuleNames.Module);
        var operation = A(Absolute);
        var create = Instruction(
            ErlangFunctionBifNames.Make,
            Literal(module),
            Literal(operation),
            Literal(I(1))
        );
        var value = await Call(context, Evaluate, create);
        Require(value is TupleTerm { Items: [Atom { Name: LiteralTag }, FunctionTerm { Arity: 1 } function] }
            && context.Runtime.Functions.IsExternalEntry(function)
            && function.ExternalIdentity == new ExternalFunctionIdentity(module, operation, 1));
    }

    private static async Task VerifyRejected(ProcessContext context)
    {
        var impure = Instruction(Put, Literal(A(Offset)), Literal(I(1)));
        var unknown = Instruction(Missing, Literal(I(7)));
        var variable = Instruction(Add, Var(2), Literal(I(1)));
        foreach (var instruction in new[] { impure, unknown, variable })
            Require((await Call(context, Evaluate, instruction)).Equals(A(Any)));
    }

    private static async Task VerifyFailure(ProcessContext context)
    {
        var failure = Instruction(Divide, Literal(I(1)), Literal(I(0)));
        Require((await Call(context, Evaluate, failure)).Equals(A(Failed)));
    }

    private static async Task VerifyEdges(ProcessContext context)
    {
        var fork = Block(Tuple(
            A(Branch),
            Empty(),
            Var(1),
            I(2),
            I(3)
        ));
        var stop = Block(Ret(Var(1)));
        var graph = new MapTerm([new(I(0), fork), new(I(2), stop), new(I(3), stop)]);
        var parents = new MapTerm([new(I(0), Nil.Value), new(I(2), List(I(0))), new(I(3), List(I(0)))]);
        Require((await Call(context, Successors, fork)).Equals(List(I(3), I(2))));
        Require((await Call(context, Predecessors, graph)).Equals(parents));
    }

    private static async Task VerifyDominance(ProcessContext context)
    {
        var parents = new MapTerm([new(I(0), Nil.Value), new(I(2), List(I(0), I(2)))]);
        var dom = new MapTerm([new(I(0), List(I(0))), new(I(2), List(I(2), I(0)))]);
        var order = new MapTerm([new(I(0), I(0)), new(I(2), I(1))]);
        var result = await Call(
            context,
            Dominators,
            List(I(0), I(2)),
            parents
        );
        Require(result.Equals(Tuple(dom, order)));
    }

    private static async Task VerifyRename(ProcessContext context)
    {
        var before = Block(Ret(Var(2)), Instruction(Absolute, Var(2)));
        var after = Block(Ret(Var(3)), Instruction(Absolute, Var(3)));
        var labels = List(I(0));
        var substitutions = new MapTerm([new(Var(2), Var(3))]);
        var blocks = new MapTerm([new(I(0), before)]);
        var result = await Call(
            context,
            RenameVariables,
            substitutions,
            labels,
            blocks
        );
        Require(result.Equals(new MapTerm([new(I(0), after)])));
        Require(blocks.Get(I(0)).Equals(before));
    }

    private static async Task VerifyAnnotations(ProcessContext context)
    {
        var original = Ret(Var(2));
        var updated = await Call(
            context,
            AddAnnotation,
            A(Offset),
            I(7),
            original
        );
        Require((await Call(
            context,
            Annotation,
            A(Offset),
            updated
        )).Equals(I(7)));
        Require((await Call(
            context,
            Annotation,
            A(Offset),
            original,
            I(1)
        )).Equals(I(1)));
    }

    private static async Task VerifyMissing(ProcessContext context)
    {
        try
        {
            await Call(
                context,
                Successors,
                I(1),
                Empty()
            );
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error);
            Require(error.Reason.Equals(Tuple(A(ErlangErrorReasons.BadKey), I(1))));
        }
    }
}
