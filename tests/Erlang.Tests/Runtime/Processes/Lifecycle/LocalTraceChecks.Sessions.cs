using static Erlang.Term;
using static Erlang.Tests.LocalTraceNames;
using Bifs = Erlang.Tests.ProcLibGuardNames;
using Fixtures = Erlang.Tests.NifBeamEntryHostNames;
using Session = Erlang.Tests.TraceNewProcessNames;
using Trace = Erlang.ProcessTraceNames;

namespace Erlang.Tests;

internal sealed partial class LocalTraceChecks
{
    private async Task CheckSessionOrder(Term loop, Term entry)
    {
        var first = (TupleTerm)await Internal(
            Session.Create,
            A(First),
            parent.Self,
            Nil.Value
        );
        var second = (TupleTerm)await Internal(
            Session.Create,
            A(Second),
            parent.Self,
            Nil.Value
        );
        var legacy = Tuple(A(Legacy), A(Default));
        var firstId = first.Items[1];
        var secondId = second.Items[1];
        var absent = Tuple(A(Fixtures.LocalModule), A(Loop), I(3));

        async Task Sessions(Term mfa, Term expected)
        {
            Equal(Tuple(A(Session.Session), expected),
                await Internal(
                    Trace.Info,
                    A(Session.Any),
                    mfa,
                    A(Session.Session)
                ));
        }

        async Task Check(Term privateIds, Term publicIds)
        {
            await Sessions(loop, privateIds);
            await Sessions(entry, publicIds);
            await Sessions(absent, A(Bifs.Undefined));
        }

        async Task Enable(Term session, Term mfa, Term flags)
            => Equal(I(1), await Internal(
                Trace.Pattern,
                session,
                mfa,
                Yes,
                flags
            ));

        bool removed = false;
        try
        {
            await Check(Nil.Value, Nil.Value);
            await Pattern(
                loop,
                Yes,
                LocalOptions,
                1
            );
            await Check(List(legacy), Nil.Value);
            await Enable(second, loop, LocalOptions);
            await Check(List(legacy, secondId), Nil.Value);
            await Enable(first, loop, LocalOptions);
            var sequence = List(legacy, secondId, firstId);
            await Check(sequence, Nil.Value);
            await Pattern(
                entry,
                Yes,
                GlobalOptions,
                1
            );
            await Check(sequence, List(legacy));
            await Enable(first, entry, LocalOptions);
            await Check(sequence, List(firstId, legacy));
            await Enable(second, entry, GlobalOptions);
            await Check(sequence, List(firstId, legacy, secondId));

            Publish(parent.Runtime, Resource(Fixtures.LocalModule, Fixtures.LocalHash));
            await Check(Nil.Value, Nil.Value);
            await Info(loop, No, No);
            await Info(entry, No, No);
            await Enable(first, loop, LocalOptions);
            await Check(List(firstId), Nil.Value);
            Equal(Yes, await Internal(Session.Destroy, first));
            removed = true;
            await Check(Nil.Value, Nil.Value);
        }
        finally
        {
            if (!removed) Equal(Yes, await Internal(Session.Destroy, first));
            Equal(Yes, await Internal(Session.Destroy, second));
        }
    }
}
