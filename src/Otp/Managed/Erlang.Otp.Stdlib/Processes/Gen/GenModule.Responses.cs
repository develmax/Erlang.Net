// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2025. All Rights Reserved.
// Modified: OTP-29.2.1 gen.erl translated to managed C#.
using static Erlang.GenNames;

namespace Erlang;

internal sealed partial class GenModule
{
    private async ValueTask<Term> AddId(Term[] args)
    {
        if (args[0] is not ReferenceTerm || args[2] is not MapTerm collection)
            throw BadArgument(ReqidsAdd, 3, GenLines.InvalidId);
        if (collection.TryGet(args[0], out _))
            throw BadArgument(ReqidsAdd, 3, GenLines.DuplicateId);

        return await InvokeModule(
            Maps,
            Put,
            args[0],
            args[1],
            collection
        );
    }

    private static Term? ResponseId(Term message) => message switch
    {
        TupleTerm { Items: [Cons { Head: Atom { Name: Alias }, Tail: var id }, _] } => id,
        TupleTerm { Items: [Atom { Name: ProcessMessageTags.MonitorDown }, var id, _, _, _] } => id,
        _ => null
    };

    private MapTerm RequireCollection(string operation, Term[] args, int line)
    {
        int index = operation == CheckResponse ? 1 : 0;
        if (args[index] is MapTerm ids && args[2] is Atom { Name: True or False })
            return ids;

        throw Clause(operation, args, line);
    }

    private async ValueTask<Term> CheckMessage(Term[] args)
    {
        var id = ResponseId(args[0]);
        if (args.Length == 2)
        {
            if (args[1] is not ReferenceTerm)
                throw BadArgument(CheckResponse, 2, GenLines.InvalidCheck);

            using var caller = Site(CheckResponse, 2, GenLines.CheckMessage);

            return args[1].Equals(id) ? await Response((TupleTerm)args[0], args[1]) : A(NoReply);
        }
        var ids = RequireCollection(CheckResponse, args, GenLines.CheckCollection);
        if (ids.Entries.Count == 0)
            return A(NoRequest);
        if (id is null || !ids.TryGet(id, out _))
            return A(NoReply);

        return await CollectionResult(
            (TupleTerm)args[0],
            id,
            ids,
            Is(args[2], True)
        );
    }

    private async ValueTask<Term> Response(TupleTerm message, Term id)
    {
        if (message.Items.Count == 5)
            return Term.Tuple(A(Error), Term.Tuple(message.Items[4], message.Items[3]));
        await RemoveMonitor(id);

        return Term.Tuple(A(Reply), message.Items[1]);
    }

    private async ValueTask<Term> CollectionResult(
        TupleTerm message,
        Term id,
        MapTerm ids,
        bool delete
    )
    {
        Term response;
        using (Site(CollectionResultName, 3, GenLines.CollectionReply))
        {
            response = await Response(message, id);
        }
        if (!delete)
            return Term.Tuple(response, ids.Get(id), ids);
        var pair = (TupleTerm)await InvokeModule(
            Maps,
            Take,
            id,
            ids
        );

        return Term.Tuple(response, pair.Items[0], pair.Items[1]);
    }

    private async ValueTask<Term> ResponseTimeout(Term timeout)
    {
        if (Is(timeout, Infinity) || timeout is Integer number && number.Value >= 0 && number.Value <= uint.MaxValue
            || timeout is FloatTerm { Value: >= 0 and <= uint.MaxValue })
            return timeout;
        if (timeout is not TupleTerm { Items: [Atom { Name: Abs }, Integer limit] })
            throw BadArgument(TimeoutValue, 1, GenLines.BadTimeout);
        var now = (Integer)await Bif(MonotonicTime, A(Millisecond));
        var remaining = limit.Value - now.Value;
        if (remaining > uint.MaxValue)
            throw BadArgument(TimeoutValue, 1, GenLines.AbsoluteTimeout);

        return remaining.Sign < 0 ? Term.I(0) : new Integer(remaining);
    }

    private async ValueTask<Term?> TimedReceive(
        Func<Term, Term?> select,
        Term limit,
        string function,
        int arity,
        int line
    )
    {
        try
        {
            return await context.ReceiveErlangAsync(select, limit);
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error
            && Is(error.Reason, ErlangErrorReasons.TimeoutValue))
        {
            throw At(
                error,
                function,
                Term.I(arity),
                line
            );
        }
    }

    private async ValueTask<Term> WaitForMessage(string function, Term[] args)
    {
        bool abandon = function == ReceiveResponse;
        var ids = args.Length == 2 ? null
            : RequireCollection(function, args, abandon ? GenLines.ReceiveCollection : GenLines.WaitCollection);
        int site = ids switch
        {
            null => abandon ? GenLines.ReceiveTimeout : GenLines.WaitTimeout,
            { Entries.Count: 0 } => abandon ? GenLines.EmptyReceiveTimeout : GenLines.EmptyWaitTimeout,
            _ => abandon ? GenLines.ReceiveCollectionTimeout : GenLines.WaitCollectionTimeout
        };
        Term timeout;
        using (Site(function, args.Length, site))
        {
            timeout = await ResponseTimeout(args[1]);
        }
        if (ids is { Entries.Count: 0 })
            return A(NoRequest);

        Term? Select(Term message)
        {
            Term? id = ResponseId(message);
            if (id is null)
                return null;

            return (ids?.TryGet(id, out _) ?? args[0].Equals(id)) ? message : null;
        }

        var result = await TimedReceive(
            Select,
            timeout,
            function,
            args.Length,
            ids is not null ? site : abandon ? GenLines.ReceiveMessage : GenLines.WaitMessage
        );
        if (result is TupleTerm match)
        {
            if (ids is null)
            {
                using var caller = Site(function, 2, abandon ? GenLines.ReceiveMessage : GenLines.WaitMessage);

                return await Response(match, args[0]);
            }

            return await CollectionResult(
                match,
                ResponseId(match)!,
                ids,
                Is(args[2], True)
            );
        }
        if (!abandon)
            return A(TimeoutAtom);
        if (ids is null)
        {
            using (Site(ReceiveResponse, 2, GenLines.CancelSingle))
            {
                await RemoveMonitor(args[0]);
            }
            var late = await LateReply(args[0]);

            return late is TupleTerm pair ? Term.Tuple(A(Reply), pair.Items[1]) : A(TimeoutAtom);
        }

        // Preserve maps:foreach traversal order. On malformed collections, only
        // monitors preceding the invalid key have been deactivated.
        var cancel = new FunctionTerm(
            2,
            (_, values) =>
        {
            if (values[0] is not ReferenceTerm id)
                throw BadArgument(ReceiveIterator, 2, GenLines.BadCollectionKey);

            return RemoveMonitor(id);
        }
        );
        using (Site(ReceiveResponse, 3, GenLines.CancelCollection))
        {
            await InvokeModule(
                Maps,
                MapModuleNames.ForEach,
                cancel,
                ids
            );
        }
        while (await context.ReceiveAsync<Term>(
            message => message is TupleTerm { Items.Count: 2 } && ResponseId(message) is { } id
                && ids.TryGet(id, out _) ? message : null,
            TimeSpan.Zero
        ) is not null)
        {
            await context.ReduceAsync();
        }

        return A(TimeoutAtom);
    }
}
