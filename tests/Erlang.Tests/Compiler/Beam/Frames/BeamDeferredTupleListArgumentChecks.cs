using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamDeferredTupleListArgumentChecks
{
    internal const string TestName = "compiler/beam/plans-deferred-tuple-list-arguments";
    private const string Construction = "Keep the allocating result in a register and reserve one heap window for the list.";
    private const string Evaluation = "Preserve the operand order and keep shadowed BIFs on the ordinary call path.";
    private const string SelectedField = "Defer a tuple field only into its owned result arm while the original carrier remains live.";

    private const string Source = """
        -module(beam_deferred_tuple_list_argument).
        -compile({no_auto_import, [make_ref/0, self/0]}).
        -export([ordered/1, leading_field/1, reads_first/1, shadowed/1, fallible/1]).

        -export([delayed/2, guarded/4, effects/2]).

        delayed(Key, Args) ->
            Value = fixture_sink:read(Key),
            fixture_sink:take([{field, Value}, separator, fixture_sink:format(Args), trailing]).

        guarded(Key, Tag, Callback, Args) when is_function(Callback, 2) ->
            Value = request({lookup, Key, Tag, Callback}),
            fixture_sink:take([{field, Value}, separator, format(Args, []), trailing]).

        request(Term) -> fixture_sink:read(Term).
        format(Args, Prefix) -> fixture_sink:format(Args, Prefix).

        effects(Key, Args) ->
            fixture_sink:take([{field, fixture_sink:read(Key)}, fixture_sink:format(Args, [])]).

        ordered(Value) ->
            {seen, fixture_sink:take([{ref, erlang:make_ref()},
                                      {field, Value},
                                      {fixed, false},
                                      {reader, erlang:self()}])}.

        leading_field(Value) ->
            {seen, fixture_sink:take([{field, Value},
                                      {ref, erlang:make_ref()},
                                      {fixed, false},
                                      {mode, read_only},
                                      {reader, erlang:node()}])}.

        reads_first(Value) ->
            {seen, fixture_sink:take([{reader, erlang:self()},
                                      {ref, erlang:make_ref()},
                                      {field, Value}])}.

        shadowed(Value) ->
            {seen, fixture_sink:take([{ref, make_ref()},
                                      {field, Value},
                                      {reader, self()}])}.

        fallible(Value) ->
            {seen, fixture_sink:take([{mark, fixture_sink:mark(before)},
                                      {ref, erlang:make_ref()},
                                      {data, fixture_sink:maybe_fail(Value)},
                                      {reader, erlang:self()}])}.

        make_ref() -> fixture_sink:mark(local_ref).
        self() -> fixture_sink:mark(local_self).
        """;

    internal static void Run()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, "beam_deferred_tuple_list_argument.erl"));
        object[] instructions = Values(code, "Instructions");
        object[] functions = Values(code, "Functions");
        Check("ordered", 17);
        Check("leading_field", 19);
        VerifySelectedTupleRead();

        CheckDelayed(Body("delayed"), ExternalCall);
        CheckDelayed(Body("guarded"), LocalCall);

        static void CheckDelayed(object[] delayed, byte call)
        {
            int format = Array.FindLastIndex(delayed, item => Opcode(item) == call);
            if (format < 0 || format + 5 >= delayed.Length
                || Opcode(delayed[format + 1]) != TestHeap || ReadOperand(delayed[format + 1], 0) != 9
                || ReadOperand(delayed[format + 1], 1) != 1
                || Opcode(delayed[format + 2]) != PutList || Opcode(delayed[format + 3]) != PutList
                || Opcode(delayed[format + 4]) != PutTuple || ReadOperand(delayed[format + 4], 0) != 1
                || Opcode(delayed[format + 5]) != PutList)
            {
                throw new InvalidOperationException(Construction);
            }
        }

        object[] effects = Body("effects");
        int first = Array.FindIndex(effects, item => Opcode(item) == ExternalCall);
        int second = Array.FindLastIndex(effects, item => Opcode(item) == ExternalCall);
        if (first < 0 || first >= second || ReadOperand(effects[first], 0) != 1
            || ReadOperand(effects[second], 0) != 2 || effects.Count(item => Opcode(item) == ExternalCall) != 2
            || effects.Count(item => Opcode(item) == PutTuple) != 1)
        {
            throw new InvalidOperationException(Evaluation);
        }

        object[] reversed = Body("reads_first");
        int intrinsic = Array.FindIndex(reversed, item => Opcode(item) == BifZero);
        int allocator = Array.FindIndex(reversed, IsZeroArityCall);
        if (intrinsic < 0 || allocator <= intrinsic
            || Body("shadowed").Count(item => Opcode(item) == LocalCall) != 2)
        {
            throw new InvalidOperationException(Evaluation);
        }

        void Check(string name, int heapWords)
        {
            object[] body = Body(name);
            int start = Array.FindIndex(body, IsZeroArityCall);
            int end = Array.FindLastIndex(body, item => Opcode(item) == ExternalCall);
            if (start < 0 || end <= start + 2 || Opcode(body[start + 1]) != TestHeap
                || ReadOperand(body[start + 1], 0) != heapWords || ReadOperand(body[start + 1], 1) != 1
                || Opcode(body[start + 2]) != BifZero || ReadOperand(body[start + 2], 1) != 1
                || body[(start + 2)..end].Count(item => Opcode(item) == TestHeap) != 0
                || body[(start + 2)..end].Any(item => Opcode(item) == Move))
            {
                throw new InvalidOperationException(Construction);
            }
        }

        object[] Body(string name)
        {
            object function = functions.Single(candidate => (string)Property(candidate, "Name") == name);
            int start = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return instructions[start..end];
        }
    }

    private static void VerifySelectedTupleRead()
    {
        if (Rewrite(Fixture()) is not { } actual || !actual.AsSpan().SequenceEqual(Fixture(deferred: true))
            || Rewrite(Fixture(shared: true)) is not null
            || Rewrite(Fixture(retainsCarrier: false)) is not null)
        {
            throw new InvalidOperationException(SelectedField);
        }

        static byte[] Fixture(bool deferred = false, bool shared = false, bool retainsCarrier = true)
        {
            byte[] field = deferred ? [] : [GetTupleElement, Y(1), U(0), Y(0)];
            byte[] consumption = deferred ? [GetTupleElement, Y(1), U(0), X(0)] : [Move, Y(0), X(0)];
            byte[] incoming = shared ? [IsAtom, F(3), Y(1)] : [];

            return
            [
                .. Start(
                    1,
                    2,
                    1,
                    1
                ),
                IsTaggedTuple, F(1), X(0), U(2), A(1),
                Allocate, U(2), U(1), InitYRegisters, ExtendedListOperand, U(1), Y(0),
                Move, X(0), Y(1), .. field,
                ExternalCall, U(0), U(0),
                SelectValue, X(0), F(5), ExtendedListOperand, U(4), A(1), F(3), A(2), F(4),
                Label, U(3), .. consumption, Deallocate, U(2), Return,
                Label, U(4), .. incoming, Move, retainsCarrier ? Y(1) : A(2), X(0), Deallocate, U(2), Return,
                Label, U(5), CaseEnd, X(0), EndCode
            ];
        }

        static byte[]? Rewrite(byte[] source)
        {
            var code = new ReadOnlyMemory<byte>(source);
            object header = New(
                "BeamCodeHeader",
                0,
                (int)InitYRegisters,
                6,
                1,
                code
            );
            var slots = new List<(int Start, int End, int Slot)>();
            Action<int, int, int> record = (start, end, slot) => slots.Add((start, end, slot));
            object body = Call(
                Type("BeamInstructionReader"),
                "Read",
                header,
                3,
                1,
                null,
                record
            );

            return (byte[]?)Call(
                typeof(BeamModuleCompiler),
                "SinkTupleReadsAcrossCalls",
                code,
                body,
                slots,
                new Func<object, bool>(_ => false)
            );
        }
    }

    private static bool IsZeroArityCall(object instruction) =>
        Opcode(instruction) == ExternalCall && ReadOperand(instruction, 0) == BigInteger.Zero;

    private static BigInteger ReadOperand(object instruction, int index) =>
        (BigInteger)Property(Values(instruction, "Operands")[index], "Value");

    private static object[] Values(object owner, string property) =>
        ((IEnumerable)Property(owner, property)).Cast<object>().ToArray();

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");
}
