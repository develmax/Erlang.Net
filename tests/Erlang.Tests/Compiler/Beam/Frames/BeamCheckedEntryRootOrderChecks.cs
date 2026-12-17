using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCheckedEntryRootOrderChecks
{
    internal const string TestName = "compiler/beam/orders-checked-entry-frame-roots-and-delays-call-result-copies";
    private const string Module = "checked_root_order_fixture";
    private const string Fixture = Module + ".erl";
    private const int ProjectedField = 2;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_checked_entry_root_order).
            -export([probe/0, unary/1, binary/1, mark/1, denied/1]).
            -record(payload,{entry,next,saved}).

            unary(P) ->
                V = id(P#payload.entry),
                mark(P#payload.next),
                case V of ok -> {V,P#payload.saved}; {error,_} -> V end.
            binary(P) ->
                V = id(P#payload.entry),
                Next = save(marker,P#payload.next),
                Last = mark(Next),
                {V,Last,P#payload.saved}.
            denied(P) ->
                V = id(P#payload.entry),
                case V of no -> no; yes -> mark(P#payload.next) end.
            id(X) -> X.
            save(K,V) -> {K,V}.
            mark(X) -> put(seen,X), X.

            probe() ->
                {ok,retained} = unary({payload,ok,next,retained}), next = get(seen),
                {error,bad} = unary({payload,{error,bad},step,k}), step = get(seen),
                {x,{marker,y},z} = binary({payload,x,y,z}), {marker,y} = erase(seen),
                no = denied({payload,no,unused,k}), undefined = get(seen),
                {'EXIT',{{badrecord,bad},_}} = catch unary(bad),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_entry_root_order",
            source,
            "7fafc083ec5b2e50fd60c3c3bdd4312e11561b40cbc61b210ab3cf23a348dab6"
        );
    }

    private static Task CheckExistingCases()
    {
        var assembly = typeof(BeamCheckedEntryRootOrderChecks).Assembly;
        string name = assembly.GetManifestResourceNames()
            .Single(resource => resource.EndsWith("." + Fixture, StringComparison.Ordinal));
        using Stream input = assembly.GetManifestResourceStream(name)!;
        using var source = new StreamReader(input);
        object code = Code(CodeGeneration.CompileBeamModule(source.ReadToEnd(), Fixture));
        CheckCompiledCall(code, "unary", 1);
        CheckCompiledCall(code, "binary", 2);

        return Task.CompletedTask;
    }

    private static void CheckCompiledCall(object code, string function, int arity)
    {
        object entry = Children(code, "Functions").Single(item => (string)Property(item, "Name") == function);
        int start = (int)Property(entry, "FirstInstructionIndex");
        int end = (int)Property(entry, "EndInstructionIndex");
        object[] body = Children(code, "Instructions")[start..end].Where(item => Opcode(item) != Line).ToArray();
        int allocation = Array.FindIndex(body, instruction => Opcode(instruction) == Allocate);
        int producer = Array.FindIndex(body, instruction => Opcode(instruction) == ExternalCall);
        if (allocation < 1 || producer <= allocation + 2 || producer + 4 >= body.Length
            || Opcode(body[allocation - 1]) != IsTaggedTuple)
        {
            throw new InvalidOperationException(BeamCheckedEntryRootOrderDiagnostics.RootPermutation);
        }

        int width = (int)Value(Operands(body[allocation])[0]);
        // The emitter can reserve another slot for a later result. The checked
        // carrier and immediate saved result are the first two definitions.
        int carrierSlot = width - 1;
        int savedResultSlot = carrierSlot - 1;
        if (width < 2
            || !InitializesFutureRoots(body[allocation + 1], carrierSlot)
            || !IsMove(body[allocation + 2], ("x", 0), ("y", carrierSlot)))
        {
            throw new InvalidOperationException(BeamCheckedEntryRootOrderDiagnostics.RootPermutation);
        }

        object projection = body[producer + 1];
        if (Opcode(projection) != GetTupleElement
            || Operands(projection) is not [var carrier, var field, var output]
            || !IsRegister(carrier, "y", carrierSlot) || Value(field) != ProjectedField
            || !IsRegister(output, "x", 1)
            || !IsMove(body[producer + 2], ("x", 0), ("y", savedResultSlot))
            || Opcode(body[producer + 4]) != ExternalCall
            || Value(Operands(body[producer + 4])[0]) != arity
            || (arity == 1
                ? !IsMove(body[producer + 3], ("x", 1), ("x", 0))
                : !IsMove(body[producer + 3], ("atom", null), ("x", 0))))
        {
            throw new InvalidOperationException(BeamCheckedEntryRootOrderDiagnostics.DelayedCopy);
        }
    }

    private static bool InitializesFutureRoots(object instruction, int carrierSlot)
    {
        object[] operands = Operands(instruction);

        return Opcode(instruction) == InitYRegisters
            && operands.Length == carrierSlot + 1 && Value(operands[0]) == carrierSlot
            && operands.Skip(1).Select((slot, index) => IsRegister(slot, "y", index)).All(valid => valid);
    }

    private static bool IsMove(
        object instruction,
        (string Kind, int? Value) source,
        (string Kind, int Value) destination
    ) =>
        Opcode(instruction) == Move && Operands(instruction) is [var from, var to]
        && (string)Property(from, "Kind") == source.Kind && (!source.Value.HasValue || Value(from) == source.Value.Value)
        && IsRegister(to, destination.Kind, destination.Value);

    private static bool IsRegister(object operand, string kind, int value) =>
        (string)Property(operand, "Kind") == kind && Value(operand) == value;

    private static object[] Children(object owner, string name) =>
        ((IEnumerable)Property(owner, name)).Cast<object>().ToArray();

    private static object[] Operands(object instruction) => Children(instruction, "Operands");

    private static BigInteger Value(object operand) => (BigInteger)Property(operand, "Value");

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

}
