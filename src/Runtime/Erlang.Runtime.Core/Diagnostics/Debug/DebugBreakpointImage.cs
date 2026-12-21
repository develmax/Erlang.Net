namespace Erlang;

internal sealed record DebugBreakpointImage(WeakReference<ModuleCodeImage> Image, IReadOnlySet<int> Entries);
