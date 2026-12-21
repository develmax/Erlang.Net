namespace Erlang;

// A private continuation of the real native test operation, never a guest
// scheduler label. Each transition is admitted to the actual target queue.
internal sealed class DebugDirtyStep(DirtyNativeKind kind, Term operation, Term argument)
{
    internal DirtyNativeKind Kind { get; } = kind;
    internal Term Operation { get; } = operation;
    internal Term Argument { get; } = argument;
    internal DebugDirtyStep? Next { get; set; }
}
