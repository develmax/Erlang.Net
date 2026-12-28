namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal ErlangFunction? HibernateEntry(string module, string function, int arity)
    {
        lock (gate)
            return functions.TryGetValue((module, function, arity), out var body) &&
                body.Target is IManagedHibernateEntry ? body : null;
    }
}
