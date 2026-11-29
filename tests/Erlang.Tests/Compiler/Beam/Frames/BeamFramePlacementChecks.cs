using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamFramePlacementChecks
{
    internal const string TestName = "compiler/beam/places-frames-on-owned-virtual-control-flow";

    internal static async Task Run()
    {
        CheckDisjointDemands();
        CheckMixedOwners();
        CheckPhiPredecessors();
        CheckExceptionEdges();
        CheckReceiveLoopHeader();
        CheckSharedTupleFrames();
        await CheckNestedCallDecisionFrames();
    }

    private const string SharedTupleFixture = "beam_shared_checked_tuple_frames.erl";
    private const string WrongSharedTupleFrame = "Checked tuple dispatch must use a branch-local frame and the actual saved value count.";
    private const string SharedTupleSource = """
        -module(beam_shared_checked_tuple_frames).
        -export([join/1,saved/1,long_prefix/1]).
        join({[],Name}) -> list_to_atom(Name);
        join({Prefix,Name}) -> list_to_atom(Prefix ++ ":" ++ Name).
        saved({stop,Value}) -> Value;
        saved({Key,Value}) -> {atom_to_list(Key),Value}.
        long_prefix({[],Name}) -> list_to_atom(Name);
        long_prefix({Prefix,Name}) -> list_to_atom(Prefix ++ ":::::" ++ Name).
        """;

    private static void CheckSharedTupleFrames()
    {
        object code = Code(CodeGeneration.CompileBeamModule(SharedTupleSource, SharedTupleFixture));
        object[] functions = ((IEnumerable)Property(code, "Functions")).Cast<object>().ToArray();
        object[] instructions = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        Check("join", IsNil, 0);
        Check("saved", ExactEqualTest, 1);
        Check("long_prefix", IsNil, 1);

        void Check(string functionName, byte selector, int expectedWidth)
        {
            int function = Array.FindIndex(functions, value => (string)Property(value, "Name") == functionName);
            int first = (int)Property(functions[function], "FirstInstructionIndex");
            int next = function + 1 < functions.Length
                ? (int)Property(functions[function + 1], "FirstInstructionIndex")
                : instructions.Length;
            object[] body = instructions[first..next];
            int branch = Array.FindIndex(body, instruction => Opcode(instruction) == selector);
            int frame = Array.FindIndex(body, instruction => Opcode(instruction) is Allocate or AllocateHeap);
            if (branch < 2 || frame <= branch
                || Opcode(body[branch - 2]) != GetTupleElement || Opcode(body[branch - 1]) != GetTupleElement
                || ((IEnumerable)Property(body[frame], "Operands")).Cast<object>().First() is not { } width
                || (BigInteger)Property(width, "Value") != expectedWidth)
            {
                throw new InvalidOperationException(WrongSharedTupleFrame);
            }
        }

        static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");
    }

    private const string NestedCallFixture = "beam_nested_call_decision_frames.erl";
    private const string WrongNestedCallFrame = "The checked call decision must retain its tuple once and sink the field past the selected call.";
    private const string NestedCallSource = """
        -module(beam_nested_call_decision_frames).
        -export([flow/2]).
        flow(Key, Mode) ->
            case probe(Key) of
                {ok, _, Value} ->
                    case Mode of
                        slow -> finish(Value, atom_to_list(Key));
                        _ -> {quick, Value}
                    end;
                _ -> missed
            end.
        probe(missing) -> error;
        probe(Key) -> {ok, ignored, Key}.
        finish(Value, Converted) -> {Value, Converted}.
        """;

    private static async Task CheckNestedCallDecisionFrames()
    {
        byte[] beam = CodeGeneration.CompileBeamModule(NestedCallSource, NestedCallFixture);
        object code = Code(beam);
        object[] functions = ((IEnumerable)Property(code, "Functions")).Cast<object>().ToArray();
        object[] instructions = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        int first = (int)Property(functions[0], "FirstInstructionIndex");
        int next = (int)Property(functions[1], "FirstInstructionIndex");
        object[] body = instructions[first..next];
        byte[] ops = body.Select(instruction => (byte)Property(Property(instruction, "Definition"), "Opcode")).ToArray();
        int frame = Array.IndexOf(ops, Allocate);
        int call = Array.IndexOf(ops, ExternalCall);
        int field = Array.IndexOf(ops, GetTupleElement);
        int quick = Array.LastIndexOf(ops, GetTupleElement);
        BigInteger quickRegister = quick < 0 ? -1 : (BigInteger)Property(
            ((IEnumerable)Property(body[quick], "Operands")).Cast<object>().Last(),
            "Value"
        );
        if (frame < 0 || call < 0 || field <= call || quick <= field || quickRegister != 1
            || Array.IndexOf(ops, IsTaggedTuple) <= frame || Array.IndexOf(ops, ExactEqualTest) <= frame
            || ((IEnumerable)Property(body[frame], "Operands")).Cast<object>().First() is not { } width
            || (BigInteger)Property(width, "Value") != 3)
        {
            throw new InvalidOperationException(WrongNestedCallFrame);
        }

        BeamModule image = BeamModule.Prepare(beam);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term ok = Term.A("ok");
            Term slow = Term.A("slow");
            Term number = Term.I(17);
            if (!Term.Tuple(ok, Term.String("ok")).Equals(await image.Invoke(
                context,
                "flow",
                ok,
                slow
            ))
                || !Term.Tuple(Term.A("quick"), number).Equals(await image.Invoke(
                    context,
                    "flow",
                    number,
                    Term.A("fast")
                ))
                || !Term.A("missed").Equals(await image.Invoke(
                    context,
                    "flow",
                    Term.A("missing"),
                    slow
                )))
            {
                throw new InvalidOperationException(WrongNestedCallFrame);
            }

            return Nil.Value;
        });
    }

    private static void CheckDisjointDemands()
    {
        BeamFrameBlock[] graph =
        [
            Block(0, [20, 10, 90]),
            Block(10, [11], requiresFrame: true),
            Block(11),
            Block(20, [21], requiresFrame: true),
            Block(21),
            Block(90),
            Block(99, requiresFrame: true)
        ];
        BeamFramePlan plan = RequirePlan(graph, [20, 10]);
        Require(plan.Owners[0] is null && plan.Owners[10] == 10 && plan.Owners[11] == 10
            && plan.Owners[20] == 20 && plan.Owners[21] == 20 && plan.Owners[90] is null
            && !plan.Owners.ContainsKey(99));
    }

    private static void CheckMixedOwners()
    {
        BeamFrameBlock[] graph =
        [
            Block(0, [2, 1]),
            Block(1, [3], requiresFrame: true),
            Block(2, [3]),
            Block(3)
        ];
        BeamFramePlan plan = RequirePlan(graph, [0]);
        Require(plan.Owners.Values.All(owner => owner == 0));

        // The condition dominates the join and provides a nearer legal
        // allocation than function entry. Its sibling needs no frame.
        BeamFrameBlock[] nested =
        [
            Block(0, [100, 8]),
            Block(8, [2, 1]),
            Block(1, [3], requiresFrame: true),
            Block(2, [3]),
            Block(3),
            Block(100)
        ];
        BeamFramePlan nestedPlan = RequirePlan(nested, [8]);
        Require(nestedPlan.Owners[100] is null && nestedPlan.Owners[3] == 8);
    }

    private static void CheckPhiPredecessors()
    {
        BeamFrameBlock[] graph =
        [
            Block(0, [2, 1]),
            Block(1, [3]),
            Block(2, [3]),
            Block(3, [4], requiresFrame: true),
            Block(4)
        ];
        BeamFramePlan independentJoin = RequirePlan(graph, [3]);
        Require(independentJoin.Owners[1] is null && independentJoin.Owners[2] is null
            && independentJoin.Owners[3] == 3);
        graph[3] = graph[3] with { PhiPredecessors = [1, 2] };
        BeamFramePlan phiJoin = RequirePlan(graph, [0]);
        Require(phiJoin.Owners[1] == 0 && phiJoin.Owners[2] == 0 && phiJoin.Owners[3] == 0);
        graph[3] = graph[3] with { PhiPredecessors = [0, 2] };
        Require(BeamFramePlacement.Place(0, graph) is null);
    }

    private static void CheckExceptionEdges()
    {
        BeamFrameBlock[] graph =
        [
            Block(0, [2, 1]),
            Block(1, [4, 3], requiresFrame: true),
            Block(2, [4]),
            Block(3),
            Block(4)
        ];
        BeamFramePlan shared = RequirePlan(graph, [1], sharedException: 4);
        Require(shared.Owners[1] == 1 && shared.Owners[3] == 1 && shared.Owners[2] is null
            && !shared.Owners.ContainsKey(4));

        BeamFramePlan ordinary = RequirePlan(graph, [0]);
        Require(ordinary.Owners[4] == 0);
        graph[4] = graph[4] with { RequiresFrame = true };
        Require(BeamFramePlacement.Place(0, graph, sharedException: 4) is null);

        // Lowering classified both try-tag installation and handler entry
        // as demands. The handler remains an ordinary dominated block.
        graph[2] = Block(2);
        BeamFramePlan protectedRegion = RequirePlan(graph, [1]);
        Require(protectedRegion.Owners[4] == 1 && protectedRegion.Owners[2] is null);
    }

    private static void CheckReceiveLoopHeader()
    {
        BeamFrameBlock[] graph =
        [
            Block(0, [10]),
            Block(10, [20, 30], requiresFrame: true) with { IsReceiveLoopHeader = true },
            Block(20, [10]),
            Block(30)
        ];
        BeamFramePlan plan = RequirePlan(graph, [0]);
        Require(plan.Owners[10] == 0 && plan.Owners[20] == 0 && plan.Owners[30] == 0);
    }

    private static BeamFrameBlock Block(int label, int[]? successors = null, bool requiresFrame = false) => new(
        label,
        successors ?? [],
        [],
        requiresFrame
    );

    private static BeamFramePlan RequirePlan(
        IReadOnlyList<BeamFrameBlock> graph,
        int[] origins,
        int? sharedException = null
    )
    {
        BeamFramePlan? plan = BeamFramePlacement.Place(0, graph, sharedException);
        if (plan is null || !plan.Origins.SequenceEqual(origins))
        {
            throw new InvalidOperationException("The frame origins disagree with pinned control-flow placement.");
        }

        return plan;
    }

    private static void Require(bool valid)
    {
        if (!valid)
        {
            throw new InvalidOperationException("The active frame does not agree with the virtual control-flow edge.");
        }
    }
}
