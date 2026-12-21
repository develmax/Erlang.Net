namespace Erlang;

internal sealed class NifNativeMapHashRetention(
    HamtHashLeases ownership,
    NifNativeMapHashRetention? previous = null
)
{
    // Shared tokens register with the existing runtime owner and drain on Close.
    internal HamtHashLeases Ownership { get; } = ownership;
    internal NifNativeMapHashRetention? Previous { get; } = previous;
}
