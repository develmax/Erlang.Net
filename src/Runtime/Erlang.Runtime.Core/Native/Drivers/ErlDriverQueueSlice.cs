namespace Erlang;

internal sealed record ErlDriverQueueSlice(nint Binary, nuint Offset, nuint Size);
