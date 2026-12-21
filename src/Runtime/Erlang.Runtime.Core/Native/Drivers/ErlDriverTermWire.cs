namespace Erlang;

internal sealed record ErlDriverTermWire(byte[] Bytes, ErlDriverOwnTermBinding[] Bindings);
