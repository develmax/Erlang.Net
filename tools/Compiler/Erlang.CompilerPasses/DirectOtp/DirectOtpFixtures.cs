internal static class DirectOtpFixtures
{
    internal static string Header(string module) => "-module(" + module + ").\n-export([run/1]).\n";

    internal const string Module = "direct_negative";
    internal const string Export = "run/1";
    internal const string Empty = "missing/0";
    internal const string Digest = "bad-digest";
    internal const string Source = "-module(direct_negative).\n-export([run/1]).\n";
    internal const string Escape = "src/Otp/Original/../outside.erl";

    internal static readonly string[] Reject =
    [
        "run(X) -> lists:reverse(X).",
        "run(X) -> X:invoke().",
        "run(X) -> X().",
        "run(X) -> local(X).\nlocal(X) -> X.",
        "run(X) -> erlang:error(badarg, [X,X]).",
        "run(X) -> erlang:error(missing, [X]).",
        "run(X) -> put(marker,X), ok.",
        "run(X) -> X = ok, ok.",
        "run(X) -> case X of a -> b; _ -> X end.",
        "run(X) -> [X|X].",
        "run(X) -> #{value => X}.",
        "run(X) -> <<X:8>>.",
        "run(X) when is_binary(X) -> X.",
        "run(X) when is_integer(X); is_atom(X) -> X.",
        "run({X,Y}) -> {Y,X}.",
        "-compile(export_all).\nrun(X) -> X."
    ];
}
