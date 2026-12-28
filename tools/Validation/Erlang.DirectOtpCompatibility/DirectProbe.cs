using Erlang;
using static DirectCheckNames;

internal sealed record DirectProbe(
    string Module,
    string Function,
    Term[] Arguments,
    Term Expected
)
{
    internal (string, string, int) Key => (Module, Function, Arguments.Length);

    internal bool Exception => Expected is TupleTerm { Items: [Atom { Name: ExceptionTag }, _, _, _] };

    internal static DirectProbe From(TupleTerm row, string? name = null)
    {
        int offset = name is null ? 1 : 0;
        string module = name ?? ((Atom)row.Items[0]).Name;
        var call = new DirectProbe(
            module,
            ((Atom)row.Items[offset]).Name,
            Cons.Items(row.Items[offset + 1]).ToArray(),
            row.Items[offset + 2]
        );
        if (!call.Exception && call.Expected is not TupleTerm { Items: [Atom { Name: Value }, _] })
            throw new InvalidDataException(Invalid);

        return call;
    }
}
