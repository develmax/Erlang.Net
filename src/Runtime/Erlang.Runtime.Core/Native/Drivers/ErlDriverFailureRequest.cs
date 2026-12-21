namespace Erlang;

internal sealed record ErlDriverFailureRequest(byte[] ReasonEtf, bool Eof, bool Unlink);
