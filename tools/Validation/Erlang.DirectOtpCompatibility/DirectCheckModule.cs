using Erlang;
using static DirectCheckNames;

internal sealed class DirectCheckModule(TupleTerm row)
{
    internal string[] Dependencies { get; } = row.Items.Count == 7
        ? Cons.Items(row.Items[6]).Cast<Atom>().Select(atom => atom.Name).ToArray()
        : [];
    internal string Name { get; } = ((Atom)row.Items[0]).Name;
    private string Path { get; } = Term.Text(row.Items[1]);
    internal string Digest { get; } = Term.Text(row.Items[2]);
    internal (string Name, int Arity)[] Exports { get; } = Cons.Items(row.Items[3]).Cast<TupleTerm>()
        .Select(export => (((Atom)export.Items[0]).Name, (int)((Integer)export.Items[1]).Value)).ToArray();
    private TupleTerm[] Imports { get; } = Cons.Items(row.Items[4]).Cast<TupleTerm>().ToArray();
    internal DirectProbe[] Cases { get; } = Cons.Items(row.Items[5]).Cast<TupleTerm>()
        .Select(tuple => DirectProbe.From(tuple, ((Atom)row.Items[0]).Name)).ToArray();

    internal RuntimeModuleSelection OriginalImage(string root, IEnumerable<string>? dependencies = null)
    {
        if (!Path.StartsWith(ApplicationPath, StringComparison.Ordinal)
            || Path.Contains('\\') || Path.Split('/').Any(s => s is "" or "." or ".."))
            throw new InvalidDataException(ImagePath);

        return RuntimeModuleSelection.Beam(Name, File.ReadAllBytes(System.IO.Path.Combine(root, Path)), dependencies);
    }

    internal void Verify(ProcessRuntime runtime, bool original, string[]? dependencies = null)
    {
        var selected = runtime.LibrarySelection.Modules.Single(item => item.Module == Name);
        if (!Exports.ToHashSet().SetEquals(selected.Exports.Where(e => e.Name != Metadata).Select(e => (e.Name, e.Arity)))
            || (original
                ? selected.Backend != RuntimeModuleBackend.Beam || selected.InputSha256 != Digest
                : selected.Backend != RuntimeModuleBackend.Managed || selected.ManagedAssemblies.Count == 0))
            throw new InvalidDataException(WrongOwner + Name);
        foreach (var (name, arity) in Exports)
        {
            if (!runtime.Modules.HasExport(Name, name, arity)
                || (runtime.Modules.SourceOwner(Name, name, arity) is PreparedBeamImage) != original)
                throw new InvalidDataException(WrongOwner + Name);
        }
        if (original)
        {
            foreach (var entry in Imports)
            {
                string dependency = ((Atom)entry.Items[0]).Name;
                string function = ((Atom)entry.Items[1]).Name;
                int arity = (int)((Integer)entry.Items[2]).Value;
                if (dependency != ErlangModule && dependency != Name && dependencies?.Contains(dependency, StringComparer.Ordinal) != true
                    || !runtime.Modules.HasExport(dependency, function, arity))
                    throw new InvalidDataException(MissingImport + entry);
            }
        }
    }
}
