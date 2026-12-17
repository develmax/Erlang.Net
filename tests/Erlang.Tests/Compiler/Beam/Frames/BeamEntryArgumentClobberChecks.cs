using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamEntryArgumentClobberChecks
{
    internal const string TestName = "compiler/beam/sinks-an-independent-argument-clobber-past-a-reload";
    private const string GuardedTail = "A guarded tail call must keep its live incoming argument and the required return-address frame.";
    private const string RecursiveFrame = "Preserve slot reuse when the saved argument remains live across checked entry exits.";

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_entry_argument_clobber).
            -export([probe/0, independent/3, depend/3, retained/3, guard/2]).

            independent(A,B,C) -> call(B,A,{other,C}).
            depend(A,B,C) -> V = mark(B), call(B,A,{V,C}).
            retained(A,B,C) -> V = call(B,A,{A,C}), {V,A,B,C}.
            guard(Pid,Node) when Node =:= node() -> mark(Pid);
            guard(_,_) -> ignored.
            mark(V) -> put(last,V), V.
            call(A,B,C) -> {A,B,C}.

            probe() ->
                {b,a,{other,c}} = independent(a,b,c),
                {b,a,{b,c}} = depend(a,b,c), b = get(last),
                {{b,a,{a,c}},a,b,c} = retained(a,b,c),
                ignored = guard(any,{node}), b = get(last),
                Pid = self(), Pid = guard(Pid,node()), Pid = erase(last),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_entry_argument_clobber",
            source,
            "11ec726a357ee82e4c0e75940fa8b2226b7f209866a74d7fb7f755754c78133e"
        );
    }

    private static Task CheckExistingCases()
    {
        VerifyGuardedTailRetainsEntryArgument();

        return Task.CompletedTask;
    }

    private static void VerifyGuardedTailRetainsEntryArgument()
    {
        const string source = """
            -module(guarded_tail_entry_argument).
            -export([apply_link/2]).
            apply_link(Pid, Node) when Node =:= node() -> link(Pid);
            apply_link(_, _) -> ok.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guarded_tail_entry_argument.erl"));
        var decoded = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        var body = decoded.SkipWhile(instruction => Opcode(instruction) != FunctionInfo)
            .Skip(1).TakeWhile(instruction => Opcode(instruction) != FunctionInfo).ToArray();
        int allocate = Array.FindIndex(body, instruction => Opcode(instruction) == Allocate);
        int terminal = Array.FindIndex(body, instruction => Opcode(instruction) == TailExternalCallWithFrame);
        if (allocate < 0 || terminal <= allocate || Number(body[allocate], 0) != 0
            || Number(body[allocate], 1) != 1 || Number(body[terminal], 2) != 0
            || body[(allocate + 1)..terminal].Any(instruction => Opcode(instruction) == Move))
        {
            throw new InvalidOperationException(GuardedTail);
        }

        const string recursiveSource = """
            -module(retained_entry_reload_branch).
            -export([extend/3]).
            extend(Entries, _, none) -> Entries;
            extend([{SameArgs, SameType} | _] = Entries, SameArgs, SameType) -> Entries;
            extend([Entry | Entries], Args, Type) -> [Entry | extend(Entries, Args, Type)];
            extend([], Args, Type) -> [{Args, Type}].
            """;
        object recursiveCode = Code(CodeGeneration.CompileBeamModule(recursiveSource, "retained_entry_reload_branch.erl"));
        var frames = ((IEnumerable)Property(recursiveCode, "Instructions")).Cast<object>()
            .Where(instruction => Opcode(instruction) == Allocate).ToArray();
        if (frames.Length != 1 || Number(frames[0], 0) > 4)
        {
            throw new InvalidOperationException(RecursiveFrame);
        }

        static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

        static BigInteger Number(object instruction, int index)
        {
            var operands = (IEnumerable)Property(instruction, "Operands");

            return (BigInteger)Property(operands.Cast<object>().ElementAt(index), "Value");
        }
    }

}
