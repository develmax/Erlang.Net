using Erlang;
using static Erlang.Term;
using static LinkedCheckNames;
using static ServiceCheckNames;
using static ServerCheckNames;
using static ManagerCheckNames;

internal static class ManagerReplay
{
    internal static void AddHost(HashSet<string> declared, List<RuntimeModuleSelection> options)
    {
        void Generated(string name, string[] dependencies)
        {
            if (!declared.Remove(name))
                return;
            declared.UnionWith(dependencies);
            options.Add(RuntimeModuleSelection.Managed(name, dependencies));
        }

        Generated(Kernel, KernelDependencies);
        Generated(AdminModule, AdminDependencies);
        Generated(TftpModule, TftpDependencies);
        if (declared.Contains(Supervisor) || declared.Contains(ErrorLogger))
            ServerReplay.AddHost(declared, options);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidDataException(DirectCheckNames.Invalid);
    }

    private static ValueTask<Term> Call(
        ProcessContext context,
        string module,
        string operation,
        params Term[] args
    ) => context.Runtime.Modules.Call(
        context,
        module,
        operation,
        args
    );

    // Each VM has its own set bucket order. Require the exact native
    // sequence before comparing the pairs by counter name across VMs.
    internal static async ValueTask<Term> Snapshot(ProcessContext context, LinkedCase test)
    {
        var snapshots = new Dictionary<Term, Term>();
        foreach (Term handle in Cons.Items(test.Fixture ?? throw new InvalidDataException(DirectCheckNames.Invalid)))
        {
            Term rows = await Call(
                context,
                ControlCheckNames.Ets,
                Match,
                test.Probe.Arguments[0],
                Tuple(Tuple(handle, A(ManagerCheckNames.Key)), A(ManagerCheckNames.Value))
            );
            snapshots.Add(handle, Cons.From(Cons.Items(rows).Select(row => Tuple(Cons.Items(row).ToArray()))));
        }

        Term Compare(Term key, Term pairs)
        {
            if (key is Atom)
                return pairs;
            Require(snapshots[key].Equals(pairs));

            return Cons.From(Cons.Items(pairs).Order());
        }

        Term[]? ordered = null;
        if (test.Probe.Arguments.Length == 1)
        {
            var keys = await Call(
                context,
                ControlCheckNames.Ets,
                Match,
                test.Probe.Arguments[0],
                Tuple(Tuple(A(ManagerCheckNames.Key), A(Wildcard)), A(Wildcard))
            );
            ordered = Cons.Items(keys).Select(key => Cons.Items(key).Single()).Reverse().Distinct().Order().ToArray();
        }
        if (await test.Invoke(context) is not TupleTerm { Items: [Atom { Name: Ok }, var answer] })
            throw new InvalidDataException(DirectCheckNames.Invalid);
        if (test.Probe.Arguments.Length == 2)
            return Tuple(A(Ok), Compare(test.Probe.Arguments[1], answer));
        var pairs = Cons.Items(answer).Cast<TupleTerm>().ToArray();
        var globals = pairs.TakeWhile(pair => pair.Items[0] is Atom).ToArray();
        var native = pairs.Skip(globals.Length).ToArray();
        Require(ordered is not null && ordered.SequenceEqual(native.Select(pair => pair.Items[0])));
        var selected = native.OrderBy(pair => pair.Items[0]).ThenBy(pair => pair.Items[0] is FloatTerm)
            .Select(pair => Tuple(pair.Items[0], Compare(pair.Items[0], pair.Items[1])));

        return Tuple(A(Ok), Cons.From(globals.Concat(selected)));
    }

    internal static async ValueTask<Term> Observe(ProcessContext context, LinkedCase test)
    {
        switch (test.Kind)
        {
            case Dictionary:
                if (test.Fixture is not TupleTerm { Items: [var key, var value] })
                    throw new InvalidDataException(DirectCheckNames.Invalid);
                Term prior = await Call(
                    context,
                    DirectCheckNames.ErlangModule,
                    Put,
                    key,
                    value
                );
                try
                {
                    return await test.Invoke(context);
                }
                finally
                {
                    if (prior is Atom { Name: Undefined })
                        await Call(
                            context,
                            DirectCheckNames.ErlangModule,
                            Erase,
                            key
                        );
                    else
                        await Call(
                            context,
                            DirectCheckNames.ErlangModule,
                            Put,
                            key,
                            prior
                        );
                }
            case MissingCounter:
                Require(await Call(
                    context,
                    ControlCheckNames.Ets,
                    ControlCheckNames.Delete,
                    test.Probe.Arguments.Single(),
                    A(Seen)
                ) is Atom { Name: ErlangBooleanAtoms.True });

                return await test.Invoke(context);
            case Services:
                Require(test.Name == ManagerCheckNames.ApplicationModule);
                var services = Tuple(A(Services), test.Fixture ?? throw new InvalidDataException(DirectCheckNames.Invalid));
                var descriptor = Tuple(A(Application), A(ApplicationName), List(Tuple(A(Env), List(services))));
                Require(await Call(
                    context,
                    Application,
                    Load,
                    descriptor
                ) is Atom { Name: Ok });
                try
                {
                    Require(context.Runtime.WhereIs(TftpModule) is Atom { Name: Undefined });
                    Term result = await test.Invoke(context);
                    Require(context.Runtime.WhereIs(TftpModule) is Atom { Name: Undefined });

                    return result;
                }
                finally
                {
                    Require(await Call(
                        context,
                        Application,
                        Unload,
                        A(ApplicationName)
                    ) is Atom { Name: Ok });
                }
            default:
                throw new InvalidDataException(DirectCheckNames.Invalid);
        }
    }
}
