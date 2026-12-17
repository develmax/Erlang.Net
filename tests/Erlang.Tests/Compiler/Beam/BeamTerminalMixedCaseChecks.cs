using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamTerminalMixedCaseChecks
{
    internal const string TestName = "compiler/beam/disjoint-terminal-atom-and-tagged-tuple";
    private const string WrongSelection = "A terminal atom and disjoint tagged tuple must use the successful tuple type proof.";
    private const int TupleType = 1 << 11;
    private const string SourceFile = "terminal_case_probe.erl";
    private const string Source = """
        -module(terminal_case_probe).
        -export([atom_first/1, tuple_first/1, guarded/1, nonterminal/1]).
        atom_first(Input) ->
            case terminal_case_peer:select_value(Input) of
                ok -> ok;
                {error, _} -> terminal_case_peer:cleanup(Input)
            end.
        tuple_first(Input) ->
            case terminal_case_peer:select_value(Input) of
                {error, _} -> terminal_case_peer:cleanup(Input);
                ok -> ok
            end.
        guarded(Input) ->
            case terminal_case_peer:select_value(Input) of
                ok -> ok;
                {error, Data} when is_atom(Data) -> terminal_case_peer:cleanup(Data);
                {error, Fallback} -> {other, Fallback}
            end.
        nonterminal(Input) ->
            Result = case terminal_case_peer:select_value(Input) of ok -> ok; {error, _} -> ignored end,
            {result, Result}.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_terminal_mixed_case).
            -export([probe/0, mixed/1, tuple_first/1, kept/1, guarded/1]).

            mixed(X) -> case id(X) of ok -> ok; {error,R} -> {bad,R} end.
            tuple_first(X) -> case id(X) of {error,R} -> {bad,R}; ok -> ok end.
            kept(X) -> V = case id(X) of ok -> ok; {error,R} -> R end, {X,V}.
            guarded(X) -> case id(X) of {error,R} when is_atom(R) -> R; ok -> ok; _ -> other end.
            id(X) -> X.

            probe() ->
                ok = mixed(ok), {bad,y} = mixed({error,y}),
                ok = tuple_first(ok), {bad,y} = tuple_first({error,y}),
                {{error,x},x} = kept({error,x}),
                y = guarded({error,y}), other = guarded({error,1}),
                {'EXIT',{{case_clause,{error}},_}} = catch mixed({error}),
                {'EXIT',{{case_clause,invalid},_}} = catch tuple_first(invalid),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_mixed_case",
            source,
            "5444871cb8c8d8a3e29ff3ade5bb317c182d90703d2e41c13652154e98f4a804"
        );
    }

    private static Task CheckExistingCases()
    {
        byte[] beam = BeamCompilerOracle.CompileAndCompare(Source, SourceFile);
        byte[] withoutSsa = BeamAdjacentNumericResultChecks.Compile(
            Source.Replace("-export(", "-compile(no_ssa_opt).\n-export(", StringComparison.Ordinal),
            disabled: true
        );
        Check(beam, expectSpecialization: true);
        Check(withoutSsa, expectSpecialization: false);

        return Task.CompletedTask;
    }

    private static void Check(byte[] beam, bool expectSpecialization)
    {
        object code = Code(beam);
        object structure = Property(code, "Structure");
        object table = Call(Type("BeamTypeTableReader"), "Read", structure);
        object[] types = ((IEnumerable)Property(table, "Entries")).Cast<object>().ToArray();
        string[] atoms = ((IEnumerable)Property(structure, "Atoms")).Cast<string>().ToArray();
        object[] instructions = ((IEnumerable)Property(code, "Instructions")).Cast<object>().ToArray();
        int[] entries = Enumerable.Range(0, instructions.Length)
            .Where(index => Opcode(instructions[index]) == FunctionInfo).ToArray();

        AssertSpecialized("atom_first", expectSpecialization);
        AssertSpecialized("tuple_first", expectSpecialization);
        AssertSpecialized("guarded", expectSpecialization);
        AssertSpecialized("nonterminal", expectSpecialization);

        void AssertSpecialized(string function, bool expected)
        {
            int match = Array.FindIndex(entries, entry => atoms[(int)(BigInteger)Property(Operand(instructions[entry], 1), "Value")] == function);
            object[] body = instructions[entries[match]..entries[match + 1]];
            int tuple = Array.FindIndex(body, operation => Opcode(operation) == IsTuple);
            bool selected = tuple >= 0 && tuple + 1 < body.Length && Opcode(body[tuple + 1]) == IsTaggedTuple
                && Property(Operand(body[tuple + 1], 1), "TypeIndex") is int index
                && (int)Property(types[index], "TypeUnion") == TupleType;
            if (selected != expected || !body.Any(operation => Opcode(operation) == CaseEnd))
            {
                throw new InvalidOperationException(WrongSelection);
            }
        }
    }

    private static object Operand(object instruction, int position) =>
        ((IEnumerable)Property(instruction, "Operands")).Cast<object>().ElementAt(position);

    private static byte Opcode(object instruction) =>
        (byte)Property(Property(instruction, "Definition"), "Opcode");
}
