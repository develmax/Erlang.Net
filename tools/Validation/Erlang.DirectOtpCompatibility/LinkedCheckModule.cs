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
            TypeCheckNames.Run => TypeCheckNames.Expected(Base.Name, Dependencies),
            SharingCheckNames.Run => SharingCheckNames.Expected(Base.Name, Dependencies),
            AssemblerCheckNames.Run => AssemblerCheckNames.Expected(Base.Name, Dependencies),
            SsaCheckNames.Run => SsaCheckNames.Expected(Base.Name, Dependencies),
            CallTypeCheckNames.Run => CallTypeCheckNames.Expected(Base.Name, Dependencies),
            UtilityCheckNames.Run => UtilityCheckNames.Expected(Base.Name, Dependencies),
            AnnotationCheckNames.Run => AnnotationCheckNames.Expected(Base.Name, Dependencies),
            DataCheckNames.Run => DataCheckNames.Expected(Base.Name, Dependencies),
            XmlExportCheckNames.Run => XmlExportCheckNames.Expected(Base.Name, Dependencies),
            _ => false
        };
        if (profile == UtilityCheckNames.Run && Cases.Any(item => !UtilityCheckNames.Test(item))
            || profile != UtilityCheckNames.Run && Cases.Any(item => item.Kind is UtilityCheckNames.Bind or UtilityCheckNames.Keys))
            throw new InvalidDataException(Invalid);
        if (profile == AnnotationCheckNames.Run && (Base.Digest != AnnotationCheckNames.AnnotationDigest
            || Cases.Any(item => item.Kind != LinkedCheckNames.Direct || item.Name != Base.Name)))
            throw new InvalidDataException(Invalid);
        bool unconditionalError = Base.Name == ManagerCheckNames.DataObject
            && Base.Exports is [(ManagerCheckNames.ParentClass, 1)] && Cases.All(item => item.Probe.Exception);
        if (Cases.Any(item => item.Kind is MarkupCheckNames.Transform or MarkupCheckNames.StreamCase)
            && (profile is not (DataCheckNames.Run or XmlExportCheckNames.Run) || Base.Name != MarkupCheckNames.Library))
            throw new InvalidDataException(Invalid);
        if (Cases.Any(item => item.Kind is XmlExportCheckNames.Rules or XmlExportCheckNames.EntityCase)
            && (profile != XmlExportCheckNames.Run || Base.Name != XmlExportCheckNames.Validator))
            throw new InvalidDataException(Invalid);
        if (Cases.Any(item => item.Kind == SsaCheckNames.Callback)
            && (profile != SsaCheckNames.Run || Base.Name != SsaCheckNames.Module))
            throw new InvalidDataException(Invalid);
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
