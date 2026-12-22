using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamInheritedResultCaseChecks
{
    internal const string TestName = "compiler/beam/plans-nested-result-in-inherited-frame";
    private const string Fixture = "beam_inherited_result_case_probe.erl";
    private const string WrongSchedule = "The nested result must keep its checked payload in X while the caller frame stays open.";
    private const string WrongResult = "The nested result changed the branch result or the malformed case reason.";
    private const string Source = """
        -module(beam_inherited_result_case_probe).
        %% compile options
        -export([run/3]).
        run(Primary, Backup, Saved) ->
            case first(Primary, Saved) of
                {value, {_, Value}} -> {hit, Value};
                false ->
                    case second(Backup, Saved) of
                        {value, {_, PairValue}} -> {hit, PairValue};
                        false -> last(Saved)
                    end
            end.
        first(Input, _) -> Input.
        second({backup, Input}, _) -> Input;
        second(Input, _) -> Input.
        last(Saved) -> {fallback, Saved}.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_inherited_result_case).
            -export([probe/0, select/3, nested/3]).

            select(A,B,C) ->
                case keep(A) of
                    {ok,{_,X}} -> {one,X};
                    false -> case keep(B) of {ok,{_,Y}} -> {two,Y}; false -> {last,C} end
                end.
            nested(A,B,C) -> try select(A,B,C) catch error:{case_clause,V} -> {bad,V,C} end.
            keep(X) -> X.

            probe() ->
                {one,x} = select({ok,{a,x}},false,c),
                {two,y} = select(false,{ok,{b,y}},c),
                {last,c} = select(false,false,c),
                {bad,{ok,1},c} = nested({ok,1},false,c),
                {bad,{ok,2},c} = nested(false,{ok,2},c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_inherited_result_case",
            source,
            "6c6e04f81401d6c035e6f1d4f9eb4bd678e2b9f92b5ae1e944e250410739ed48"
        );
    }

    private static async Task CheckExistingCases()
    {
        byte[] image = BeamCompilerOracle.CompileAndCompare(Source, Fixture);
        var optionsInput = Source.Replace("%% compile options", "-compile(no_ssa_opt).", StringComparison.Ordinal);
        var unoptimized = new Parser(optionsInput).ParseModule();
        byte[] disabled = BeamCompilerOracle.CompileAndCompare(optionsInput, Fixture);
        if (!unoptimized.HasOtherCompileOptions || !HasInheritedCheckedPair(image) || HasInheritedCheckedPair(disabled))
        {
            throw new InvalidOperationException(WrongSchedule);
        }

        var generated = BeamModule.Prepare(image);
        var control = BeamModule.Prepare(disabled);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term no = Term.A("false");
            Term saved = Term.A("saved");
            Term value = Term.A("wanted");
            Term found = Term.Tuple(Term.A("value"), Term.Tuple(Term.I(9), value));
            Term hit = Term.Tuple(Term.A("hit"), value);
            Term fallback = Term.Tuple(Term.A("fallback"), saved);
            Term malformed = Term.Tuple(Term.A("value"), Term.I(7));
            foreach (BeamModule module in new[] { generated, control })
            {
                if (!(await module.Invoke(
                    context,
                    "run",
                    found,
                    malformed,
                    saved
                )).Equals(hit) || !(await module.Invoke(
                    context,
                    "run",
                    no,
                    Term.Tuple(Term.A("backup"), found),
                    saved
                )).Equals(hit) || !(await module.Invoke(
                    context,
                    "run",
                    no,
                    no,
                    saved
                )).Equals(fallback))
                {
                    throw new InvalidOperationException(WrongResult);
                }

                try
                {
                    _ = await module.Invoke(
                        context,
                        "run",
                        no,
                        malformed,
                        saved
                    );
                }
                catch (ErlangException error) when (error.Reason.Equals(Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), malformed)))
                {
                    continue;
                }

                throw new InvalidOperationException(WrongResult);
            }

            return Nil.Value;
        });
    }

    private static bool HasInheritedCheckedPair(byte[] image)
    {
        object code = Code(image);
        string?[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string?>().ToArray();
        object instructions = Property(code, "Instructions");
        object[] all = ((IEnumerable)instructions).Cast<object>().ToArray();
        int run = FunctionIndex("run");
        int first = FunctionIndex("first");
        int second = FunctionIndex("second");
        if (run < 0 || first < 0 || second < 0 || first + 1 >= all.Length || second + 1 >= all.Length
            || Opcode(all[first + 1]) != Label || Opcode(all[second + 1]) != Label)
        {
            return false;
        }

        var firstEntry = Value(Items(all[first + 1], "Operands")[0]);
        var secondEntry = Value(Items(all[second + 1], "Operands")[0]);
        int start = run + 1;
        int end = Array.FindIndex(all, start, instruction => Opcode(instruction) == FunctionInfo);
        if (end < 0 || Opcode(all[start]) != Label)
        {
            return false;
        }

        int firstCall = Array.FindIndex(
            all,
            start,
            end - start,
            instruction => IsCall(instruction, firstEntry)
        );
        int secondCall = Array.FindIndex(
            all,
            start,
            end - start,
            instruction => IsCall(instruction, secondEntry)
        );
        int allocation = Array.FindIndex(
            all,
            start,
            end - start,
            instruction => Opcode(instruction) is Allocate or AllocateHeap
        );
        if (allocation < start || firstCall <= allocation || secondCall <= firstCall + 1
            || Value(Items(all[allocation], "Operands")[0]) != 2
            || Opcode(all[firstCall + 1]) != IsTuple
            || all[(allocation + 1)..firstCall].Any(ChangesFrame))
        {
            return false;
        }

        // The first successful arm returns after deallocating. The failure edge
        // bypasses it and both saved entries are read in the inherited frame.
        var alternate = Value(Items(all[firstCall + 1], "Operands")[0]);
        int alternateEntry = Array.FindIndex(
            all,
            firstCall + 2,
            secondCall - firstCall - 2,
            instruction => Opcode(instruction) == Label && Value(Items(instruction, "Operands")[0]) == alternate
        );
        if (alternateEntry < firstCall + 4 || Opcode(all[alternateEntry - 1]) != Return
            || Opcode(all[alternateEntry - 2]) != Deallocate || Value(Items(all[alternateEntry - 2], "Operands")[0]) != 2)
        {
            return false;
        }

        object[] retry = all[(alternateEntry + 1)..secondCall];
        if (retry.Any(ChangesFrame) || !retry.Any(instruction => Restores(instruction, 0, 1))
            || !retry.Any(instruction => Restores(instruction, 1, 0)))
        {
            return false;
        }

        object[] body = all[start..end].Where(instruction => Opcode(instruction) != Line).ToArray();
        int selector = Array.FindIndex(body, instruction => IsCall(instruction, secondEntry));
        if (selector < 0 || selector + 6 >= body.Length)
        {
            return false;
        }

        // Bind the checked region to the second selector call, not to a
        // preceding tuple case or a later function sharing the same layout.
        if (Opcode(body[selector + 1]) != IsTuple || Opcode(body[selector + 2]) != IsTaggedTuple
            || Opcode(body[selector + 3]) != GetTupleElement
            || Items(body[selector + 3], "Operands") is not [var outer, var offset, var pair]
            || !IsX(outer, 0) || !IsX(pair, 1) || Value(offset) != 1
            || Opcode(body[selector + 4]) != IsTuple || Opcode(body[selector + 5]) != TestArity)
        {
            return false;
        }

        var failure = Value(Items(body[selector + 2], "Operands")[0]);
        if (failure != Value(Items(body[selector + 4], "Operands")[0])
            || failure != Value(Items(body[selector + 5], "Operands")[0]))
        {
            return false;
        }

        int projection = selector + 6;
        if (Opcode(body[projection]) == TestHeap)
        {
            projection++;
        }

        int rejected = Array.FindIndex(body, instruction => Opcode(instruction) == Label
            && Value(Items(instruction, "Operands")[0]) == failure);

        return projection < body.Length && rejected >= 0 && rejected + 1 < body.Length
            && Opcode(body[projection]) == GetTupleElement
            && Items(body[projection], "Operands") is [var source, var payload, var result]
            && IsX(source, 1) && IsX(result, 0) && Value(payload) == 1
            && Opcode(body[rejected + 1]) == CaseEnd && IsX(Items(body[rejected + 1], "Operands")[0], 0);

        static bool ChangesFrame(object instruction) => Opcode(instruction) is Allocate or AllocateHeap or Deallocate;

        static bool Restores(object instruction, int slot, int register) =>
            Opcode(instruction) == Move && Items(instruction, "Operands") is [var from, var to]
            && Property(from, "Kind") is "y" && Value(from) == slot && IsX(to, register);

        static bool IsCall(object instruction, BigInteger entry) => Opcode(instruction) == LocalCall
            && Value(Items(instruction, "Operands")[1]) == entry;

        int FunctionIndex(string name)
        {
            return Array.FindIndex(all, instruction => Opcode(instruction) == FunctionInfo
                && atoms[(int)Value(Items(instruction, "Operands")[1])] == name);
        }
    }

    private static bool IsX(object operand, int index) => Property(operand, "Kind") is "x" && Value(operand) == index;

    private static BigInteger Value(object operand) => (BigInteger)Property(operand, "Value");

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static object[] Items(object owner, string field) => ((IEnumerable)Property(owner, field)).Cast<object>().ToArray();
}
