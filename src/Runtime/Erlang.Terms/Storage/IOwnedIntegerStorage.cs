using System.Numerics;

namespace Erlang;

internal interface IOwnedIntegerStorage : IOwnedTermSequence
{
    BigInteger ReadInteger559();
}
