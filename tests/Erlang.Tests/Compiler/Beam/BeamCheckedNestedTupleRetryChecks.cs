using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCheckedNestedTupleRetryChecks
{
    internal const string TestName = "compiler/beam/shares-checked-prefix-before-nested-tuple-retry";

    private const string WrongHeap = "Combine construction needs within a block and keep call and branch boundaries.";

    private const string WrongValueRanges = "Allocate separate definitions by lifetime and preserve values on every failure edge.";

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_checked_nested_tuple_retry).
            -export([probe/0, retry/2, build/2]).

            retry({ok,{A,B}}=T,A) when is_atom(B) -> {hit,B,T};
            retry({ok,{A,B}},K) -> {retry,A,B,K};
            retry({ok,V},K) -> {flat,V,K};
            retry(Other,K) -> {miss,Other,K}.
            build({pair,{A,B}},K) when is_list(B) -> {K,{A,B},[A|B]};
            build({pair,{A,B}},K) -> {K,B,A};
            build(V,K) -> {K,V}.

            probe() ->
                {hit,b,{ok,{a,b}}} = retry({ok,{a,b}},a),
                {retry,a,1,a} = retry({ok,{a,1}},a),
                {retry,a,b,c} = retry({ok,{a,b}},c),
                {flat,bad,c} = retry({ok,bad},c),
                {miss,missing,c} = retry(missing,c),
                {k,{a,[b]},[a,b]} = build({pair,{a,[b]}},k),
                {k,b,a} = build({pair,{a,b}},k), {k,x} = build(x,k),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_nested_tuple_retry",
            source,
            "d1408ff88a3c45dec4c82d236cfc23f56028f999cee492a6c5007f14cbad5edf"
        );
    }

    private static Task CheckExistingCases()
    {
        VerifyGuardedConstruction();
        VerifyConstructionHeap();
        VerifyResultAcrossFailure();
        VerifyProjectedList();

        return Task.CompletedTask;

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

}
