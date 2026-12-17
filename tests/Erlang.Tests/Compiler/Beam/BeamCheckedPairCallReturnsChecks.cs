using System.Collections;
using System.Numerics;
using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCheckedPairCallReturnsChecks
{
    internal const string TestName = "compiler/beam/trims-checked-pair-return-after-last-outgoing-load";
    private const string WrongFrame = "The checked pair success may trim after its final outgoing load while preserving the fallback frame.";

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_checked_pair_call_returns).
            -export([probe/0, save/2, bytes/1, unknown/1]).

            save(A,Next) ->
                case wrap(A) of {ok,{V,Rest}} -> {id({V,Next}),Rest}; {error,_}=E -> {E,Next} end.
            wrap({V,Rest}) -> {ok,{V,Rest}};
            wrap(X) -> {error,X}.
            id(X) -> X.
            bytes(V) -> {ok, X} = fresh(V), {byte_size(X),X}.
            fresh(N) -> {ok,<<N:16>>}.
            unknown(F) -> {ok, X} = F(), {byte_size(X),X}.

            probe() ->
                {{a,kept},b} = save({a,b},kept),
                {{error,bad},kept} = save(bad,kept),
                {2,<<1,0>>} = bytes(256),
                {1,<<5:3>>} = unknown(fun() -> {ok,<<5:3>>} end),
                {'EXIT',{badarg,_}} = catch unknown(fun() -> {ok,other} end),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_pair_call_returns",
            source,
            "e4d5e7c939de0af5fe6f81e3c5604023150b533c0a14b8cde2a4895e131e1744"
        );
    }

    private static Task CheckExistingCases()
    {
        VerifySourceFrames();

        return Task.CompletedTask;

    }


    private const string WrongUnit = "A binary producer must retain byte alignment in the type table.";
    private const string WrongRanges = "The private bit projections must reuse X0 only after the last mask and accept size bounds only from proven callers.";

    private static void VerifySourceFrames()
    {
        const string source = """
            -module(checked_result).
            -export([save/2, refresh/2, emit/1, unknown/1, foreign/1, test/2, begin_state/1, apply_event/2]).
            -record(context,{counter,limit,extra,saved,token,callback,used=0}).
            test(a,B) -> mixed(byte_size(B));
            test(b,B) -> mixed(B).
            mixed(I) -> [(I band 240) bsr 4, I band 15].
            begin_state({K,E,L,F}) when is_integer(L), L > 1, L < 99 ->
                Id=case previous(K) of {present,N} -> advance(N,L); _ -> 2 end,
                case catch open(K,Id) of
                    {done,D} -> {yes,#context{counter=Id,limit=L,extra=E,saved=K,token=D,callback=F}};
                    X -> X
                end.
            previous(K) -> case probe:get(K) of {ok,X} -> {present,X}; _ -> missing end.
            open(K,Id) -> case probe:open(K,Id) of {done,T} -> probe:note(K,Id), {done,T}; _ -> exit(unavailable) end.
            advance(N,L) -> if N<L -> N+1; true -> 1 end.
            apply_event(E,S) ->
                #context{counter=N,limit=L,extra=Max,saved=K,token=D,callback=F,used=U}=S,
                case catch F(E) of
                    yes ->
                        B=term_to_binary(probe:tag(E)), Z=byte_size(B),
                        R=if U+Z<Max -> S;
                            true ->
                                done=probe:release(D), P=advance(N,L), {done,H}=open(K,P),
                                S#context{counter=P,token=H,used=0}
                            end,
                        [A,C]=split(Z),
                        case probe:send(R#context.token,[A,C,B]) of
                            done -> done;
                            {failed,Why} -> exit({reason,Why})
                        end,
                        {yes,R#context{used=R#context.used+Z+3}};
                    _ -> {no,S}
                end.
            save(P,N) ->
                case probe:start(P ++ [58|integer_to_list(N)], [create]) of
                    {ready,V} -> probe:note(P,N), {ready,V};
                    _ -> exit(unavailable)
                end.
            refresh(P,N) ->
                A=P++"a", B=A++"b",
                case probe:start(B,[open]) of
                    {ready,V} -> done=probe:push(V,[N]), done=probe:sync(V), done=probe:rename(B,A), done;
                    _ -> exit(unavailable)
                end.
            foreign(B) -> S=probe:byte_size(B), other(S).
            other(I) -> [(I band 240) bsr 4, I band 15].
            emit(B) -> S=byte_size(B), split(S).
            split(I) -> [(I band 240) bsr 4, I band 15].
            unknown(I) -> [(I band 240) bsr 4, I band 15].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "checked_result.erl"));
        object[] instructions = Items(code, "Instructions").ToArray();
        var initial = Operations("begin_state");
        var events = Operations("apply_event");
        var measurement = events.Single(item => Opcode(item) == GcBifOne);
        if (Property(Operands(measurement)[3], "TypeIndex") is not int type
            || (byte)Property(Items(Property(code, "Types"), "Entries").ElementAt(type), "SizeUnit") != BitSyntaxDefaults.BinaryUnit)
        {
            throw new InvalidOperationException(WrongUnit);
        }

        if (Value(Operands(initial.Single(item => Opcode(item) == Allocate))[0]) != 5
            || initial.Count(item => Opcode(item) == IsTaggedTuple) != 1
            || Value(Operands(events.Single(item => Opcode(item) == Allocate))[0]) != 4
            || events.Count(item => Opcode(item) == UpdateRecord) != 2
            || events.Count(item => Opcode(item) == BadMatch) != 3)
        {
            throw new InvalidOperationException(WrongFrame);
        }

        var saved = Operations("save");
        var updated = Operations("refresh");
        int check = Array.FindIndex(saved, item => Opcode(item) == IsTaggedTuple);
        if (check < 1 || Opcode(saved[check - 1]) != Move
            || (string)Property(Operands(saved[check - 1])[1], "Kind") != BeamBinaryHostNames.Y
            || Value(Operands(saved[check - 1])[1]) != 0
            || Value(Operands(updated.Single(item => Opcode(item) == Allocate))[0]) != 3
            || !updated.Where(item => Opcode(item) == TrimFrame).Select(item => Value(Operands(item)[1])).SequenceEqual([2, 0]))
        {
            throw new InvalidOperationException(WrongFrame);
        }

        var split = Operations("split");
        if (split.Any(item => Opcode(item) == Move) || split.Count(item => Opcode(item) == GcBifTwo) != 3
            || !TypedInput(split) || TypedInput(Operations("unknown")) || TypedInput(Operations("mixed")) || TypedInput(Operations("other")))
        {
            throw new InvalidOperationException(WrongRanges);
        }

        static bool TypedInput(object[] body)
        {
            object operand = Operands(body.First(item => Opcode(item) == GcBifTwo))[3];

            return operand.GetType().GetProperty("TypeIndex")!.GetValue(operand) is int;
        }

        object[] Operations(string name)
        {
            object function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int start = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return instructions[start..end];
        }
    }

    private static int Value(object operand) => (int)(BigInteger)Property(operand, "Value");

    private static object[] Operands(object instruction) => Items(instruction, "Operands").ToArray();

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static IEnumerable<object> Items(object owner, string name) =>
        ((IEnumerable)Property(owner, name)).Cast<object>();

}
