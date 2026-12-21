namespace Erlang;

internal enum PersistentArenaKind
{
    Nil,
    Atom,
    Integer,
    Float,
    Cons,
    Tuple,
    Map,
    InlineBinary,
    ReferenceBinary,
    NativeRecord,
    Identity,
    ResourceIdentity,
    Function
}
