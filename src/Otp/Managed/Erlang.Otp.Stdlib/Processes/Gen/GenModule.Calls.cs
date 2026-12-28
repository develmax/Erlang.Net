// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2025. All Rights Reserved.
// Modified: OTP-29.2.1 gen.erl translated to managed C#.
using static Erlang.GenNames;

namespace Erlang;

internal sealed partial class GenModule
{
    private const int DefaultCallMilliseconds = 5000;

    private ValueTask<Term> CallProcess(Term[] args)
    {
        Term limit = args.Length == 3 ? Term.I(DefaultCallMilliseconds) : args[3];
        if (!IsTimeout(limit))
            throw Clause(Call, args, GenLines.CallClause);

        return ForProcess(args[0], target => CallTarget(
            target,
            args[1],
            args[2],
            limit
        ));
    }

    private async ValueTask<Term> CallTarget(
        Term target,
        Term label,
        Term request,
        Term limit
    )
    {
        if (context.Self.Equals(target))
            throw StopWith(
                DoCall,
                4,
                GenLines.SelfCall,
                A(CallingSelf)
            );
        bool local = Is(limit, Infinity) && (target is Pid pid && pid.Node == context.Runtime.Node
            || target is TupleTerm { Items: [Atom, Atom node] } && node.Name == context.Runtime.Node);
        Term reference;
        Term tag;
        if (local)
        {
            reference = await Bif(MonitorAtom, A(ProcessMonitorKinds.Process), target);
            tag = reference;
            await Bif(Send, target, Envelope(label, tag, request));
        }
        else
        {
            reference = await SendTo(target, label, request);
            tag = ReplyTag(reference);
        }

        Term? Select(Term value) => value switch
        {
            TupleTerm { Items: [var replyTag, _] } when replyTag.Equals(tag) => value,
            TupleTerm { Items: [Atom { Name: ProcessMessageTags.MonitorDown }, var id, _, _, _] } when id.Equals(reference) => value,
            _ => null
        };

        var message = await TimedReceive(
            Select,
            limit,
            DoCall,
            4,
            GenLines.TimedReceive
        );
        if (message is TupleTerm { Items: [_, _, _, _, var reason] })
        {
            if (!local && Is(reason, NoConnection))
            {
                Term remote = target is Pid process ? A(process.Node) : ((TupleTerm)target).Items[1];

                throw StopWith(
                    DoCall,
                    4,
                    GenLines.Disconnected,
                    Term.Tuple(A(NodeDown), remote)
                );
            }

            throw StopWith(
                DoCall,
                4,
                local ? GenLines.LocalDown : GenLines.TimedDown,
                reason
            );
        }
        await RemoveMonitor(reference);
        // A reply may have entered the queue while demonitor flushed the DOWN.
        message ??= await LateReply(reference);
        if (message is not TupleTerm { Items: [_, var reply] })
            throw StopWith(
                DoCall,
                4,
                GenLines.CallTimeout,
                A(TimeoutAtom)
            );

        return Term.Tuple(A(Ok), reply);
    }

    private static Term ReplyTag(Term id) => new Cons(A(Alias), id);

    private Term Envelope(Term label, Term tag, Term request)
        => Term.Tuple(label, Term.Tuple(context.Self, tag), request);

    private async ValueTask<Term> SendTo(Term target, Term label, Term request)
    {
        var reference = await Bif(
            MonitorAtom,
            A(ProcessMonitorKinds.Process),
            target,
            Term.List(Term.Tuple(A(Alias), A(Demonitor)))
        );
        await Bif(
            Send,
            target,
            Envelope(label, ReplyTag(reference), request),
            Term.List(A(NoConnect))
        );

        return reference;
    }

    private ValueTask<Term> RemoveMonitor(Term reference)
        => Bif(Demonitor, reference, Term.List(A(Flush)));

    private ValueTask<Term?> LateReply(Term id)
        => context.ReceiveAsync<Term>(t => MatchesReply(t, id) ? t : null, TimeSpan.Zero);

    private static bool MatchesReply(Term message, Term id)
        => message is TupleTerm { Items: [Cons { Head: Atom { Name: Alias }, Tail: var reference }, _] }
            && reference.Equals(id);

    private async ValueTask<Term> Request(Term[] args)
    {
        if (args.Length == 5 && args[4] is not MapTerm)
            throw Clause(SendRequest, args, GenLines.RequestClause);
        Term id;
        if (args[0] is Pid)
            id = await SendTo(args[0], args[1], args[2]);
        else
        {
            try
            {
                id = await ForProcess(args[0], target => SendTo(target, args[1], args[2]));
            }
            catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Exit)
            {
                id = await Bif(MakeRef);
                var down = Term.Tuple(
                    A(ProcessMessageTags.MonitorDown),
                    id,
                    A(ProcessMonitorKinds.Process),
                    args[0],
                    error.Reason
                );
                await Bif(Send, context.Self, down);
            }
        }

        return args.Length == 3
            ? id
            : await InvokeModule(
                Maps,
                Put,
                id,
                args[3],
                args[4]
            );
    }

    private async ValueTask<Term> SendReply(Term[] args)
    {
        if (args[0] is not TupleTerm { Items: [var to, var tag] })
            throw Clause(Reply, args, GenLines.ReplyClause);
        var message = Term.Tuple(tag, args[1]);
        var destination = tag switch
        {
            Cons { Head: Atom { Name: Alias }, Tail: ReferenceTerm direct } => direct,
            Cons { Head: Cons { Head: Atom { Name: Alias }, Tail: ReferenceTerm nested } } => nested,
            _ => null
        };
        if (destination is not null)
            await Bif(Send, destination, message);
        else
        {
            try
            {
                await Bif(Send, to, message);
            }
            catch (ErlangException)
            {
                // The non-alias reply clause explicitly ignores send errors.
            }
        }

        return A(Ok);
    }

    private async ValueTask<Term> ReceiveBoth(Term[] args)
    {
        await WaitForMessage(WaitResponse, [await Request(args), A(Infinity)]);
        await WaitForMessage(ReceiveResponse, [await Request(args), A(Infinity)]);

        return A(Ok);
    }
}
