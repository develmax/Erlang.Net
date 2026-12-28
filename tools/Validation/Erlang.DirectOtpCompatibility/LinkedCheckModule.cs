using Erlang;
using static DirectCheckNames;

internal sealed class LinkedCheckModule
{
    internal string Profile { get; }
    internal DirectCheckModule Base { get; }
    internal string[] Dependencies { get; }
    internal LinkedCase[] Cases { get; }

    internal LinkedCheckModule(TupleTerm row, string profile = LinkedCheckNames.Run)
    {
        Profile = profile;
        Base = new DirectCheckModule((TupleTerm)row.Items[0]);
        Dependencies = Cons.Items(row.Items[1]).Cast<Atom>().Select(atom => atom.Name).ToArray();
        Cases = Cons.Items(row.Items[2]).Cast<TupleTerm>().Select(item => LinkedCase.Parse(Base.Name, item)).ToArray();
        var expected = Base.Exports.Select(export => (Base.Name, export.Name, export.Arity)).ToHashSet();
        bool imports = profile switch
        {
            LinkedCheckNames.Run => Dependencies.Contains(LinkedCheckNames.Supervisor, StringComparer.Ordinal),
            ControlCheckNames.Run => ControlCheckNames.Expected(Base.Name, Dependencies),
            ServiceCheckNames.Run => ServiceCheckNames.Expected(Base.Name, Dependencies),
            ServerCheckNames.Run => ServerCheckNames.Expected(Base.Name, Dependencies),
            ManagerCheckNames.Run => ManagerCheckNames.Expected(Base.Name, Dependencies),
            LibraryCheckNames.Run => LibraryCheckNames.Expected(Base.Name, Dependencies),
            CompilerCheckNames.Run => CompilerCheckNames.Expected(Base.Name, Dependencies),
            _ => false
        };
        bool unconditionalError = Base.Name == ManagerCheckNames.DataObject
            && Base.Exports is [(ManagerCheckNames.ParentClass, 1)] && Cases.All(item => item.Probe.Exception);
        if (!expected.SetEquals(Cases.Select(item => item.Probe.Key))
            || !unconditionalError && !expected.SetEquals(Cases.Where(item => !item.Probe.Exception).Select(item => item.Probe.Key))
            || !imports)
            throw new InvalidDataException(Invalid);
    }

    internal string[] SelectedDependencies(bool original)
        => original && Base.Name == LibraryCheckNames.Asn ? LibraryCheckNames.MapImports : Dependencies;

    internal RuntimeModuleSelection Select(string? root)
        => root is null
            ? RuntimeModuleSelection.Managed(Base.Name, Dependencies)
            : Base.OriginalImage(root, SelectedDependencies(true));
}
