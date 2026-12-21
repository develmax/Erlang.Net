namespace Erlang;

internal sealed class NifImageRetirementState(
    IAsyncDisposable? cleanup,
    Task drain,
    TaskCompletionSource completion,
    NativeResourceImageNamesRetirement? names
)
{
    internal IAsyncDisposable? Cleanup529 { get; } = cleanup;
    internal Task Drain529 { get; } = drain;
    internal TaskCompletionSource Completion529 { get; } = completion;
    internal NativeResourceImageNamesRetirement? Names529 { get; } = names;
    internal bool DriverStarted529 { get; set; }
}
