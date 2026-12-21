namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // Exact loader-owned tuple provenance only; no equality or runtime callback.
    internal bool IsLoaderMapKeys565(Term value) => runtime.IsLoaderMapKeys565(value);
}
