namespace Erlang;

// A conservative projection of the OTP type lattice for list imports.
// Unknown arguments intersect every class. A short-circuiting list
// operation can succeed even when the list has an improper tail.
[Flags]
internal enum BeamListArgument
{
    None = 0,
    Empty = 1,
    PairCons = 2,
    ImproperCons = 4,
    NumberInteger = 8,
    UnaryFunction = 16,
    OtherFunction = 32,
    Other = 64,
    NonPairCons = 128,
    ProperCons = PairCons | NonPairCons,
    Proper = Empty | ProperCons,
    Nonempty = ProperCons | ImproperCons,
    List = Empty | Nonempty,
    Function = UnaryFunction | OtherFunction,
    Any = List | NumberInteger | Function | Other
}
