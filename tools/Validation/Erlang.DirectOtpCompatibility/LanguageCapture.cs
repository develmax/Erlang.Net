using Erlang;
using System.Security.Cryptography;
using static DirectCheckNames;
using static LanguageCheckNames;

internal sealed record LanguageCapture(string Profile, string Digest, DirectProbe[] Probes)
{
    internal static LanguageCapture Read(string file)
    {
        var bytes = File.ReadAllBytes(file);
        bool testing = Environment.GetEnvironmentVariable(FeatureFlag) == On;
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        if (digest != (testing ? TestDigest : ReleaseDigest))
            throw new InvalidDataException(Invalid);
        if (ExternalTermFormat.Decode(bytes) is not TupleTerm { Items: [Atom context, var profile] }
            || context.Name != (testing ? Test : Release))
            throw new InvalidDataException(Invalid);
        var modules = Cons.Items(profile).Cast<TupleTerm>().ToArray();
        if (modules.Select(m => ((Atom)m.Items[0]).Name).ToArray() is not [Features, Scan, Writer, Epp])
            throw new InvalidDataException(Invalid);
        var probes = new List<DirectProbe>();
        foreach (var module in modules)
        {
            string name = ((Atom)module.Items[0]).Name;
            var api = Cons.Items(module.Items[1]).Cast<TupleTerm>().Select(item =>
                (name, ((Atom)item.Items[0]).Name, (int)((Integer)item.Items[1]).Value)).ToHashSet();
            int required = name switch
            {
                Features => FeatureCount,
                Scan => ScannerCount,
                Writer => WriterCount,
                Epp => EppCount,
                _ => throw new InvalidDataException(Invalid)
            };
            var entries = Cons.Items(module.Items[2]).Cast<TupleTerm>().Select(item => DirectProbe.From(item, name)).ToArray();
            if (api.Count != required || !api.SetEquals(entries.Select(item => item.Key))
                || !api.SetEquals(entries.Where(item => !item.Exception).Select(item => item.Key)))
                throw new InvalidDataException(Invalid);
            probes.AddRange(entries);
        }
        if (probes.Select(item => item.Key).Distinct().Count() != Methods)
            throw new InvalidDataException(Invalid);

        return new(context.Name, digest, probes.ToArray());
    }

    internal void Verify(ProcessRuntime runtime, IReadOnlyDictionary<string, string> images)
    {
        bool original = images.Count != 0;
        if (runtime.ManagedOnly == original || original && images.Count != Images)
            throw new InvalidDataException(Invalid);
        foreach (var owner in runtime.LibrarySelection.Modules)
        {
            if (images.TryGetValue(owner.Module, out var sha))
            {
                if (owner.Backend != RuntimeModuleBackend.Beam || owner.InputSha256 != sha)
                    throw new InvalidDataException(WrongOwner + owner.Module);
            }
            else if (owner.Backend != RuntimeModuleBackend.Managed || owner.InputSha256 != null
                || owner.ManagedAssemblies.Count == 0 || owner.RegistryImports.Count != 0)
                throw new InvalidDataException(WrongOwner + owner.Module);
        }
        foreach (var group in Probes.GroupBy(item => item.Module))
        {
            var owner = runtime.LibrarySelection.Modules.Single(row => row.Module == group.Key);
            var selected = group.Select(item => item.Key).ToHashSet();
            var exports = owner.Exports.Where(row => row.Name != Metadata).Select(row => (group.Key, row.Name, row.Arity));
            if (!selected.IsSubsetOf(exports) || !original && group.Key != Writer && !selected.SetEquals(exports))
                throw new InvalidDataException(WrongOwner + group.Key);
            foreach (var (module, function, arity) in selected)
            {
                if (!runtime.Modules.HasExport(module, function, arity)
                    || (runtime.Modules.SourceOwner(module, function, arity) is PreparedBeamImage) != original)
                    throw new InvalidDataException(WrongOwner + group.Key);
            }
        }
        if (!original)
        {
            if (runtime.Modules.HasExport(Features, Used, 1) || runtime.Modules.HasExport(Epp, ParseFile, 1)
                || runtime.Modules.HasExport(Scan, Syntax, 1) || runtime.Modules.HasExport(Scan, Tokens, 3))
                throw new InvalidDataException(Invalid);
            runtime.AssertManagedOnly();
        }
    }
}
