namespace Erlang.Tests;

internal static class BeamTrimmedExceptionNames
{
    internal const string Positive = "runtime/beam-trimmed-exception/atom-to-x0-before-no-return";
    internal const string Mutation = "runtime/beam-trimmed-exception/no-register-transfer";
    internal const string Continuation = "runtime/beam-trimmed-exception/no-ordinary-continuation";
    internal const string Roots = "runtime/beam-trimmed-exception/definite-roots-on-both-sides";
    internal const string Failure = "Invalid frame proof for the literal exception tail.";
    internal const string Module = "trim_exception";
    internal const string Function = "choose";
    internal const string Reason = "impossible";
}
