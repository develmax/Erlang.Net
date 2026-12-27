namespace Erlang.Tests;

internal static class LinearConstructionNames
{
    internal const string Observation = "Construction514 N={0}, actual visits={1}, actual retains={2}, actual peak references={3}";
    internal const string EmptyTest = "runtime/resource514/construction-nested-empty-tuples";
    internal const string InlineTest = "runtime/resource514/inline-bit-tree-shared-leases-and-collection";
    internal const string ScalingTest = "runtime/resource514/linear-construction-binary-visits-and-leases";
    internal const string HiddenTest = "runtime/resource514/construction-hidden-physical-map-custody";
    internal const string RollbackTest = "runtime/resource514/construction-custody-rejects-new-backing-rollback";
    internal const string CapturePayload = "CaptureBinaryPayload512";
    internal const string NativeIdentity = "NativeIdentity524";
    internal const string Heap = "TermHeap506";
    internal const string Registry = "BinaryRegistry512";
    internal const string Snapshot = "Snapshot512";
    internal const string Traversal = "TraversalSnapshot514";
    internal const string Visits = "VisitedTerms";
    internal const string Retains = "RetainOperations";
    internal const string Peak = "PeakBackingReferences";
    internal const string References = "LiveBackingReferences";
    internal const string Distinct = "DistinctBackings";
    internal const string Bytes = "ReferenceBackingBytes";
    internal const string Enter = "Enter";
    internal const string Reserve = "Reserve";
    internal const string Adopt = "AdoptGuestInto507";
    internal const string Read = "Read";
    internal const string Set = "Set";
    internal const string Clear = "Clear";
    internal const string Collect = "Collect";
    internal const string Begin = "BeginConstruction514";
    internal const string Publish = "Publish";
    internal const string CreateCons = "CreateCons";
    internal const string Gate = "Gate";
    internal const string HiddenMap = "HiddenMap";
    internal const string Failure = "Construction514 binary custody scaling or rollback failed.";
    internal const string Diagnostic = "{0} N={1}, actual visits={2}, actual retains={3}, actual peak references={4}";
    internal const int BackingBytes = 65;
    internal const int VisitsPerElementLimit = 8;
    internal const int VisitConstantLimit = 16;
    internal const int RetainedCopiesLimit = 2;
    internal const int MaximumRetains = 3;
    internal static readonly int[] Sizes = [16, 32, 64];
}
