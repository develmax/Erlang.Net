using System.Numerics;

namespace Erlang;

internal sealed record RuntimeTimeOffset(BigInteger Nanoseconds, string Status);
