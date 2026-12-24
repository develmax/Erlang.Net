namespace Erlang;

// Unspecified flags come from the creating VM, not the parent or an earlier
// occurrence of the option. No guest terms escape into a child or VM default.
internal sealed record UnlimitedHeapPolicy(bool? Kill, bool? Log, bool? Shared)
{
    internal static readonly UnlimitedHeapPolicy Default = new(true, true, false);

    internal static UnlimitedHeapPolicy Parse(Term value)
    {
        if (value is Integer number && number.Value.IsZero)
            return new(null, null, null);
        if (value is not MapTerm map || !map.TryGet(Term.A(ProcessSpawnResourceNames.Size), out var raw)
            || raw is not Integer size || !size.Value.IsZero)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        bool? Read(string key)
        {
            if (!map.TryGet(Term.A(key), out var item))
                return null;

            return item switch
            {
                Atom { Name: ErlangBooleanAtoms.True } => true,
                Atom { Name: ErlangBooleanAtoms.False } => false,
                _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
            };
        }

        return new(Read(ProcessSpawnResourceNames.Kill),
            Read(ProcessSpawnResourceNames.ErrorLogger),
            Read(ProcessSpawnResourceNames.IncludeSharedBinaries));
    }

    internal UnlimitedHeapPolicy Resolve(UnlimitedHeapPolicy defaults)
        => new(Kill ?? defaults.Kill, Log ?? defaults.Log, Shared ?? defaults.Shared);

    internal Term ToTerm() => new MapTerm(new Dictionary<Term, Term>
    {
        [Term.A(ProcessSpawnResourceNames.Size)] = Term.I(0),
        [Term.A(ProcessSpawnResourceNames.Kill)] = CoreModules.Boolean(Kill!.Value),
        [Term.A(ProcessSpawnResourceNames.ErrorLogger)] = CoreModules.Boolean(Log!.Value),
        [Term.A(ProcessSpawnResourceNames.IncludeSharedBinaries)] = CoreModules.Boolean(Shared!.Value)
    });
}
