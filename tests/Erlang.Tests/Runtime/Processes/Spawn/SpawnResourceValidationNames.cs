namespace Erlang.Tests;

internal static class SpawnResourceValidationNames
{
    internal const string ValidationTest = "runtime/spawn-resource540/scalar-map-sticky-and-explicit-bounds";
    internal const string InternalTest = "runtime/spawn-resource540/malformed-async-errors-before-host-refusal";
    internal const string MetadataTest = "runtime/spawn-resource540/public-invalid-options-error-metadata";
    internal const string ValidatorType = "Erlang.ProcessSpawnResourceOptions";
    internal const string MinimumHeap = "min_heap_size";
    internal const string MinimumBinaryHeap = "min_bin_vheap_size";
    internal const string MaximumHeap = "max_heap_size";
    internal const string Size = "size";
    internal const string Kill = "kill";
    internal const string MixedTag = "mixed_resource_badopt540";
    internal const string Bad = "not_a_resource_value";
    internal const string ErrorInfo = "error_info";
    internal const string Invalid = "Invalid";
    internal const string HasResource = "HasResourceOption";
    internal const string PendingDefault = "DefaultDependentValidationPending";
    internal const string Analyze = "Analyze";
    internal const string Failure = "Spawn resource validation540 assertion failed.";
}
