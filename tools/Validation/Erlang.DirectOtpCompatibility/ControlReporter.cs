using Erlang;
using static Erlang.Term;
using static ControlCheckNames;

internal static class ControlReporter
{
    internal static void Register(ModuleRegistry registry)
    {
        foreach (var name in new[] { User, Configuration })
        {
            registry.Register(
                Handler,
                name,
                2,
                (_, arguments) =>
                {
                    var payload = Tuple(A(name), arguments[0], arguments[1]);
                    if (arguments[0] is Atom { Name: ErlangExceptionClasses.Throw or ErlangExceptionClasses.Exit } kind)
                        throw new ErlangException(payload, kind.Name);

                    return ValueTask.FromResult<Term>(payload);
                }
            );
        }
    }

    internal static async ValueTask<Term> Run(ProcessContext context, LinkedCase test)
    {
        ValueTask<Term> TableCall(string function, params Term[] args) => context.Runtime.Modules.Call(
            context,
            Ets,
            function,
            args
        );

        var table = A(Table);
        if (test.Probe.Module != Snmp || !(await TableCall(New, table, List(A(Named)))).Equals(table))
            throw new InvalidDataException(DirectCheckNames.Invalid);
        try
        {
            Term key = A(Setting);
            Term? row = test.Name switch
            {
                Empty => null,
                Malformed => Tuple(key, A(Extra), A(Ignore)),
                Missing => Tuple(key, A(MissingModule)),
                NonAtom => Tuple(key, I(3)),
                Installed => Tuple(key, A(Handler)),
                _ => throw new InvalidDataException(DirectCheckNames.Invalid)
            };
            if (row is not null && await TableCall(Insert, table, row) is not Atom { Name: ErlangBooleanAtoms.True })
                throw new InvalidDataException(DirectCheckNames.Invalid);

            return await test.Invoke(context);
        }
        finally
        {
            if (await TableCall(Delete, table) is not Atom { Name: ErlangBooleanAtoms.True })
                throw new InvalidDataException(DirectCheckNames.Invalid);
        }
    }
}
