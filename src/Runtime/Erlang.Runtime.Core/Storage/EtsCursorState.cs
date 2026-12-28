namespace Erlang;

internal sealed class EtsCursorState
{
    // select/2 prepends the result while traversing backwards. A chunk
    // traverses forwards instead and calls the reversal helper at the end.
    internal static EtsCursorState Begin(
        Term identifier,
        EtsCursorBounds bounds,
        MatchSpecProgram program,
        bool reverse,
        long chunk,
        bool countOnly = false,
        EtsScanMutation? mutation = null
    )
    {
        bool ascending = chunk == 0 ? reverse : !reverse;

        return new()
        {
            Tid = identifier,
            Chunk = chunk,
            Executable = new EtsCompiledExecutable(program),
            Initial = true,
            Bounds = bounds,
            BoundSingle = bounds.Kind == EtsCursorBoundness.Bound,
            Reverse = reverse ? 1 : 0,
            EndCondition = bounds.Kind == EtsCursorBoundness.Partial
                ? (ascending ? bounds.Most! : bounds.Least!) : Nil.Value,
            Mutation = mutation,
            CountOnly = countOnly
        };
    }

    // Counting uses ERTS_PAM_TMP_RESULT and never builds a result list.
    internal EtsScanMutation? Mutation { get; init; }
    internal bool CopyResult => !CountOnly && Mutation is null;
    internal bool CountOnly { get; init; }
    internal Term Tid { get; init; } = Nil.Value;
    internal long Slot { get; init; }
    internal long Chunk { get; init; }
    internal Term LastKey { get; init; } = Nil.Value;
    internal Term EndCondition { get; init; } = Nil.Value;
    internal Term Accumulator { get; init; } = Nil.Value;
    internal long Count { get; init; }
    internal long Reverse { get; init; }
    internal ReferenceTerm? Reference { get; set; }
    internal EtsCompiledExecutable Executable { get; init; }
    internal bool Initial { get; init; }
    internal bool BoundSingle { get; init; }
    internal EtsCursorBounds? Bounds { get; init; }
}
