using System.Collections;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamZeroSelectiveTimeoutChecks
{
    internal const string TestName = "compiler/beam/emits-immediate-selective-timeout";
    private const string IncorrectWait = "The selective receive did not preserve its timeout and scan instructions.";
    private const string IncorrectQueue = "The immediate timeout changed the mailbox scan or retained message order.";
    private const string Source = """
        -module(beam_zero_selective_timeout).
        -export([poll/1, positive/1, dynamic/2, pause/1, computed_delay/1, computed_scan/2]).

        poll(Key) ->
            receive
                {packet, Key, Value} -> Value
            after 0 ->
                expired
            end.

        positive(Key) ->
            receive
                {packet, Key, Value} -> Value
            after 7 ->
                expired
            end.

        dynamic(Key, Milliseconds) ->
            receive
                {packet, Key, Value} -> Value
            after Milliseconds ->
                expired
            end.

        pause(Milliseconds) ->
            receive after Milliseconds -> discarded end,
            done.

        computed_delay(Milliseconds) ->
            receive after Milliseconds + 1 -> discarded end,
            done.

        computed_scan(Key, Milliseconds) ->
            receive
                {packet, Key, Value} -> Value
            after Milliseconds + 1 ->
                expired
            end.
        """;

    internal static async Task Run()
    {
        byte[] image = CodeGeneration.CompileBeamModule(Source, "beam_zero_selective_timeout.erl");
        object code = Code(image);
        RequireWait(code, "poll", false);
        RequireWait(code, "positive", true);
        RequireWait(code, "dynamic", true);
        RequireTimeoutOperand(code, "computed_delay", "x");
        RequireTimeoutOperand(code, "computed_scan", "y");
        byte[] pause = ReadOpcodes(code, "pause");
        int timeout = Array.IndexOf(pause, ReceiveTimeout);
        if (!pause.Contains(WaitTimeout) || timeout < 0 || pause.Skip(timeout + 1).Count(opcode => opcode == Move) != 1)
        {
            throw new InvalidOperationException(IncorrectWait);
        }

        BeamModule beam = BeamModule.Prepare(image);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term key = Term.A("wanted");
            Term other = Term.Tuple(Term.A("packet"), Term.A("wrong"), Term.I(1));
            context.Mailbox.Send(other);
            Term expired = await beam.Invoke(context, "poll", key);
            Term paused = await beam.Invoke(context, "pause", Term.I(1));
            Term computed = await beam.Invoke(context, "computed_delay", Term.I(0));
            context.Mailbox.Send(Term.Tuple(Term.A("packet"), key, Term.I(2)));
            Term accepted = await beam.Invoke(context, "poll", key);
            Term? retained = await context.ReceiveAsync(value => value, TimeSpan.Zero);
            if (!expired.Equals(Term.A("expired")) || !paused.Equals(Term.A("done"))
                || !computed.Equals(Term.A("done")) || !accepted.Equals(Term.I(2)) || !other.Equals(retained)
                || await context.ReceiveAsync(value => value, TimeSpan.Zero) is not null)
            {
                throw new InvalidOperationException(IncorrectQueue);
            }

            try
            {
                await beam.Invoke(context, "computed_delay", key);
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A("badarith")))
            {
                return Nil.Value;
            }

            throw new InvalidOperationException(IncorrectWait);
        });
    }

    private static void RequireWait(object code, string name, bool timedWait)
    {
        byte[] opcodes = ReadOpcodes(code, name);
        if (!opcodes.Contains(LoopReceive) || !opcodes.Contains(ReceiveTimeout) || opcodes.Contains(WaitTimeout) != timedWait)
        {
            throw new InvalidOperationException(IncorrectWait);
        }
    }

    private static void RequireTimeoutOperand(object code, string name, string expected)
    {
        object wait = ReadInstructions(code, name).Single(instruction =>
            (byte)Property(Property(instruction, "Definition"), "Opcode") == WaitTimeout);
        var operands = (IEnumerable)Property(wait, "Operands");
        if ((string)Property(operands.Cast<object>().Last(), "Kind") != expected)
        {
            throw new InvalidOperationException(IncorrectWait);
        }
    }

    private static byte[] ReadOpcodes(object code, string name) => ReadInstructions(code, name)
        .Select(instruction => (byte)Property(Property(instruction, "Definition"), "Opcode")).ToArray();

    private static IEnumerable<object> ReadInstructions(object code, string name)
    {
        var functions = (IEnumerable)Property(code, "Functions");
        object function = functions.Cast<object>().Single(item => (string)Property(item, "Name") == name);
        int first = (int)Property(function, "FirstInstructionIndex");
        int end = (int)Property(function, "EndInstructionIndex");
        var instructions = (IEnumerable)Property(code, "Instructions");

        return instructions.Cast<object>().Skip(first).Take(end - first);
    }
}
