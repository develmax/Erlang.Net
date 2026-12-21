namespace Erlang;

internal sealed record ErlDriverOpenResult(int StartError, int NativeErrno);
