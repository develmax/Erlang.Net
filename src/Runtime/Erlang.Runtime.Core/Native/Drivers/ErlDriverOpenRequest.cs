namespace Erlang;

internal sealed record ErlDriverOpenRequest(
    byte[] CommandBytes,
    int OpenFlags,
    bool SoftEof,
    byte[] PortIdentityEtf,
    byte[] ConnectedIdentityEtf
);
