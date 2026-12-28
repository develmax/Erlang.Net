namespace Erlang;

// Unspecified flags come from the creating VM, not the parent or an earlier
// occurrence of the option. No guest terms escape into a child or VM default.
internal sealed record ProcessHeapLimit(
    ulong Size,
    bool? Kill,
    bool? Log,
    bool? Shared
)
{
    internal const string WarningFormat =
        "     Process:            ~p ~n     Context:            maximum heap size reached~n" +
        "     Max Heap Size:      ~p~n     Total Heap Size:    ~p~n     Kill:               ~p~n" +
        "     Error Logger:       ~p~n     Message Queue Len:  ~p~n     GC Info:            ~p~n" +
        "     Stacktrace:         ~p~n";

    internal static readonly ProcessHeapLimit Default = new(
        0,
        true,
        true,
        false
    );

    internal static ProcessHeapLimit Parse(Term value)
    {
        var classes = ProcessRuntime.HeapClasses;
        if (value is Integer)
            return new(
                classes.NonnegativeSmall(value),
                null,
                null,
                null
            );
        if (value is not MapTerm map || !map.TryGet(Term.A(ProcessSpawnResourceNames.Size), out var raw) || raw is null)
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

        return new(
            classes.NonnegativeSmall(raw),
            Read(ProcessSpawnResourceNames.Kill),
            Read(ProcessSpawnResourceNames.ErrorLogger),
            Read(ProcessSpawnResourceNames.IncludeSharedBinaries)
        );
    }

    internal ProcessHeapLimit Resolve(ProcessHeapLimit defaults)
        => new(
            Size,
            Kill ?? defaults.Kill,
            Log ?? defaults.Log,
            Shared ?? defaults.Shared
        );

    internal Term ToTerm() => new MapTerm(new Dictionary<Term, Term>
    {
        [Term.A(ProcessSpawnResourceNames.Size)] = new Integer(Size),
        [Term.A(ProcessSpawnResourceNames.Kill)] = CoreModules.Boolean(Kill!.Value),
        [Term.A(ProcessSpawnResourceNames.ErrorLogger)] = CoreModules.Boolean(Log!.Value),
        [Term.A(ProcessSpawnResourceNames.IncludeSharedBinaries)] = CoreModules.Boolean(Shared!.Value)
    });
}
