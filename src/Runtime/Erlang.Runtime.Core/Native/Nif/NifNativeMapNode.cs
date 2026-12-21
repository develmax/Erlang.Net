namespace Erlang;

internal sealed class NifNativeMapNode : NifNativeTermNode
{
    internal IReadOnlyList<KeyValuePair<NifNativeTermValue, NifNativeTermValue>> Entries { get; }
    internal NifNativeMapBranch? Root { get; }
    internal NifNativeMapHashRetention? HashRetention { get; }
    internal ProcessRuntime Runtime { get; }

    internal NifNativeMapNode(KeyValuePair<NifNativeTermValue, NifNativeTermValue>[] entries, ProcessRuntime runtime)
    {
        Entries = Array.AsReadOnly(entries);
        Runtime = runtime;
    }

    internal NifNativeMapNode(NifNativeMapBranch root, NifNativeMapHashRetention retention, ProcessRuntime runtime)
    {
        Runtime = runtime;
        Root = root;
        HashRetention = retention;
        Entries = Array.AsReadOnly(root.Entries().ToArray());
    }

    internal NifNativeMapNode Copy(Func<NifNativeTermValue, NifNativeTermValue> read)
        => Root is { } root ? new(root.Copy(read), HashRetention!, Runtime)
            : new(
                Entries.Select(entry => new KeyValuePair<NifNativeTermValue, NifNativeTermValue>(read(entry.Key), read(entry.Value))).ToArray(),
                Runtime
            );

    internal override int ChildCount => checked(Entries.Count * 2);

    internal override NifNativeTermValue Child(int index)
        => index % 2 == 0 ? Entries[index / 2].Key : Entries[index / 2].Value;

    internal override Term Build(IReadOnlyDictionary<NifNativeTermNode, Term> cache)
        => NativeMapMaterialization.Build(
            Runtime,
            Entries.Select(entry =>
            new KeyValuePair<Term, Term>(entry.Key.FromCache(cache), entry.Value.FromCache(cache))).ToArray(),
            Root,
            HashRetention,
            cache
        );
}
