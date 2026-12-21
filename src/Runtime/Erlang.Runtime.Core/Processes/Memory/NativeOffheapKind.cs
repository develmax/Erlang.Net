namespace Erlang;

internal enum NativeOffheapKind
{
    MagicReference,
    BinaryReference,
    ExternalPid,
    ExternalPort,
    ExternalReference
}
