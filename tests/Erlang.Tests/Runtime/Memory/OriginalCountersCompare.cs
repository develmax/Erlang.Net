namespace Erlang.Tests;

internal static class OriginalCountersCompare
{
    internal static OriginalCountersResult Compare(byte[] original, byte[] managed)
    {
        OriginalCountersObservation? source = null, target = null;
        try
        {
            source = OriginalCountersProtocol.Read(ExternalTermFormat.Decode(original));
            target = OriginalCountersProtocol.Read(ExternalTermFormat.Decode(managed));
            OriginalCountersProtocol.Require(source.Profile == target.Profile);
            var a = new OriginalCountersWire(original, source.Roles).Read();
            var b = new OriginalCountersWire(managed, target.Roles).Read();
            OriginalCountersProtocol.Require(a.Count == b.Count && a.Count >= 6);
            OriginalCountersProtocol.Require(a.Select(x => x.Role).SequenceEqual(b.Select(x => x.Role)));
            OriginalCountersProtocol.Require(a.Select(x => x.Role).ToHashSet(StringComparer.Ordinal)
                .SetEquals(OriginalCountersNames.RoleNames));
            int ax = 0, bx = 0;
            for (int index = 0; index < a.Count; index++)
            {
                OriginalCountersProtocol.Require(original.AsSpan(ax, a[index].Offset - ax)
                    .SequenceEqual(managed.AsSpan(bx, b[index].Offset - bx)));
                ax = a[index].Offset + OriginalCountersNames.OpaqueReferenceBytes;
                bx = b[index].Offset + OriginalCountersNames.OpaqueReferenceBytes;
            }
            OriginalCountersProtocol.Require(original.AsSpan(ax).SequenceEqual(managed.AsSpan(bx)));

            return new(
                true,
                source.Profile,
                target.Profile,
                Describe(source.Roles),
                Describe(target.Roles),
                a.Select(x => x.Role).ToArray(),
                null
            );
        }
        catch (Exception error)
        {
            return new(
                false,
                source?.Profile,
                target?.Profile,
                source is null ? null : Describe(source.Roles),
                target is null ? null : Describe(target.Roles),
                null,
                error.ToString()
            );
        }
    }

    internal static bool SameBinding(OriginalCountersResult a, OriginalCountersResult b)
        => a.Passed && b.Passed && a.OriginalProfile == b.OriginalProfile && a.ManagedProfile == b.ManagedProfile
            && Same(a.OriginalRoles!, b.OriginalRoles!) && Same(a.ManagedRoles!, b.ManagedRoles!)
            && a.OccurrenceRoles!.SequenceEqual(b.OccurrenceRoles!);

    private static bool Same(IReadOnlyDictionary<string, OriginalAtomicsRole> a, IReadOnlyDictionary<string, OriginalAtomicsRole> b)
        => a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out var other)
            && pair.Value.Node == other.Node && pair.Value.Creation == other.Creation
            && pair.Value.Words.SequenceEqual(other.Words));

    private static IReadOnlyDictionary<string, OriginalAtomicsRole> Describe(IReadOnlyDictionary<string, ReferenceTerm> roles)
        => roles.ToDictionary(
            pair => pair.Key,
            pair => new OriginalAtomicsRole(pair.Value.Node, pair.Value.Creation, pair.Value.Words.ToArray()),
            StringComparer.Ordinal
        );
}
