namespace Erlang;

internal static class NativeResourceTypes
{
    private static readonly object gate = new();
    private static readonly Dictionary<nint, NativeResourceType> types = new();

    internal static void Register527(NativeResourceType type)
    {
        lock (gate) types.Add(type.Token, type);
    }

    internal static NativeResourceType Resolve527(nint token)
    {
        lock (gate)
            return types.TryGetValue(token, out var type) ? type
                : throw new ArgumentException(NativeResourceMagicNames.BadType);
    }

    internal static void Forget527(NativeResourceType type)
    {
        lock (gate)
            if (types.TryGetValue(type.Token, out var entry) && ReferenceEquals(entry, type))
                types.Remove(type.Token);
    }
}
