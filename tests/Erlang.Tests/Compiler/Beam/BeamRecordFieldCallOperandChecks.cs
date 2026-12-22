using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamRecordFieldCallOperandChecks
{
    internal const string TestName = "compiler/beam/reuses-a-checked-record-across-projection-and-closure-capture";
    private const string Fixture = "beam_record_field_call_operands.erl";
    private const string WrongProjection = "The two projections did not share the checked record and its bounded call frame.";
    private const string WrongCapture = "The record proof did not distinguish checked captures from arbitrary input.";
    private const string WrongMoves = "The independent tail argument move did not precede the forwarding chain.";
    private const string WrongUpdate = "The checked record update must keep one saved tuple and prepare its call in registers.";

    private const string Source = """
        -module(beam_record_field_call_operands).
        -export([handle/2, unchecked/2, invoke/1, change/2]).
        -record(sample_state, {consumers}).
        -record(sample_event, {name, data}).
        -record(holder, {nodes, pending}).

        handle(Event, State=#sample_state{consumers=Receivers}) ->
            record_call_probe:before(entered),
            record_call_probe:fields(fields, [Event#sample_event.name, Event#sample_event.data]),
            lists:foreach(fun(Receiver) -> deliver(Receiver, Event) end, Receivers),
            {ok,State}.

        deliver({receiver,Target}, Event=#sample_event{}) ->
            record_call_probe:delivered(Target, Event).

        unchecked(Event, Receivers) ->
            lists:foreach(fun(Receiver) -> deliver_unchecked(Receiver, Event) end, Receivers).

        deliver_unchecked({receiver,Target}, Event=#sample_event{}) ->
            record_call_probe:delivered(Target, Event).

        invoke(Value) ->
            record_call_probe:triple(first, second, Value).

        change({forget, Key}, #holder{nodes=Nodes} = State) ->
            State#holder{nodes=lists:keydelete(Key, 1, Nodes)};
        change({retain, Value}, #holder{pending=[_|Rest]} = State) ->
            State#holder{pending=[Value|Rest]};
        change({passthrough, _, _}, State) ->
            State;
        change(_, State) ->
            State.
        """;

    internal static Task Run()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, Fixture));
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        object[] instructions = Items(code, "Instructions").ToArray();
        var handler = Operations("handle");
        var frame = handler.FirstOrDefault(instruction => Opcode(instruction) == Allocate);
        if (frame is null || Value(Operands(frame)[0]) != 2
            || handler.Count(instruction => TestsRecord(instruction, "sample_event")) != 1
            || handler.Count(instruction => Opcode(instruction) == BadRecord) != 1)
        {
            throw new InvalidOperationException(WrongProjection);
        }

        if (Operations("deliver").Any(instruction => TestsRecord(instruction, "sample_event"))
            || !Operations("deliver_unchecked").Any(instruction => TestsRecord(instruction, "sample_event")))
        {
            throw new InvalidOperationException(WrongCapture);
        }

        object[] moves = Operations("invoke").Where(instruction => Opcode(instruction) == Move).ToArray();
        if (moves is not [var separate, var forwarded, var overwritten]
            || !MovesTo(separate, 1) || !MovesTo(forwarded, 2) || !MovesTo(overwritten, 0))
        {
            throw new InvalidOperationException(WrongMoves);
        }

        VerifyCheckedUpdate(code, Operations("change"));
        VerifyPinnedRecordUpdate();

        return Task.CompletedTask;

        bool TestsRecord(object instruction, string tag) => Opcode(instruction) == IsTaggedTuple
            && atoms[Value(Operands(instruction)[3])] == tag;

        object[] Operations(string name)
        {
            int entry = Array.FindIndex(instructions, instruction => Opcode(instruction) == FunctionInfo
                && atoms[Value(Operands(instruction)[1])] == name);

            return entry >= 0
                ? instructions.Skip(entry + 1).TakeWhile(instruction => Opcode(instruction) != FunctionInfo).ToArray()
                : throw new InvalidOperationException(WrongProjection);
        }
    }

    private static void VerifyPinnedRecordUpdate()
    {
        const string module = "xmerl_sax_old_dom";
        const string source = module + ".erl";
        DirectoryInfo temporary = Directory.CreateTempSubdirectory("erlang-record-entry-");
        try
        {
            const string application = "xmerl-2.2.1";
            string library = Path.Combine(temporary.FullName, "lib");
            string directory = Directory.CreateDirectory(Path.Combine(library, application, "src")).FullName;
            foreach (string file in new[] { source, module + ".hrl", "xmerl_internal.hrl" })
            {
                File.WriteAllBytes(Path.Combine(directory, file), BeamModuleEmissionChecks.Read(file));
            }

            string input = Path.Combine(directory, source);
            var profile = OtpWindowsReleaseProfiles.FindForSource(application, Path.GetRelativePath(temporary.FullName, input), input)
                ?? throw new InvalidOperationException(WrongProjection);
            profile = OtpWindowsReleaseProfiles.BindIncludes(
                library,
                application,
                input,
                profile
            );
            object code = Code(CodeGeneration.CompileBeamFile(input, library, buildProfile: profile));
            object function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == "build_dom");
            int start = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");
            var body = Items(code, "Instructions").Skip(start).Take(end - start).ToArray();
            VerifyCheckedUpdate(code, body);
            int begin = Array.FindIndex(body, item => Opcode(item) == Allocate);
            int first = Array.FindIndex(body, begin, item => Opcode(item) == LocalCall);
            int close = Array.FindIndex(body, first, item => Opcode(item) == Allocate);
            int fold = Array.FindIndex(body, close, item => Opcode(item) == LocalCall);
            if (body[begin..first].Count(item => Opcode(item) == GetTupleElement) != 3
                || Value(Operands(body[close])[0]) != 7 || Value(Operands(body[close])[1]) != 8
                || body[close..fold].Count(item => Opcode(item) == GetTupleElement) != 1
                || !body[first..close].Any(item => Opcode(item) == TrimFrame))
            {
                throw new InvalidOperationException("Grouped record fields should be read at their first use, after the structural tests.");
            }
        }
        finally
        {
            temporary.Delete(recursive: true);
        }
    }

    private static void VerifyCheckedUpdate(object code, object[] update)
    {
        object structure = Property(code, "Structure");
        string[] atoms = Items(structure, "Atoms").Cast<string>().ToArray();
        object[] imports = Items(structure, "Imports").ToArray();
        int keyDelete = Array.FindIndex(
            imports,
            item =>
            atoms[(int)Property(item, "ModuleAtomIndex")] == "lists"
            && atoms[(int)Property(item, "FunctionAtomIndex")] == "keydelete"
            && (int)Property(item, "Arity") == 3
        );
        int call = Array.FindIndex(update, instruction => Opcode(instruction) == ExternalCall
            && Value(Operands(instruction)[1]) == keyDelete);
        int allocation = call < 4 ? -1 : Array.FindLastIndex(update, call, instruction => Opcode(instruction) == Allocate);
        if (allocation <= 0 || call + 2 >= update.Length || Value(Operands(update[allocation])[0]) != 1
            || Opcode(update[allocation - 1]) != IsTaggedTuple
            || Opcode(update[allocation + 1]) != Move
            || Opcode(update[allocation + 2]) != GetTupleElement
            || (string)Property(Operands(update[allocation + 2])[2], "Kind") != BeamBinaryHostNames.X
            || Value(Operands(update[allocation + 2])[2]) != 2
            || Opcode(update[call + 2]) != UpdateRecord)
        {
            throw new InvalidOperationException(WrongUpdate);
        }
    }

    private static bool MovesTo(object instruction, int register) =>
        (string)Property(Operands(instruction)[1], "Kind") == BeamBinaryHostNames.X && Value(Operands(instruction)[1]) == register;

    private static int Value(object operand) => (int)(BigInteger)Property(operand, "Value");

    private static object[] Operands(object instruction) => Items(instruction, "Operands").ToArray();

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static IEnumerable<object> Items(object owner, string name) =>
        ((IEnumerable)Property(owner, name)).Cast<object>();
}
