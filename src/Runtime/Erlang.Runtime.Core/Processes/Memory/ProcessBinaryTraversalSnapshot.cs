namespace Erlang;

// Private measured walker/lease diagnostics, never public ERTS resource metrics.
internal readonly record struct ProcessBinaryTraversalSnapshot(
    long VisitedTerms,
    long RetainOperations,
    long LiveBackingReferences,
    long PeakBackingReferences
);
