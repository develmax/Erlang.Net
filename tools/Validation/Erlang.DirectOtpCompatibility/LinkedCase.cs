using Erlang;
using static DirectCheckNames;
using static LinkedCheckNames;

internal sealed record LinkedCase(
    string Kind,
    string Name,
    DirectProbe Probe,
    Term[]? Replies = null,
    Term? Fixture = null
)
{
    internal static LinkedCase Parse(string module, TupleTerm row)
    {
        if (row.Items is not [Atom kind, var owner, Atom function, var values, var expected])
            throw new InvalidDataException(Invalid);

        Term[]? replies = null;
        Term? fixture = null;
        string name;
        if (kind.Name is ServerCheckNames.Rollback or ServerCheckNames.Cache or ServerCheckNames.Dtls or ServerCheckNames.Environment
            or ManagerCheckNames.Dictionary or ManagerCheckNames.Services or ManagerCheckNames.Counters or XmlExportCheckNames.Rules or XmlExportCheckNames.EntityCase
            && owner is TupleTerm { Items: [Atom source, var supplied] } && source.Name == module)
        {
            name = source.Name;
            fixture = supplied;
        }
        else if (kind.Name == ServiceCheckNames.Exchange && owner is TupleTerm { Items: [Atom service, var answers] } && service.Name == module)
        {
            name = service.Name;
            replies = Cons.Items(answers).ToArray();
            if (replies.Length == 0)
                throw new InvalidDataException(Invalid);
        }
        else if (kind.Name is Direct or UtilityCheckNames.Bind or UtilityCheckNames.Keys or CompilerCheckNames.GraphFold or SsaCheckNames.Callback or MarkupCheckNames.Transform or MarkupCheckNames.StreamCase
            or Duplicate or Lifecycle or Request or ControlCheckNames.Report or LibraryCheckNames.Listener or ManagerCheckNames.MissingCounter
            or ServerCheckNames.Debugger or ServerCheckNames.Watcher or ServerCheckNames.TcpInit or ServerCheckNames.Unique or ServerCheckNames.Worker
            or ServiceCheckNames.Alarms or ServiceCheckNames.Config or ServiceCheckNames.Ordered or ServiceCheckNames.Transport && owner is Atom target)
        {
            name = target.Name;
        }
        else
        {
            throw new InvalidDataException(Invalid);
        }

        return new LinkedCase(
            kind.Name,
            name,
            new DirectProbe(
                module,
                function.Name,
                Cons.Items(values).ToArray(),
                expected
            ),
            replies,
            fixture
        );
    }

    internal ValueTask<Term> Invoke(ProcessContext context, Term[]? args = null)
        => context.Runtime.Modules.Call(
            context,
            Probe.Module,
            Probe.Function,
            args ?? Probe.Arguments
        );
}
