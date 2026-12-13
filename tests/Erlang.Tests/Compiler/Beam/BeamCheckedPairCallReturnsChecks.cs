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

    internal static Task Run()
    {
        var compiler = new BeamModuleCompiler("checked_pair_return_probe");
        _ = Call(compiler, "Intern", "ok");
        byte[] input = Fixture();
        byte[]? compact = Rewrite(input, _ => true);
        if (compact is null || !compact.SequenceEqual(Fixture(compacted: true))
            || Rewrite(compact, _ => true) is not null || Rewrite(input, _ => false) is not null
            || Rewrite(Fixture(retainsSecondField: true), _ => true) is not null)
        {
            throw new InvalidOperationException(WrongFrame);
        }

        VerifySourceFrames();

        return Task.CompletedTask;

        byte[]? Rewrite(byte[] code, Func<int, bool> hasPair) => (byte[]?)Call(
            compiler,
            "RewriteCheckedPairCallReturns",
            (ReadOnlyMemory<byte>)code,
            6,
            hasPair
        );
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

    private static byte[] Fixture(bool compacted = false, bool retainsSecondField = false)
    {
        byte tuple = X(compacted ? 0 : 1);
        byte[] annotation = compacted ? [ExtendedTypedRegisterOperand, X(0), U(1)] : [X(0)];
        byte[] trim = compacted ? [TrimFrame, U(1), U(1)] : [];
        byte[] terminal = compacted ? [Deallocate, U(1), Return] : [];
        byte result = Y(compacted || retainsSecondField ? 0 : 1);

        return
        [
            .. Start(
                1,
                2,
                1,
                0
            ),
            Allocate, U(2), U(0), InitYRegisters, ExtendedListOperand, U(2), Y(0), Y(1),
            LocalCall, U(0), F(5),
            IsTaggedTuple, F(3), .. annotation, U(2), A(2),
            GetTupleElement, X(0), U(1), tuple,
            GetTupleElement, tuple, U(0), Y(1),
            GetTupleElement, tuple, U(1), Y(0),
            Line, U(0),
            GcBifOne, F(0), U(0), U(0), Y(0), X(0),
            ExternalCall, U(1), U(1),
            Move, Y(0), X(1), .. trim,
            Line, U(0),
            ExternalCall, U(2), U(2), TestHeap, U(6), U(1),
            PutTuple, X(0), ExtendedListOperand, U(2), result, X(0),
            PutTuple, X(0), ExtendedListOperand, U(2), A(2), X(0),
            .. terminal, Label, U(3), Deallocate, U(2), Return,
            .. Start(
                4,
                5,
                2,
                0
            ),
            Move, A(2), X(0), Return, EndCode
        ];
    }
}
