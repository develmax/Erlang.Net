using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCheckedNestedTupleRetryChecks
{
    internal const string TestName = "compiler/beam/shares-checked-prefix-before-nested-tuple-retry";
    private const string WrongLayout = "Only the nested pair checks should enter the retry after its common prefix is shared.";

    private const string WrongHeap = "Combine construction needs within a block and keep call and branch boundaries.";

    private const string WrongValueRanges = "Allocate separate definitions by lifetime and preserve values on every failure edge.";

    internal static Task Run()
    {
        var compiler = new BeamModuleCompiler("beam_checked_nested_tuple_retry");
        _ = Call(compiler, "Intern", "outer");
        _ = Call(compiler, "Intern", "selected");
        if (Apply(Fixture()) is not { } output || !output.SequenceEqual(Fixture(shared: true))
            || Apply(output) is not null || Apply(Fixture(otherLiteral: true)) is not null
            || Apply(Fixture(extraPredecessor: true)) is not null)
        {
            throw new InvalidOperationException(WrongLayout);
        }

        if (Order(ProjectionFixture()) is not { } scheduled || !scheduled.SequenceEqual(ProjectionFixture(ordered: true))
            || Order(scheduled) is not null || Order(ProjectionFixture(uncheckedChild: true)) is not null
            || Order(ProjectionFixture(overwrittenCarrier: true)) is not null)
        {
            throw new InvalidOperationException(WrongLayout);
        }

        if (Reallocate(ValueRanges()) is not { } reduced || !reduced.SequenceEqual(ValueRanges(compact: true))
            || Reallocate(reduced) is not null || Reallocate(ValueRanges(overlap: true)) is not null
            || Reallocate(ValueRanges(coldRead: true)) is not null || Reallocate(ValueRanges(unassigned: true)) is not null)
        {
            throw new InvalidOperationException(WrongValueRanges);
        }

        if (Reallocate(ProjectedArgument()) is not { } projected
            || !projected.SequenceEqual(ProjectedArgument(compact: true))
            || Reallocate(projected) is not null || Reallocate(ProjectedArgument(failureReadsArgument: true)) is not null
            || Reallocate(ProjectedArgument(collect: true)) is not null)
        {
            throw new InvalidOperationException(WrongValueRanges);
        }

        if (Reallocate(ProjectedArgument(restore: true)) is not { } restored
            || !restored.SequenceEqual(ProjectedArgument(compact: true, restore: true)))
        {
            throw new InvalidOperationException(WrongValueRanges);
        }

        if (Reallocate(ValueRanges(callAfterLastUse: true)) is not { } kills
            || !kills.SequenceEqual(ValueRanges(compact: true, callAfterLastUse: true)))
        {
            throw new InvalidOperationException(WrongValueRanges);
        }

        if (Reallocate(ConstructionRoots()) is not { } roots
            || !roots.SequenceEqual(ConstructionRoots(compact: true))
            || Reallocate(ConstructionRoots(retainResult: true)) is not null
            || Reallocate(ConstructionRoots(clobber: true)) is not null)
        {
            throw new InvalidOperationException(WrongValueRanges);
        }

        if (Reallocate(GuardedResult()) is not { } guarded
            || !guarded.SequenceEqual(GuardedResult(compact: true)) || Reallocate(guarded) is not null
            || Reallocate(GuardedResult(successCall: true)) is not null
            || Reallocate(GuardedResult(failureCall: true)) is not null)
        {
            throw new InvalidOperationException(WrongValueRanges);
        }

        VerifyGuardedConstruction();
        VerifyConstructionHeap();
        VerifyResultAcrossFailure();
        VerifyProjectedList();

        return Task.CompletedTask;

        byte[]? Reallocate(ReadOnlyMemory<byte> code) => (byte[]?)Call(
            compiler,
            "ReallocateComplexBranchFrames",
            code,
            6
        );

        byte[]? Order(ReadOnlyMemory<byte> code) => (byte[]?)Call(
            compiler,
            "OrderCheckedNestedTupleReads",
            code,
            5
        );

        byte[]? Apply(ReadOnlyMemory<byte> code) => (byte[]?)Call(
            compiler,
            "ShareMatchFailurePrefixes",
            code,
            5
        );
    }

    private static byte[] GuardedResult(bool compact = false, bool successCall = false, bool failureCall = false)
    {
        byte width = U(compact ? 0 : 1);
        byte value = compact ? X(0) : Y(0);
        byte[] initialize = compact ? [] : [InitYRegisters, ExtendedListOperand, U(1), Y(0)];
        byte[] save = compact ? [] : [Move, X(0), Y(0)];
        byte[] restore = compact ? [] : [Move, Y(0), X(0)];
        byte[] success = successCall ? [ExternalCall, U(1), U(0)] : [];
        byte[] failure = failureCall ? [ExternalCall, U(1), U(0)] : [];

        return
        [
            .. Start(
                1,
                2,
                1,
                1
            ),
            Allocate, width, U(1), .. initialize, ExternalCall, U(1), U(0), .. save,
            IsAtom, F(3), value, .. success, .. restore, Deallocate, width, Return,
            Label, U(3), .. failure, .. restore, Deallocate, width, Return, EndCode
        ];
    }

    private static void VerifyGuardedConstruction()
    {
        const string source = """
            -module(guarded_construction).
            -export([shape/2]).
            -record(form, {tag, fields = [], kind = plain}).
            shape(Fields, Tag) when is_list(Fields) ->
                #form{tag=record, fields={#form{tag=fields,fields=Fields},Tag}};
            shape(N, Tag) when is_integer(N), 0 =< N, N =< 255 ->
                #form{tag=record, fields={#form{tag=fields,fields=lists:duplicate(N,empty)},Tag}}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guarded_construction.erl"));
        var frames = Items(code, "Instructions")
            .Where(instruction => (byte)Property(Property(instruction, "Definition"), "Opcode") == Allocate)
            .Select(instruction => (int)(System.Numerics.BigInteger)Property(Items(instruction, "Operands").First(), "Value"));
        if (!frames.SequenceEqual([1]))
        {
            throw new InvalidOperationException(WrongValueRanges);
        }
    }

    private static IEnumerable<object> Items(object owner, string name) =>
        ((System.Collections.IEnumerable)Property(owner, name)).Cast<object>();

    private static void VerifyConstructionHeap()
    {
        const string source = """
            -module(heap_probe).
            -export([bundle/1, nested/2, barrier/1, fork/2]).
            bundle(X) -> [fun() -> X end].
            nested(X,Y) -> {fun() -> X end,[fun() -> Y end]}.
            barrier(X) -> F = fun() -> X end, N = erlang:phash2(X), {F,N}.
            fork(B,X) -> F = fun() -> X end, case B of true -> [F]; false -> {F,no} end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "heap_probe.erl"));
        object[] instructions = Items(code, "Instructions").ToArray();
        if (Reservations("bundle") != 1 || Reservations("nested") != 1
            || Reservations("barrier") != 2 || Reservations("fork") != 3)
        {
            throw new InvalidOperationException(WrongHeap);
        }

        int Reservations(string name)
        {
            object function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int start = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return instructions[start..end].Count(instruction =>
                (byte)Property(Property(instruction, "Definition"), "Opcode") is TestHeap or AllocateHeap);
        }
    }

    private static void VerifyResultAcrossFailure()
    {
        const string source = """
            -module(root_projection).
            -export([build/3, wrap/1, collect/3, run/1]).
            build(A,B,C) ->
                V = ?MODULE:wrap(A),
                case V of
                    {ok,_} ->
                        O = ?MODULE:collect([fun() -> V end],B,C),
                        T = ?MODULE:wrap(O),
                        case T of
                            {ok,_} -> ?MODULE:collect([fun() -> T end],B,C);
                            Error -> Error
                        end;
                    Error -> Error
                end.
            wrap(no) -> failed;
            wrap(A) -> {ok,A}.
            collect([F],B,C) -> {F(),B,C}.
            run(X) -> build(X,second,third).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "root_projection.erl"));
        object build = Items(code, "Functions").Single(item => (string)Property(item, "Name") == "build");
        int first = (int)Property(build, "FirstInstructionIndex");
        int end = (int)Property(build, "EndInstructionIndex");
        var frames = Items(code, "Instructions").ToArray()[first..end]
            .Where(instruction => (byte)Property(Property(instruction, "Definition"), "Opcode") == Allocate)
            .Select(instruction => (int)(System.Numerics.BigInteger)Property(Items(instruction, "Operands").First(), "Value"));
        if (!frames.SequenceEqual([2]))
        {
            throw new InvalidOperationException(WrongValueRanges);
        }
    }

    private static void VerifyProjectedList()
    {
        const string source = """
            -module(live_result).
            -export([run/3,read/1,finish/3]).
            run(Input,B,C) ->
                {Tag,[X]} = ?MODULE:read(Input),
                Y = ?MODULE:finish(X,B,C),
                Z = ?MODULE:finish(X,Y,C),
                ?MODULE:finish(Tag,{X,Y,Z},{B,C}).
            read(Input) -> Input.
            finish(A,B,C) -> {A,B,C}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "live_result.erl"));
        var instructions = Items(code, "Instructions").ToArray();
        var list = instructions.Single(step => (byte)Property(Property(step, "Definition"), "Opcode") == GetList);
        var operands = Items(list, "Operands").ToArray();
        if ((string)Property(operands[0], "Kind") != "x"
            || (System.Numerics.BigInteger)Property(operands[0], "Value") != 1
            || !operands[0].Equals(operands[2])
            || (string)Property(operands[1], "Kind") != "y")
        {
            throw new InvalidOperationException(WrongValueRanges);
        }
    }

    private static byte[] ConstructionRoots(bool compact = false, bool retainResult = false, bool clobber = false)
    {
        byte width = U(compact ? 2 : 3);
        byte first = Y(compact ? 1 : 2);
        byte second = Y(compact ? 0 : 1);
        byte value = compact ? X(0) : Y(0);
        byte[] initialize = compact ? [] : [InitYRegisters, ExtendedListOperand, U(1), Y(0)];
        byte[] save = compact ? [] : [Move, X(0), value];
        byte[] overwrite = clobber ? [Move, A(1), X(0)] : [];
        byte live = U(compact || retainResult ? 1 : 0);

        return
        [
            .. Start(
                1,
                2,
                1,
                2
            ),
            Allocate, width, U(2), .. initialize, Move, X(1), second, Move, X(0), first,
            ExternalCall, U(2), U(0), IsAtom, F(3), X(0), .. save, .. overwrite,
            TestHeap, ExtendedTag | AllocationList << 4, U(AllocationKinds),
            U(AllocationWords), U(3), U(AllocationFloats), U(0), U(AllocationFuns), U(1), live,
            MakeFun, U(0), value, ExtendedListOperand, U(1), value, PutList, value, A(0), X(1),
            Move, retainResult ? X(0) : first, X(0), ExternalCall, U(2), U(0),
            Move, first, X(0), Move, second, X(1), TailExternalCallWithFrame, U(2), U(0), width,
            Label, U(3), Move, first, X(0), Deallocate, width, Return, EndCode
        ];
    }

    private static byte[] ProjectedArgument(
        bool compact = false,
        bool failureReadsArgument = false,
        bool collect = false,
        bool restore = false
    )
    {
        byte width = U(compact ? 2 : 3);
        byte first = Y(compact ? 1 : 2);
        byte second = Y(compact ? 0 : 1);
        byte field = compact ? X(1) : Y(0);
        byte[] initialize = compact ? [] : [InitYRegisters, ExtendedListOperand, U(1), Y(0)];
        byte[] load = compact ? [] : [Move, field, X(1)];
        // Restoring the original X register forbids local copy propagation.
        // It must not block independent allocation of the projection.
        byte[] copy = restore ? [Move, X(0), first, Move, first, X(0)] : [];
        byte[] root = collect ? [TestHeap, U(2), U(1)] : [];

        return
        [
            .. Start(
                1,
                2,
                1,
                2
            ),
            Allocate, width, U(2), .. initialize, Move, X(1), second, Move, X(0), first,
            ExternalCall, U(2), U(0), Move, A(1), X(1),
            IsTaggedTuple, F(3), X(0), U(2), A(1),
            GetTupleElement, X(0), U(1), field, .. root, IsInteger, F(3), field,
            .. load, ExternalCall, U(2), U(0), Move, first, X(1), Move, X(0), first,
            ExternalCall, U(2), U(0), Move, first, X(0), .. copy, Move, second, X(1),
            TailExternalCallWithFrame, U(2), U(0), width,
            Label, U(3), Move, failureReadsArgument ? X(1) : first, X(0), Deallocate, width, Return, EndCode
        ];
    }

    private static byte[] ValueRanges(
        bool compact = false,
        bool overlap = false,
        bool coldRead = false,
        bool unassigned = false,
        bool callAfterLastUse = false
    )
    {
        byte width = U(compact ? 2 : 3);
        byte first = Y(compact ? 1 : 2);
        byte kept = Y(compact ? 0 : 1);
        byte joined = Y(compact ? 1 : 0);
        byte result = Y(compact ? 0 : 2);
        byte[] initialize = compact ? [] : [InitYRegisters, ExtendedListOperand, U(1), Y(0)];
        byte[] sibling = unassigned ? [] : [Move, X(0), joined];
        byte[] failure = coldRead ? [IsInteger, F(5), X(0)] : [];
        byte[] cold = coldRead ? [Label, U(5), Move, first, X(0), Deallocate, width, Return] : [];
        // The joined home stays live through this call. The other slot dies
        // with X1's argument and is only redefined after the call returns.
        byte[] clear = compact ? [InitYRegisters, ExtendedListOperand, U(1), kept] : [];
        byte[] call = callAfterLastUse ? [.. clear, ExternalCall, U(2), U(0)] : [];
        byte[] retained = overlap ? [Move, first, X(1)] : [];

        // Three overlapping pairs of physical slots need just two homes.
        // Both arms define the join value. A failure can keep the old input live.
        return
        [
            .. Start(
                1,
                2,
                1,
                2
            ),
            Allocate, width, U(2), .. initialize, Move, X(0), first, Move, X(1), kept,
            ExternalCall, U(2), U(0), IsAtom, F(3), X(0),
            Move, first, X(1), Move, X(0), joined, .. failure, Jump, F(4),
            Label, U(3), Move, first, X(1), .. sibling,
            Label, U(4), .. retained, ExternalCall, U(2), U(0),
            Move, kept, X(1), .. call, Move, X(0), result, ExternalCall, U(2), U(0),
            Move, joined, X(0), Move, result, X(1),
            TailExternalCallWithFrame, U(2), U(0), width, .. cold, EndCode
        ];
    }

    private static byte[] ProjectionFixture(
        bool ordered = false,
        bool uncheckedChild = false,
        bool overwrittenCarrier = false
    )
    {
        byte[] outer =
        [
            GetTupleElement, ordered ? X(0) : Y(3), U(0), overwrittenCarrier ? Y(2) : Y(1),
            GetTupleElement, ordered ? X(0) : Y(3), U(1), Y(0)
        ];
        byte[] child =
        [
            GetTupleElement, ordered ? X(1) : Y(2), U(0), X(2),
            GetTupleElement, ordered ? X(1) : Y(2), U(1), X(3),
            GetTupleElement, ordered ? X(1) : Y(2), U(2), X(4)
        ];
        byte[] reads = ordered ? [.. child, .. outer] : [.. outer, .. child];
        byte[] innerArity = uncheckedChild ? [] : [TestArity, F(3), X(1), U(3)];

        return
        [
            .. Start(
                1,
                2,
                1,
                1
            ),
            IsTuple, F(3), X(0), TestArity, F(3), X(0), U(4), GetTupleElement, X(0), U(3), X(1),
            IsTuple, F(3), X(1), .. innerArity, Allocate, U(4), U(2), Move, X(1), Y(2), Move, X(0), Y(3),
            .. reads, Move, Y(0), X(0), Deallocate, U(4), Return,
            Label, U(3), Return, EndCode
        ];
    }

    private static byte[] Fixture(bool shared = false, bool otherLiteral = false, bool extraPredecessor = false)
    {
        byte[] alternate = extraPredecessor ? [IsAtom, F(3), X(1)] : [];
        byte[] prefix = Prefix(F(shared ? 4 : 3), A(3));
        byte[] retry = shared ? [] : Prefix(F(4), A(otherLiteral ? 1 : 3));

        return
        [
            .. Start(
                1,
                2,
                1,
                2
            ),
            .. alternate, .. prefix,
            IsTuple, F(3), X(2), TestArity, F(3), X(2), U(2),
            Move, X(2), X(0), Return,
            Label, U(3), .. retry, Move, X(2), X(0), Return,
            Label, U(4), Move, X(1), X(0), Return, EndCode
        ];

        static byte[] Prefix(byte failure, byte selected) =>
        [
            IsTaggedTuple, failure, X(0), U(3), A(2),
            GetTupleElement, X(0), U(1), X(2), ExactEqualTest, failure, X(2), selected,
            GetTupleElement, X(0), U(2), X(2)
        ];
    }
}
