using System.Numerics;

namespace Erlang;

internal sealed record BeamfileMd5Argument(int Tag, BigInteger Value, Term? Literal = null);
