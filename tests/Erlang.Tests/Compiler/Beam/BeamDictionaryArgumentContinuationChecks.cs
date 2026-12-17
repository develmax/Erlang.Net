using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamDictionaryArgumentContinuationChecks
{
    internal const string TestName = "compiler/beam/dictionary-argument-continuation";
    private const string Spill = "Keep the dictionary value in X0 through pure list construction.";
    private const string Reordered = "Preserve the dictionary value observed before the effectful argument.";

    private const string Source = """
        -module(snmp_call_root_probe).
        -export([pure/2, effect/2, branched/3, observe/5, touch/1, consume/2]).
        -record(state, {id}).
        pure(#state{id=Id}, Key) ->
            ?MODULE:observe(get(verbosity), trace, probe, message, [Id,Key]),
            ?MODULE:consume(Id, Key).
        effect(#state{id=Id}, Key) ->
            ?MODULE:observe(get(verbosity), trace, probe, message, [?MODULE:touch(Id),Key]),
            ?MODULE:consume(Id, Key).
        branched(#state{id=Id}, Key, pure) ->
            ?MODULE:observe(get(verbosity), trace, probe, message, [Id,Key]),
            ?MODULE:consume(Id, Key);
        branched(#state{id=Id}, Key, effect) ->
            ?MODULE:observe(get(verbosity), trace, probe, message, [?MODULE:touch(Id),Key]),
            ?MODULE:consume(Id, Key).

        observe(Mode, _Level, _Device, _Text, Inputs) ->
            put(observed,{Mode,get(verbosity),Inputs}), ok.
        touch(Id) -> put(verbosity,changed), Id.
        consume(Id, Key) -> {Id,Key,get(observed)}.
        """;

    internal static async Task Run()
    {
        CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_dictionary_argument_continuation).
            -export([probe/0, pure/2, changed/2, branch/3, order/2]).

            pure(K,V) -> see(get(K),[V]).
            changed(K,V) -> see(get(K),[put(K,V)]).
            branch(K,B,V) -> see(get(K),case B of yes -> [V]; no -> [put(K,V)] end).
            order(K,V) -> see(put(K,V),[get(K)]).
            see(A,B) -> {A,B}.

            probe() ->
                undefined = put(k,old),
                {old,[new]} = pure(k,new),
                {old,[old]} = changed(k,new),
                {new,[test]} = branch(k,yes,test),
                {new,[new]} = branch(k,no,test),
                {test,[next]} = order(k,next),
                next = erase(k),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_dictionary_argument_continuation",
            source,
            "1c86332cab91483ba48e88f56225eecd747843df6aa24a9ef045f101c34ae960"
        );
    }

    private static void CheckExistingCases()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, "snmp_call_root_probe.erl"));
        object[] instructions = Items(code, "Instructions");
        object[] functions = Items(code, "Functions");
        object[] pure = Body("pure");
        int getter = Array.FindIndex(pure, instruction => Opcode(instruction) == BifOne);
        int call = Array.FindIndex(pure, instruction => Opcode(instruction) == ExternalCall);
        object? allocation = pure.FirstOrDefault(instruction => Opcode(instruction) == AllocateHeap);
        if (allocation is null || !Items(allocation, "Operands").Select(Number).SequenceEqual([2, 4, 2])
            || getter < 0 || getter >= call || !IsRegister(Items(pure[getter], "Operands")[^1], "x", 0)
            || !pure[(getter + 1)..call].Any(instruction => Opcode(instruction) == PutList)
            || pure[(getter + 1)..call].Any(SavesX0))
        {
            throw new InvalidOperationException(Spill);
        }

        object[] effect = Body("effect");
        int lookup = Array.FindIndex(effect, instruction => Opcode(instruction) == BifOne);
        int mutation = Array.FindIndex(effect, instruction => Opcode(instruction) == ExternalCall);
        if (lookup < 0 || lookup >= mutation
            || ((string)Property(Items(effect[lookup], "Operands")[^1], "Kind") != "y"
                && !effect[(lookup + 1)..mutation].Any(SavesX0)))
        {
            throw new InvalidOperationException(Reordered);
        }

        object[] branched = Body("branched");
        int[] lookups = Enumerable.Range(0, branched.Length).Where(index => Opcode(branched[index]) == BifOne).ToArray();
        if (lookups is not [var pureLookup, var effectLookup])
        {
            throw new InvalidOperationException(Spill);
        }

        int pureCall = Array.FindIndex(branched, pureLookup + 1, instruction => Opcode(instruction) == ExternalCall);
        int effectCall = Array.FindIndex(branched, effectLookup + 1, instruction => Opcode(instruction) == ExternalCall);
        if (pureCall < 0 || !IsRegister(Items(branched[pureLookup], "Operands")[^1], "x", 0)
            || !branched[(pureLookup + 1)..pureCall].Any(instruction => Opcode(instruction) == PutList)
            || branched[(pureLookup + 1)..pureCall].Any(SavesX0)
            || branched[(pureLookup + 1)..pureCall].Any(instruction => Opcode(instruction) == TestHeap
                && Number(Items(instruction, "Operands")[^1]) < 1))
        {
            throw new InvalidOperationException(Spill);
        }

        if (effectCall < 0 || (string)Property(Items(branched[effectLookup], "Operands")[^1], "Kind") != "y"
            && !branched[(effectLookup + 1)..effectCall].Any(SavesX0))
        {
            throw new InvalidOperationException(Reordered);
        }

        object[] Body(string name)
        {
            object function = functions.Single(candidate => (string)Property(candidate, "Name") == name);
            int start = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return instructions[start..end];
        }
    }

    private static bool SavesX0(object instruction) => Opcode(instruction) == Move
        && Items(instruction, "Operands") is [var source, var destination]
        && IsRegister(source, "x", 0) && (string)Property(destination, "Kind") == "y";

    private static bool IsRegister(object operand, string kind, int number) =>
        (string)Property(operand, "Kind") == kind && Number(operand) == number;

    private static int Number(object operand) => (int)(BigInteger)Property(operand, "Value");

    private static object[] Items(object owner, string property) =>
        ((IEnumerable)Property(owner, property)).Cast<object>().ToArray();

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");
}
