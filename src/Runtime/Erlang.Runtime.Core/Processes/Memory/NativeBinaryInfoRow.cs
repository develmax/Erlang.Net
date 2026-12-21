namespace Erlang;

internal readonly record struct NativeBinaryInfoRow(
    ulong Identifier,
    ulong OriginalSize,
    long References
);
