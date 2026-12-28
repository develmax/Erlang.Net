namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal ErlangFunction? HibernateEntry(string module, string function, int arity)
    {
        lock (gate)
        {
            var key = (module, function, arity);
            if (!functions.TryGetValue(key, out var body))
                return null;
            if (body.Target is IManagedHibernateEntry)
                return body;

            // A published BEAM entry consumes its arguments from X registers.
            // A host override or a native export is not such an entry.
            return SelectedOwnedBinding507(key, body) == OwnedBindingKind.PreparedGuest ? body : null;
        }
    }
}
