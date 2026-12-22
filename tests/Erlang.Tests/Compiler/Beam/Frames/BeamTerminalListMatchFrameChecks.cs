using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamTerminalListMatchFrameChecks
{
    internal const string TestName = "compiler/beam/delays-the-frame-past-a-terminal-list-match-failure";
    private const string NilDefaultReentry = "A literal default must reenter the same function without delaying its continuation's frame.";
    private const string FramelessSiblingPlacement = "A tail that fits in the entry registers must preserve an existing frameless sibling.";

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_terminal_list_match_frame).
            -export([probe/0, checked/2, sibling/2, nested/2, projected/4]).

            checked(L,K) -> [H|T] = L, pack(H,T,K).
            sibling([],K) -> pack(empty,[],K);
            sibling([_|_]=L,K) -> {L,K}.
            nested({tag,L},K) -> [H|T] = L, {pack(H,T,K),L};
            nested(X,K) -> {X,K}.
            projected(_,done,[V|_],_) -> {ok,V};
            projected(_,_,_,E) -> [H|_] = E, {error,H}.
            pack(H,T,X) -> {H,T,X}.

            probe() ->
                {a,b,k} = checked([a|b],k),
                {'EXIT',{{badmatch,[]},_}} = catch checked([],k),
                {empty,[],k} = sibling([],k), {[h],k} = sibling([h],k),
                {{a,[b],k},[a,b]} = nested({tag,[a,b]},k),
                {other,k} = nested(other,k),
                {'EXIT',{{badmatch,wrong},_}} = catch nested({tag,wrong},k),
                {ok,x} = projected(z,done,[x],bad),
                {error,e} = projected(z,failed,[],[e]),
                {'EXIT',{{badmatch,[]},_}} = catch projected(z,none,[],[]),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_list_match_frame",
            source,
            "5308eb083e10593933b3f5395e34432bb80b2bea4a5eac09655f3c2fda3faaf2"
        );
    }

    private static Task CheckExistingCases()
    {
        VerifyExistingFramelessSiblings();
        VerifyNilDefaultReentry();

        return Task.CompletedTask;
    }

    private static void VerifyExistingFramelessSiblings()
    {
        const string source = """
            -module(entry_arity_sibling_probe).
            -export([list_or_return/2, projected/7]).
            list_or_return([], Context) -> pack(1, Context);
            list_or_return([_|_]=List, Context) -> {List, Context}.
            projected(_, '$end', _, Stack, _, _, _) -> {ok, hd(Stack)};
            projected(_, _, _, _, Error, _, _) -> rejected(Error).
            pack(Kind, Value) -> {Kind, Value}.
            rejected(Value) -> {rejected, Value}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "entry_arity_sibling_probe.erl"));
        object[] instructions = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        string[] atoms = ((IEnumerable)Property(Property(code, "Structure"), "Atoms")).Cast<string>().ToArray();
        Verify("list_or_return", IsNonemptyList);
        Verify("projected", ExactEqualTest);

        void Verify(string name, byte first)
        {
            int info = Array.FindIndex(
                instructions,
                instruction => ReadOpcode(instruction) == FunctionInfo
                    && atoms[(int)(BigInteger)Property(
                        ((IEnumerable)Property(instruction, "Operands")).Cast<object>().ElementAt(1),
                        "Value"
                    )] == name
            );
            byte[] body = instructions.Skip(info + 1).Select(ReadOpcode)
                .TakeWhile(opcode => opcode != FunctionInfo).Where(opcode => opcode is not (Label or Line)).ToArray();
            if (info < 0 || body.Length == 0 || body[0] != first
                || body.Any(opcode => opcode is Allocate or AllocateHeap or Deallocate))
            {
                throw new InvalidOperationException(FramelessSiblingPlacement);
            }
        }

        static byte ReadOpcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");
    }

    private static void VerifyNilDefaultReentry()
    {
        const string source = """
            -module(entry_nil_lc_probe).
            -export([run/2]).
            run(Local, Remote) -> protocol_vsn(Local, Remote).
            protocol_vsn([], Vsns) -> protocol_vsn(["1.0"], Vsns);
            protocol_vsn(Local, Remote) ->
                lists:max([false | [V || V <- Remote, lists:member(V, Local)]]).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "entry_nil_lc_probe.erl"));
        object[] instructions = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        string[] atoms = ((IEnumerable)Property(Property(code, "Structure"), "Atoms")).Cast<string>().ToArray();
        int info = Array.FindIndex(
            instructions,
            instruction => ReadOpcode(instruction) == FunctionInfo
                && atoms[(int)(BigInteger)Property(
                    ((IEnumerable)Property(instruction, "Operands")).Cast<object>().ElementAt(1),
                    "Value"
                )] == "protocol_vsn"
        );
        byte[] body = instructions.Skip(info + 1).Select(ReadOpcode).TakeWhile(opcode => opcode != FunctionInfo)
            .Where(opcode => opcode is not (Label or Line)).ToArray();
        if (info < 0 || body is not [IsNil, Move, TailLocalCall, Allocate, Swap, LocalCall, ..])
        {
            throw new InvalidOperationException(NilDefaultReentry);
        }

        static byte ReadOpcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");
    }

}
