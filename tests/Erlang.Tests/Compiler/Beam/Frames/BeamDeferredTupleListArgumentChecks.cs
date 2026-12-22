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

    internal static async Task Run()
    {
        CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_deferred_tuple_list_argument).
            -export([probe/0, delayed/1, ordered/1, effects/1, fail_first/1, shadow/1]).
            -compile({no_auto_import,[make_ref/0,self/0]}).

            delayed(T) -> V = erlang:make_ref(), sink(V,[element(2,T),element(1,T)]).
            ordered(T) -> sink(element(2,T),[erlang:self(),element(1,T)]).
            effects(T) -> sink(put(seen,changed),[element(2,T),get(seen)]).
            fail_first(T) -> sink(element(2,T),[put(seen,wrong)]).
            shadow(T) -> sink(make_ref(),[self(),element(1,T)]).
            make_ref() -> local_ref.
            self() -> local_pid.
            sink(A,B) -> {A,B}.

            probe() ->
                {Ref,[b,a]} = delayed({a,b}), true = is_reference(Ref),
                {b,[Pid,a]} = ordered({a,b}), Pid = erlang:self(),
                {local_ref,[local_pid,a]} = shadow({a,b}),
                undefined = put(seen,old), {old,[b,changed]} = effects({a,b}),
                changed = erase(seen),
                {'EXIT',{badarg,_}} = catch fail_first({a}), undefined = get(seen),
                {'EXIT',{badarg,_}} = catch effects({a}), changed = erase(seen),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_deferred_tuple_list_argument",
            source,
            "d9ca46eb5ca3eb22a56c7260a5f3f072c3986eb65ef2410ba8883a65fc0b70c9"
        );
    }

    private static void CheckExistingCases()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, "beam_deferred_tuple_list_argument.erl"));
        object[] instructions = Values(code, "Instructions");
        object[] functions = Values(code, "Functions");
        Check("ordered", 17);
        Check("leading_field", 19);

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

    private static bool IsZeroArityCall(object instruction) =>
        Opcode(instruction) == ExternalCall && ReadOperand(instruction, 0) == BigInteger.Zero;

    private static BigInteger ReadOperand(object instruction, int index) =>
        (BigInteger)Property(Values(instruction, "Operands")[index], "Value");

    private static object[] Values(object owner, string property) =>
        ((IEnumerable)Property(owner, property)).Cast<object>().ToArray();

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");
}
