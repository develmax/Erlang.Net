using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamSharedReceiveTailChecks
{
    internal const string TestName = "compiler/beam/shares-accepted-receive-tails-across-tuple-arities";
    private const string BrokenDispatch = "Expected one accepted receive tail after both tagged arities, with matching fields only.";
    private const string BrokenContinuationLayout = "Expected successful receives before all retry and wait blocks.";
    private const string BrokenEffectLayout = "Expected the checked cons frame before extraction and a reserved monitor marker.";
    private const string BrokenCheckedTail = "Expected the receive tail to extract both fields after consuming the message.";
    private const string BrokenCallOrder = "Expected the frame load to precede forwarding the call result.";
    private const string BrokenTaggedLoop = "Expected a shared receive dispatch and a zero-width terminal frame.";
    private const string BrokenQueue = "The receive changed an accepted result, an unmatched message or its mailbox order.";
    private const string Source = """
        -module(beam_shared_receive_tail).
        -export([drain/1, guarded/1, payload/1, repeated/1, receive_chain/2, monitor_list/1, send_list/2, receive_after_call/1, after_closure/3]).
        -export([tagged_loop/2]).

        drain(Key) ->
            receive
                {packet, Key, _Ignored} -> drain(Key);
                {stopped, Key} -> drain(Key);
                {failed, Key} -> drain(Key)
            after 0 ->
                drained
            end.

        guarded(Key) ->
            receive
                {packet, Key, Data} when Data =:= wanted -> guarded(Key);
                {stopped, Key} -> guarded(Key);
                {failed, Key} -> guarded(Key)
            after 0 ->
                guarded_timeout
            end.

        payload(Key) ->
            receive
                {packet, Key, Data} -> Data;
                {stopped, Key} -> payload(Key);
                {failed, Key} -> payload(Key)
            after 0 ->
                payload_timeout
            end.

        repeated(Key) ->
            receive
                {packet, Key, _Same, _Same} -> repeated(Key);
                {stopped, Key} -> repeated(Key);
                {failed, Key} -> repeated(Key)
            after 0 ->
                repeated_timeout
            end.

        receive_chain(Reference, Observer) ->
            receive {begin_step, Reference} -> erlang:send(Observer, began) end,
            receive
                {end_step, Reference} ->
                    notify(Observer, Reference),
                    receive {result, Reference, Result} -> Result end
            end.

        notify(Observer, _Reference) -> erlang:send(Observer, ended).

        monitor_list([Pid|Rest]) ->
            Ref = erlang:monitor(process, Pid),
            receive
                {'DOWN', Ref, process, Pid, _} -> monitor_list(Rest)
            end;
        monitor_list([]) -> ok.

        send_list([Pid|Rest], Msg) ->
            Pid ! Msg,
            send_list(Rest, Msg);
        send_list([], _) -> ok.

        receive_after_call(Input) ->
            case beam_receive_probe_support:select(Input) of
                {ready, Resource} ->
                    receive {take, Ticket} -> receive_value(Ticket, Resource) end;
                Failure ->
                    exit(Failure)
            end.

        receive_value(Ticket, Resource) -> {Ticket, Resource}.

        after_closure(First, Second, Third) ->
            Pid = spawn(fun dormant/0),
            beam_receive_probe_support:dispatch(First, Pid, Second, Third).

        dormant() -> ok.

        tagged_loop(Key, Observer) ->
            receive
                {packet, _, _} = Message ->
                    report(Observer, reported, [Message]),
                    tagged_loop(Key, Observer);
                {stopped, Key, _} ->
                    done(Observer),
                    exit(stopped)
            end.

        report(Observer, Tag, [Message]) -> Observer ! {Tag, Message}.
        done(Observer) -> Observer ! closed.
        """;

    internal static async Task Run()
    {
        byte[] image = CodeGeneration.CompileBeamModule(Source, "beam_shared_receive_tail.erl");
        RequireSharedDispatch(Code(image));
        RequireOrderedContinuation(Code(image));
        RequireConsEffectFrames(Code(image));
        RequireCheckedReceiveTail(Code(image));
        RequireClosureCallOrder(Code(image));
        RequireTaggedLoop(Code(image));

        BeamModule beam = BeamModule.Prepare(image);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term key = Term.I(1);
            Term otherTag = Term.Tuple(Term.A("other"), key);
            Term otherKey = Term.Tuple(Term.A("stopped"), new FloatTerm(1.0));
            Term wrongArity = Term.Tuple(Term.A("packet"), key);
            context.Mailbox.Send(otherTag);
            context.Mailbox.Send(Term.Tuple(Term.A("packet"), key, Term.I(20)));
            context.Mailbox.Send(otherKey);
            context.Mailbox.Send(Term.Tuple(Term.A("stopped"), key));
            context.Mailbox.Send(wrongArity);
            context.Mailbox.Send(Term.Tuple(Term.A("failed"), key));
            Term drained = await beam.Invoke(context, "drain", key);
            if (!drained.Equals(Term.A("drained"))
                || !otherTag.Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero))
                || !otherKey.Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero))
                || !wrongArity.Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero)))
            {
                throw new InvalidOperationException(BrokenQueue);
            }

            Term guardFailure = Term.Tuple(Term.A("packet"), key, Term.A("unwanted"));
            context.Mailbox.Send(guardFailure);
            context.Mailbox.Send(Term.Tuple(Term.A("packet"), key, Term.A("wanted")));
            Term guarded = await beam.Invoke(context, "guarded", key);
            if (!guarded.Equals(Term.A("guarded_timeout"))
                || !guardFailure.Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero)))
            {
                throw new InvalidOperationException(BrokenQueue);
            }

            context.Mailbox.Send(Term.Tuple(Term.A("packet"), key, Term.I(20)));
            Term payload = await beam.Invoke(context, "payload", key);
            Term nonEqualFields = Term.Tuple(
                Term.A("packet"),
                key,
                Term.I(2),
                Term.I(3)
            );
            context.Mailbox.Send(nonEqualFields);
            context.Mailbox.Send(Term.Tuple(
                Term.A("packet"),
                key,
                Term.I(4),
                Term.I(4)
            ));
            Term repeated = await beam.Invoke(context, "repeated", key);
            if (!payload.Equals(Term.I(20)) || !repeated.Equals(Term.A("repeated_timeout"))
                || !nonEqualFields.Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero))
                || await context.ReceiveAsync(value => value, TimeSpan.Zero) is not null)
            {
                throw new InvalidOperationException(BrokenQueue);
            }

            Term early = Term.Tuple(Term.A("result"), key, Term.A("result_value"));
            Term wrongKey = Term.Tuple(Term.A("begin_step"), new FloatTerm(1.0));
            context.Mailbox.Send(early);
            context.Mailbox.Send(wrongKey);
            context.Mailbox.Send(Term.Tuple(Term.A("end_step"), key));
            context.Mailbox.Send(Term.Tuple(Term.A("begin_step"), key));
            Term chain = await beam.Invoke(
                context,
                "receive_chain",
                key,
                context.Self
            );
            if (!chain.Equals(Term.A("result_value"))
                || !wrongKey.Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero))
                || !Term.A("began").Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero))
                || !Term.A("ended").Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero))
                || await context.ReceiveAsync(value => value, TimeSpan.Zero) is not null)
            {
                throw new InvalidOperationException(BrokenQueue);
            }

            Term observers = Term.List(context.Self, context.Self);
            Term message = Term.A("observed");
            Term sent = await beam.Invoke(
                context,
                "send_list",
                observers,
                message
            );
            Term empty = await beam.Invoke(context, "monitor_list", Nil.Value);
            if (!sent.Equals(Term.A("ok")) || !empty.Equals(Term.A("ok"))
                || !message.Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero))
                || !message.Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero)))
            {
                throw new InvalidOperationException(BrokenQueue);
            }

            Term wrongStop = Term.Tuple(Term.A("stopped"), new FloatTerm(1.0), Nil.Value);
            Term report = Term.Tuple(Term.A("packet"), Term.I(99), Term.A("message"));
            context.Mailbox.Send(wrongStop);
            context.Mailbox.Send(report);
            context.Mailbox.Send(Term.Tuple(Term.A("stopped"), key, Nil.Value));
            Term? failure = null;
            try
            {
                await beam.Invoke(
                    context,
                    "tagged_loop",
                    key,
                    context.Self
                );
            }
            catch (ErlangException exception) when (exception.ExceptionClass == ErlangExceptionClasses.Exit)
            {
                failure = exception.Reason;
            }

            if (!Term.A("stopped").Equals(failure)
                || !wrongStop.Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero))
                || !Term.Tuple(Term.A("reported"), report).Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero))
                || !Term.A("closed").Equals(await context.ReceiveAsync(value => value, TimeSpan.Zero))
                || await context.ReceiveAsync(value => value, TimeSpan.Zero) is not null)
            {
                throw new InvalidOperationException(BrokenQueue);
            }

            return Nil.Value;
        });
    }

    private static void RequireTaggedLoop(object code)
    {
        var control = ReadInstructions(code, "tagged_loop")
            .Select(instruction => instruction.Opcode)
            .Where(opcode => opcode is LoopReceive or TestArity or SelectValue or ExactEqualTest
                or RemoveMessage or TrimFrame or TestHeap or LoopReceiveEnd or Wait)
            .ToArray();
        if (!control.AsSpan().SequenceEqual(
            [LoopReceive, TestArity, SelectValue, ExactEqualTest, RemoveMessage, TrimFrame,
                TestHeap, RemoveMessage, LoopReceiveEnd, Wait]))
        {
            throw new InvalidOperationException(BrokenTaggedLoop);
        }
    }

    private static void RequireOrderedContinuation(object code)
    {
        var control = ReadInstructions(code, "receive_chain")
            .Select(instruction => instruction.Opcode)
            .Where(opcode => opcode is LoopReceive or RemoveMessage or Return or LoopReceiveEnd or Wait or Jump)
            .ToArray();
        if (!control.AsSpan().SequenceEqual(
            [LoopReceive, RemoveMessage, LoopReceive, RemoveMessage, LoopReceive, RemoveMessage, Return,
                LoopReceiveEnd, Wait, LoopReceiveEnd, Wait, LoopReceiveEnd, Wait]))
        {
            throw new InvalidOperationException(BrokenContinuationLayout);
        }
    }

    private static void RequireCheckedReceiveTail(object code)
    {
        byte[] opcodes = ReadInstructions(code, "receive_after_call").Select(instruction => instruction.Opcode).ToArray();
        int received = Array.IndexOf(opcodes, RemoveMessage);
        int selected = Array.IndexOf(opcodes, LoopReceive);
        if (selected < 0 || received <= selected || opcodes[(selected + 1)..received].Contains(GetTupleElement)
            || !opcodes.AsSpan(received + 1, 3).SequenceEqual([GetTupleElement, GetTupleElement, TailLocalCallWithFrame]))
        {
            throw new InvalidOperationException(BrokenCheckedTail);
        }
    }

    private static void RequireClosureCallOrder(object code)
    {
        var instructions = ReadInstructions(code, "after_closure");
        int call = Array.FindIndex(instructions, instruction => instruction.Opcode == ExternalCall);
        var moves = instructions.Skip(call + 1).TakeWhile(instruction => instruction.Opcode == Move);
        int[] destinations = moves.Select(instruction => ((IEnumerable)Property(instruction.Instruction, "Operands")).Cast<object>().Last())
            .Select(operand => (int)(BigInteger)Property(operand, "Value")).ToArray();
        if (call < 0 || !destinations.AsSpan().SequenceEqual([2, 1, 3, 0]))
        {
            throw new InvalidOperationException(BrokenCallOrder);
        }
    }

    private static void RequireConsEffectFrames(object code)
    {
        byte[] monitor = ReadInstructions(code, "monitor_list").Select(instruction => instruction.Opcode).ToArray();
        byte[] send = ReadInstructions(code, "send_list").Select(instruction => instruction.Opcode).ToArray();
        if (Array.IndexOf(monitor, Allocate) >= Array.IndexOf(monitor, GetList)
            || Array.IndexOf(send, Allocate) >= Array.IndexOf(send, GetList)
            || !monitor.Where(opcode => opcode is ReceiveMarkerReserve or ReceiveMarkerBind or ReceiveMarkerUse
                or ReceiveMarkerClear or RemoveMessage).SequenceEqual(
                [ReceiveMarkerReserve, ReceiveMarkerBind, ReceiveMarkerUse, ReceiveMarkerClear, RemoveMessage])
            || !monitor.Contains(IsNil) || !send.Contains(IsNil))
        {
            throw new InvalidOperationException(BrokenEffectLayout);
        }
    }

    private static void RequireSharedDispatch(object code)
    {
        var instructions = ReadInstructions(code, "drain");

        int[] fields = instructions.Where(instruction => instruction.Opcode == GetTupleElement)
            .Select(instruction => ((IEnumerable)Property(instruction.Instruction, "Operands")).Cast<object>().ElementAt(1))
            .Select(operand => (int)(BigInteger)Property(operand, "Value"))
            .ToArray();
        if (!fields.AsSpan().SequenceEqual([0, 1, 0, 1])
            || instructions.Count(instruction => instruction.Opcode == RemoveMessage) != 1
            || instructions.Count(instruction => instruction.Opcode == TailLocalCallWithFrame) != 1
            || instructions.Count(instruction => instruction.Opcode == SelectValue) != 1
            || instructions.Count(instruction => instruction.Opcode == LoopReceiveEnd) != 1
            || instructions.Count(instruction => instruction.Opcode == ReceiveTimeout) != 1
            || instructions.Any(instruction => instruction.Opcode == WaitTimeout))
        {
            throw new InvalidOperationException(BrokenDispatch);
        }
    }

    private static (object Instruction, byte Opcode)[] ReadInstructions(object code, string name)
    {
        var functions = (IEnumerable)Property(code, "Functions");
        object function = functions.Cast<object>().Single(item => (string)Property(item, "Name") == name);
        int first = (int)Property(function, "FirstInstructionIndex");
        int end = (int)Property(function, "EndInstructionIndex");

        return ((IEnumerable)Property(code, "Instructions")).Cast<object>()
            .Skip(first).Take(end - first)
            .Select(instruction => (Instruction: instruction, Opcode: (byte)Property(Property(instruction, "Definition"), "Opcode")))
            .ToArray();
    }
}
