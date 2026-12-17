using System.Collections;
using System.Numerics;
using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamNestedSavedRecordChecks
{
    internal const string TestName = "compiler/beam/retains-checked-saved-records-through-local-flow";
    private const string Fixture = "beam_nested_saved_record_probe.erl";
    private const string WrongShape = "The checked record must retain its shape only on proven paths.";
    private const string WrongValue = "The nested record proof changed the field or the rejected record.";
    private const string Source = """
        -module(beam_nested_saved_record_probe).
        -export([read/2, read_siblings/2]).
        -record(entry, {payload}).

        read(Value, Flag) ->
            case keep(Value) of
                {ok, #entry{} = Record} ->
                    case choose(Flag) of
                        ready -> Record#entry.payload;
                        skipped -> skipped
                    end;
                Other -> Other
            end.

        read_siblings(Value, Flag) ->
            case keep(Value) of
                {ok, #entry{} = Record} ->
                    case choose(Flag) of
                        ready -> Record#entry.payload;
                        skipped -> skipped
                    end;
                {other, Record} -> Record#entry.payload;
                Other -> Other
            end.

        keep(Value) -> Value.
        choose(run) -> ready;
        choose(_) -> skipped.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_nested_saved_record).
            -export([probe/0, known/2, other/2]).
            -record(item,{payload}).

            known(Input,Flag) ->
                case keep(Input) of
                    {ok,#item{}=V} -> touch(Flag), V#item.payload;
                    _ -> unknown
                end.
            other({ok,X},Flag) ->
                Value = case Flag of true -> #item{payload=ok}; false -> X end,
                touch(Flag), Value#item.payload.
            keep(X) -> X.
            touch(X) -> put(seen,X).

            probe() ->
                a = known({ok,{item,a}},true),
                true = get(seen),
                unknown = known({ok,{other,a}},false),
                true = get(seen),
                ok = other({ok,invalid},true),
                x = other({ok,{item,x}},false),
                {'EXIT',{{badrecord,invalid},_}} = catch other({ok,invalid},false),
                false = erase(seen),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_nested_saved_record",
            source,
            "57571b7314756282f201db8ec79116ba82e5b8450f331c1828b4d2ec0a171368"
        );
    }

    private static async Task CheckExistingCases()
    {
        byte[] image = CodeGeneration.CompileBeamModule(Source, Fixture);
        if (CountTagTests(image, "read") != 1 || CountTagTests(image, "read_siblings") < 2)
        {
            throw new InvalidOperationException(WrongShape);
        }

        BeamModule module = BeamModule.Prepare(image, new BeamDependencySelection([]));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term payload = Term.I(21);
            Term record = Term.Tuple(Term.A("entry"), payload);
            Term input = Term.Tuple(Term.A("ok"), record);
            Term run = Term.A("run");
            Term invalid = Term.A("invalid");
            Term unmatched = Term.Tuple(Term.A("ok"), invalid);
            Term badRecord = Term.Tuple(Term.A("other"), invalid);
            if (!payload.Equals(await module.Invoke(
                context,
                "read",
                input,
                run
            ))
                || !Term.A("skipped").Equals(await module.Invoke(
                    context,
                    "read",
                    input,
                    Term.A("skip")
                ))
                || !unmatched.Equals(await module.Invoke(
                    context,
                    "read",
                    unmatched,
                    run
                ))
                || !payload.Equals(await module.Invoke(
                    context,
                    "read_siblings",
                    Term.Tuple(Term.A("other"), record),
                    run
                )))
            {
                throw new InvalidOperationException(WrongValue);
            }

            try
            {
                await module.Invoke(
                    context,
                    "read_siblings",
                    badRecord,
                    run
                );
            }
            catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error
                && error.Reason.Equals(Term.Tuple(Term.A("badrecord"), invalid)))
            {
                return Nil.Value;
            }

            throw new InvalidOperationException(WrongValue);
        });
    }

    private static int CountTagTests(byte[] image, string function)
    {
        object code = Code(image);
        object[] instructions = Items(code, "Instructions").ToArray();
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        int entry = Array.FindIndex(
            instructions,
            instruction => Opcode(instruction) == FunctionInfo && Name(Items(instruction, "Operands").ElementAt(1)) == function
        );
        if (entry < 0)
        {
            throw new InvalidOperationException(WrongShape);
        }

        return instructions.Skip(entry + 1)
            .TakeWhile(instruction => Opcode(instruction) != FunctionInfo)
            .Count(instruction => Opcode(instruction) == IsTaggedTuple
                && Name(Items(instruction, "Operands").ElementAt(3)) == "entry");

        string Name(object operand) => atoms[(int)(BigInteger)Property(operand, "Value")];
    }

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static IEnumerable<object> Items(object owner, string name) =>
        ((IEnumerable)Property(owner, name)).Cast<object>();
}
