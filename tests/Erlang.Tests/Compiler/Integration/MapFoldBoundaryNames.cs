namespace Erlang.Tests;

internal static class MapFoldBoundaryNames
{
    internal const string Empty = "runtime/maps-fold/callback-empty-and-iterator-end";
    internal const string Precedence = "runtime/maps-fold/invalid-callback-before-source";
    internal const string BadContinuation = "runtime/maps-fold/original-init-and-consumed-iterator";
    internal const string CallbackError = "runtime/maps-fold/callback-takes-precedence-over-bad-next";
    internal const string Long = "runtime/maps-fold/tail-call-and-callback-result-lifetime";
    internal const string Failure = "Unexpected maps:fold/3 callback, error or result.";
    internal const string Module = "maps";
    internal const string Fold = "fold";
    internal const string FoldHelper = "fold_1";
    internal const string Source = "maps.erl";
    internal const string File = "file";
    internal const string Line = "line";
    internal const string ErrorInfo = "error_info";
    internal const string FormatterModule = "module";
    internal const string Formatter = "erl_stdlib_errors";
    internal const string Invalid = "bad";
    internal const string End = "none";
    internal const int CallbackArity = 3;
    internal const int WrongArity = 2;
    internal const int BadArgumentLine = 1300;
    internal const int BadMapLine = 1303;
    internal const int Iterations = 4096;
}
