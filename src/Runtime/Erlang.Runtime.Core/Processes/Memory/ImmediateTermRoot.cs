namespace Erlang;

// Exact zero-edge value proof only; grants no runtime/image/frame authority.
internal static class ImmediateTermRoot
{
    internal static bool IsEmpty(Term value)
        => value is Nil || value is Integer && ProcessTermHeap.Storage(value) is null
            && ProcessTermHeap.IsImmediateInteger559(value);
}
