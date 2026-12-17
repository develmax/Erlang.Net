using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamListOrTaggedResultChecks
{
    internal const string TestName = "compiler/beam/checks-only-tuple-type-after-closed-list-or-tagged-result";
    private const string SourceName = "beam_list_or_tagged_result_probe.erl";
    private const string WrongType = "A closed list-or-tagged result must use its typed tuple check.";
    private const string WrongTag = "The mixed tuple tags must keep the exact tag test.";
    private const string WrongAtomResult = "Only the closed protected atom result can use a typed tuple test.";

    private const string Source = """
        -module(beam_list_or_tagged_result_probe).
        -export([decode/1, control/1, decode_atom/1, decode_case/1, control_shape/1, control_reason/1, decode_pair/1, control_pair_arity/1]).

        decode(Mode) ->
            case read(Mode) of
                {error, Reason} -> {failure, Reason};
                Result -> {ok,Result}
            end.

        control(Mode) ->
            case mixed(Mode) of
                {error, Reason} -> {failure, Reason};
                Result -> {ok,Result}
            end.

        read(empty) -> [];
        read(accepted) -> [one,two];
        read(next) -> read(accepted);
        read(_) -> {error,closed}.

        mixed(empty) -> [];
        mixed(accepted) -> [one,two];
        mixed(conflict) -> {other,valid};
        mixed(_) -> {error,closed}.

        decode_atom(Input) ->
            case read_atom(Input) of
                {error, Reason} -> {failure, Reason};
                Result -> {ok, Result}
            end.

        decode_case(Input) ->
            case read_case(Input) of
                {error, Reason} -> {failure, Reason};
                Result -> {ok, Result}
            end.

        control_shape(Input) ->
            case read_shape(Input) of
                {error, Reason} -> {failure, Reason};
                Result -> {ok, Result}
            end.

        control_reason(Input) ->
            case read_reason(Input) of
                {error, Reason} -> {failure, Reason};
                Result -> {ok, Result}
            end.

        read_atom(Input) ->
            try erlang:element(1, Input) of
                retry -> read_atom({done});
                done -> none;
                Error = {error, _} -> Error
            catch
                _:Reason -> {error, Reason}
            end.

        read_case(Input) ->
            case Input of
                Error = {error, _} -> Error;
                _ -> none
            end.

        read_shape(wrong_tag) -> {other, invalid};
        read_shape(wrong_arity) -> {error, invalid, extra};
        read_shape(Input) -> read_atom(Input).

        decode_pair(Input) ->
            case read_pair(Input) of
                {error, Reason} -> {failure, Reason};
                Result -> {ok, Result}
            end.

        control_pair_arity(Input) ->
            case read_multiple_arities(Input) of
                {error, Reason} -> {failure, Reason};
                Result -> {ok, Result}
            end.

        read_pair(first) -> {error, closed};
        read_pair(second) -> {other, open};
        read_pair(next) -> read_pair(second);
        read_pair(_) -> {ok, ready}.

        read_multiple_arities(wide) -> {error, closed, extra};
        read_multiple_arities(_) -> {other, open}.

        read_reason(Input) ->
            try erlang:apply(Input, []) of
                done -> none;
                {error, _} = Error -> Error
            catch
                _:Reason -> Reason
            end.
        """;

    private const string WrongDomain = "Only a closed set of pair tags may eliminate the last list arm and its helper.";

    private static void VerifyPairDomains()
    {
        const string source = """
            -module(pair_domain).
            -export([open/2, begin_run/2, wrap/2]).
            open(K,[]) ->
                {ready,P}=probe:open(),
                Items=items(),
                case visit(K,Items) of
                    done -> {ready,P};
                    Other -> probe:close(), Other
                end.
            items() -> collect([east,west],[]).
            collect([],[]) ->
                case defaults() of
                    [] -> [];
                    L when is_list(L) -> V=probe:read(L), [{east,V}]
                end;
            collect([],A) -> lists:reverse(A);
            collect([Key|Keys],A) ->
                case probe:option(store,Key) of
                    {found,V} -> collect(Keys,[{Key,V}|A]);
                    _ -> collect(Keys,A)
                end.
            defaults() -> lists:dropwhile(fun(X) -> X =:= 1 end,probe:defaults()).
            visit(_,[]) -> done;
            visit(K,[{east,V}|Rest]) ->
                case begin_run(K,V) of done -> visit(K,Rest); Error -> Error end;
            visit(K,[{west,V}|Rest]) ->
                case wrap(K,V) of done -> visit(K,Rest); Error -> Error end;
            visit(K,[V|Rest]) -> report(V), visit(K,Rest).
            report(V) -> probe:report(V).
            begin_run(K,V) -> case probe:begin_run(K,V) of {started,_} -> done; Error -> Error end.
            wrap(K,V) -> case probe:wrap(K,V) of {started,_} -> done; Error -> Error end.
            """;
        object code = Compile(source);
        if (HasReport(code) || !HasReport(Compile(source.Replace("[east,west]", "[east,west,south]", StringComparison.Ordinal)))
            || !HasReport(Compile(source.Replace("open/2,", "visit/2,open/2,", StringComparison.Ordinal)))
            || !HasReport(Compile(source.Replace("visit(K,Items)", "visit(K,[unknown|Items])", StringComparison.Ordinal)))
            || !HasReport(Compile(source.Replace("visit(K,[{east,V}|Rest]) ->", "visit(K,[{east,V}|Rest]) when is_atom(V) ->", StringComparison.Ordinal))))
        {
            throw new InvalidOperationException(WrongDomain);
        }

        var open = Body("open");
        var collect = Body("collect");
        var visit = Body("visit");
        int check = Array.FindIndex(open, item => Opcode(item) == IsTaggedTuple);
        if (check <= 0
            || Opcode(open[check - 1]) != Move || !open.Any(item => Opcode(item) == TrimFrame)
            || collect.Count(item => Opcode(item) == IsNil) != 2 || visit.Count(item => Opcode(item) == Allocate) != 2
            || visit.Any(item => Opcode(item) is IsTuple or IsTaggedTuple)
            || Body("wrap").Count(item => Opcode(item) == Return) != 2)
        {
            throw new InvalidOperationException(WrongDomain);
        }

        static object Compile(string text) => Code(BeamCompilerOracle.CompileAndCompare(text, "pair_domain.erl"));

        static bool HasReport(object module) => Items(module, "Functions").Any(item => (string)Property(item, "Name") == "report");

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    internal static Task Run()
    {
        VerifyPairDomains();
        object code = Code(BeamCompilerOracle.CompileAndCompare(Source, SourceName));
        object[] instructions = Items(code, "Instructions").ToArray();
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        object[] decode = Body("decode");
        if (!decode.Any(instruction => Opcode(instruction) == IsTuple
            && Items(instruction, "Operands").ToArray() is [_, var operand]
            && Property(operand, "TypeIndex") is int))
        {
            throw new InvalidOperationException(WrongType);
        }

        if (!Body("control").Any(instruction => Opcode(instruction) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongTag);
        }

        if (!HasTypedTupleTest("decode_atom") || !HasTypedTupleTest("decode_case")
            || !Body("control_shape").Any(instruction => Opcode(instruction) == IsTaggedTuple)
            || !Body("control_reason").Any(instruction => Opcode(instruction) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongAtomResult);
        }

        if (!HasTaggedTupleOperand("decode_pair", typed: true)
            || Body("control_pair_arity").Any(instruction => Opcode(instruction) == IsTaggedTuple) || !Body("control_pair_arity").Any(instruction => Opcode(instruction) == PutTuple))
        {
            throw new InvalidOperationException(WrongTag);
        }

        return Task.CompletedTask;

        bool HasTaggedTupleOperand(string function, bool typed) => Body(function).Any(instruction =>
            Opcode(instruction) == IsTaggedTuple
            && Items(instruction, "Operands").ToArray() is [_, var input, _, _]
            && (Property(input, "TypeIndex") is int) == typed);

        bool HasTypedTupleTest(string function) => Body(function).Any(instruction =>
            Opcode(instruction) == IsTuple
            && Items(instruction, "Operands").ToArray() is [_, var result]
            && Property(result, "TypeIndex") is int);

        object[] Body(string name)
        {
            int start = Array.FindIndex(
                instructions,
                instruction => Opcode(instruction) == FunctionInfo
                && atoms[(int)(BigInteger)Property(Items(instruction, "Operands").ElementAt(1), "Value")] == name
            );

            return instructions.Skip(start + 1).TakeWhile(instruction => Opcode(instruction) != FunctionInfo).ToArray();
        }
    }

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static IEnumerable<object> Items(object owner, string name) => ((IEnumerable)Property(owner, name)).Cast<object>();
}
