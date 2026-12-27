namespace Erlang;

internal sealed record ProcessTracePattern(Term Source, MatchSpecProgram? Program)
{
    // Tracing must never keep an old image or an unregistered callback alive.
    internal WeakReference<object>? Entry { get; init; }
    internal bool Local { get; init; }
    internal bool LocalBeam { get; init; }
    internal long Order { get; set; }

    internal bool MatchesEntry(object? entry)
        => entry is null ? !Local
            : Entry is not null && Entry.TryGetTarget(out var selected) && ReferenceEquals(entry, selected);
}
