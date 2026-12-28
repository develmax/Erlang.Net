using Erlang;
using static Erlang.Term;
using static LinkedCheckNames;

internal static class LinkedSupervisor
{
    private static InvalidDataException Invalid(LinkedCase test, Term actual)
        => new(DirectCheckNames.Mismatch + test.Probe.Key + " " + test.Kind + " " + actual);

    private static ValueTask<Term> Service(ProcessContext context, string function, Pid pid)
        => context.Runtime.Modules.Call(
            context,
            Supervisor,
            function,
            [pid]
        );

    private static async ValueTask<Term> StartAndStop(ProcessContext context, LinkedCase test)
    {
        Term value = await test.Invoke(context);
        if (value is not TupleTerm { Items: [Atom { Name: Ok }, Pid pid] })
            throw Invalid(test, value);
        try
        {
            if (!context.Runtime.IsAlive(pid) || test.Name != Anonymous && !pid.Equals(context.Runtime.WhereIs(test.Name)))
                throw Invalid(test, value);
            Term children = await Service(context, WhichChildren, pid);
            Term counts = await Service(context, CountChildren, pid);

            return Tuple(A(Ok), children, counts);
        }
        finally
        {
            Term stopped = await Service(context, Stop, pid);
            if (stopped is not Atom { Name: Ok } || context.Runtime.IsAlive(pid))
                throw Invalid(test, stopped);
        }
    }

    private static async ValueTask<Term> DuplicateName(ProcessContext context, LinkedCase test)
    {
        context.Runtime.Register(test.Name, context.Self);
        try
        {
            Term value = await test.Invoke(context);
            if (value is not TupleTerm { Items: [Atom { Name: Error }, TupleTerm { Items: [Atom { Name: AlreadyStarted }, Pid existing] }] }
                || !existing.Equals(context.Self))
                throw Invalid(test, value);

            return Tuple(A(Error), Tuple(A(AlreadyStarted), A(Target)));
        }
        finally
        {
            context.Runtime.Unregister(test.Name);
        }
    }

    private static async ValueTask<Term> ObserveRequest(ProcessContext context, LinkedCase test)
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = context.Runtime.Spawn(async receiver =>
        {
            var message = await receiver.ReceiveAsync<TupleTerm>(
                input => input is TupleTerm { Items: [Atom { Name: GenCall }, _, _] } call ? call : null,
                Deadline
            );
            if (message is null)
                throw new TimeoutException();
            var result = await receiver.Runtime.Modules.Call(
                receiver,
                GenServer,
                Reply,
                [message.Items[1], Tuple(A(Observed), message.Items[2])]
            );
            await finished.Task.WaitAsync(Deadline);

            return result;
        });
        Term[] args = test.Probe.Arguments.ToArray();
        if (test.Name != Anonymous)
            context.Runtime.Register(test.Name, server.Pid);
        else
        {
            if (args[0] is not Atom { Name: Target })
                throw Invalid(test, args[0]);
            args[0] = server.Pid;
        }
        try
        {
            return await test.Invoke(context, args);
        }
        finally
        {
            if (test.Name != Anonymous)
                context.Runtime.Unregister(test.Name);
            finished.TrySetResult();
            await server.Completion.WaitAsync(Deadline);
        }
    }

    internal static async ValueTask<DirectObservation> Observe(ProcessContext context, LinkedCase test)
    {
        Term actual;
        try
        {
            var value = test.Kind switch
            {
                Direct => await test.Invoke(context),
                UtilityCheckNames.Keys or UtilityCheckNames.Bind => await UtilityReplay.Call(context, test),
                XmlExportCheckNames.Rules or XmlExportCheckNames.EntityCase => await XmlExportReplay.Validate(context, test),
                CompilerCheckNames.GraphFold => await CompilerCapture.FoldGraph(context, test),
                SsaCheckNames.Callback => await SsaReplay.Call(context, test),
                MarkupCheckNames.Transform or MarkupCheckNames.StreamCase => await MarkupReplay.Invoke(context, test),
                Lifecycle => await StartAndStop(context, test),
                LibraryCheckNames.Listener => await LibraryReplay.Listen(context, test),
                Duplicate => await DuplicateName(context, test),
                Request => await ObserveRequest(context, test),
                ControlCheckNames.Report => await ControlReporter.Run(context, test),
                ServiceCheckNames.Exchange => await ServiceReplay.Exchange(context, test),
                ServiceCheckNames.Ordered => await ServiceReplay.FailingLevel(context, test),
                ServiceCheckNames.Config => await ServiceReplay.Configuration(context, test),
                ServiceCheckNames.Alarms => await ServiceReplay.Alarms(context, test),
                ServiceCheckNames.Transport => await ServiceReplay.Transport(context, test),
                ManagerCheckNames.Counters => await ManagerReplay.Snapshot(context, test),
                ManagerCheckNames.Dictionary or ManagerCheckNames.MissingCounter or ManagerCheckNames.Services => await ManagerReplay.Observe(context, test),
                _ => await ServerReplay.Observe(context, test)
            };
            actual = Tuple(A(DirectCheckNames.Value), value);
        }
        catch (ErlangException error)
        {
            actual = Tuple(
                A(DirectCheckNames.ExceptionTag),
                A(error.ExceptionClass),
                error.Reason,
                error.StackTraceTerm
            );
        }

        return new DirectObservation(test.Probe, actual);
    }
}
